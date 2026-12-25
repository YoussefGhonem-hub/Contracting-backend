using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Contracting.Infrustructure.Access
{
    /// <summary>
    /// What one user is granted, before the per-request country switcher is applied. Cached for a
    /// minute: it is needed on almost every request, and a minute is short enough that taking a
    /// country or a permission away takes effect promptly.
    ///
    /// Deliberately <b>not</b> stored in the JWT. Tokens here live for a year
    /// (<c>JwtSettings:DurationInMinutes</c>), so anything baked into one would outlive a revoke
    /// by a year.
    /// </summary>
    public sealed record UserAccessSnapshot(
        Guid UserId,
        bool IsActive,
        bool IsSuperAdmin,
        bool HasAllBranches,
        IReadOnlySet<Guid> BranchIds,
        IReadOnlySet<string> Permissions,
        IReadOnlySet<string> Roles);

    /// <summary>
    /// Bumped whenever a profile, a user's profiles or a user's countries change. It is part of the
    /// cache key, so every cached snapshot goes stale at once — profile edits affect many users and
    /// are rare, so a precise per-user invalidation is not worth the bookkeeping.
    /// </summary>
    public static class AccessCacheVersion
    {
        private static long _version;
        public static long Current => Interlocked.Read(ref _version);
        public static void Bump() => Interlocked.Increment(ref _version);
    }

    public interface IUserAccessLoader
    {
        Task<UserAccessSnapshot> GetAsync(Guid userId, CancellationToken cancellationToken = default);
    }

    public sealed class UserAccessLoader : IUserAccessLoader
    {
        private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

        private readonly ApplicationDbContext _db;
        private readonly IMemoryCache _cache;

        public UserAccessLoader(ApplicationDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<UserAccessSnapshot> GetAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            var key = $"access:{AccessCacheVersion.Current}:{userId}";
            if (_cache.TryGetValue(key, out UserAccessSnapshot? cached) && cached is not null)
                return cached;

            var snapshot = await LoadAsync(userId, cancellationToken);
            _cache.Set(key, snapshot, CacheFor);
            return snapshot;
        }

        private async Task<UserAccessSnapshot> LoadAsync(Guid userId, CancellationToken ct)
        {
            var user = await _db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.Id, u.IsActive, u.HasAllBranches })
                .FirstOrDefaultAsync(ct);

            if (user is null)
                return new UserAccessSnapshot(userId, false, false, false,
                    new HashSet<Guid>(), new HashSet<string>(), new HashSet<string>());

            var roles = await (from ur in _db.UserRoles.AsNoTracking()
                               join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                               where ur.UserId == userId
                               select new { r.Id, r.Name })
                              .ToListAsync(ct);

            var roleIds = roles.Select(r => r.Id).ToList();
            var roleNames = roles.Where(r => r.Name != null).Select(r => r.Name!)
                                 .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var isSuperAdmin = roleNames.Contains(RoleNames.SuperAdmin);

            var granted = roleIds.Count == 0
                ? new List<string>()
                : await _db.RoleClaims.AsNoTracking()
                    .Where(rc => roleIds.Contains(rc.RoleId) && rc.ClaimType == Permissions.ClaimType && rc.ClaimValue != null)
                    .Select(rc => rc.ClaimValue!)
                    .Distinct()
                    .ToListAsync(ct);

            var branchIds = new HashSet<Guid>();
            if (!user.HasAllBranches)
            {
                // Explicit grants (a partner's account, back-office staff)…
                branchIds.UnionWith(await _db.UserBranchAccess.AsNoTracking()
                    .Where(a => a.UserId == userId)
                    .Select(a => a.BranchId)
                    .ToListAsync(ct));

                // …plus the branches of the user's own departments, so engineers need no grants.
                var engineer = await _db.Engineers.AsNoTracking()
                    .Where(e => e.ApplicationUserId == userId && !e.IsDeleted)
                    .Select(e => new
                    {
                        e.Id,
                        LegacyBranchId = e.Department != null ? (Guid?)e.Department.BranchId : null
                    })
                    .FirstOrDefaultAsync(ct);

                if (engineer is not null)
                {
                    if (engineer.LegacyBranchId.HasValue)
                        branchIds.Add(engineer.LegacyBranchId.Value);

                    branchIds.UnionWith(await _db.EngineerDepartments.AsNoTracking()
                        .Where(ed => ed.EngineerId == engineer.Id && ed.Department != null)
                        .Select(ed => ed.Department!.BranchId)
                        .ToListAsync(ct));
                }
            }

            return new UserAccessSnapshot(
                user.Id,
                user.IsActive,
                isSuperAdmin,
                user.HasAllBranches,
                branchIds,
                AccessContextExtensions.EffectivePermissions(granted, user.HasAllBranches),
                roleNames);
        }
    }
}

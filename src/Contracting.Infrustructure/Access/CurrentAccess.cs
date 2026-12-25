using Contracting.Shared.Constants;
using Contracting.Shared.CurrentUser;
using Microsoft.AspNetCore.Http;

namespace Contracting.Infrustructure.Access
{
    /// <summary>
    /// The caller's access for the current HTTP request. Inject it wherever a query must be limited
    /// to the caller's countries or an action needs a permission:
    /// <code>
    /// var access = await _access.GetAsync(ct);
    /// var rows   = _db.Projects.InScope(access);
    /// if (!access.Has(Permissions.Projects.Manage)) return Error.Forbidden(...);
    /// </code>
    /// </summary>
    public interface ICurrentAccess
    {
        Task<AccessContext> GetAsync(CancellationToken cancellationToken = default);
    }

    public sealed class CurrentAccess : ICurrentAccess
    {
        /// <summary>
        /// Sent by the web and mobile apps from the country switcher on every call: one or more
        /// branch ids, comma-separated. Omitted = every country the caller is allowed. A branch the
        /// caller is not allowed is ignored — the header can only narrow, never grant.
        /// </summary>
        public const string BranchHeader = "X-Branch-Ids";

        private readonly IUserAccessLoader _loader;
        private readonly IHttpContextAccessor _http;
        private AccessContext? _resolved;

        public CurrentAccess(IUserAccessLoader loader, IHttpContextAccessor http)
        {
            _loader = loader;
            _http = http;
        }

        public async Task<AccessContext> GetAsync(CancellationToken cancellationToken = default)
        {
            if (_resolved is not null) return _resolved;

            var userId = CurrentUser.IsAuthenticated ? CurrentUser.Id : null;
            if (userId is null)
                return _resolved = new AccessContext { IsSystem = true };

            var snapshot = await _loader.GetAsync(userId.Value, cancellationToken);

            // A disabled account keeps a valid token for up to a year, so "inactive" has to mean
            // "nothing" here rather than only at login.
            if (!snapshot.IsActive)
                return _resolved = new AccessContext
                {
                    UserId = snapshot.UserId,
                    EffectiveBranchIds = new HashSet<Guid>()
                };

            var picked = ReadPickedBranches();

            IReadOnlySet<Guid>? effective;
            if (snapshot.HasAllBranches)
            {
                effective = picked.Count > 0 ? picked : null;
            }
            else
            {
                var narrowed = picked.Where(snapshot.BranchIds.Contains).ToHashSet();
                // Nothing usable picked → every allowed branch. Allowed empty → sees nothing.
                effective = narrowed.Count > 0 ? narrowed : snapshot.BranchIds;
            }

            return _resolved = new AccessContext
            {
                UserId           = snapshot.UserId,
                IsSuperAdmin     = snapshot.IsSuperAdmin,
                HasAllBranches   = snapshot.HasAllBranches,
                AllowedBranchIds = snapshot.HasAllBranches ? new HashSet<Guid>() : snapshot.BranchIds,
                EffectiveBranchIds = effective,
                // SuperAdmin holds every permission, including ones added later — but the
                // global-only ones (Setup/Access) still need "all countries", like for anyone else.
                Permissions      = snapshot.IsSuperAdmin
                    ? AccessContextExtensions.EffectivePermissions(
                        Permissions.All.Select(p => p.Key), snapshot.HasAllBranches)
                    : snapshot.Permissions,
                Roles            = snapshot.Roles
            };
        }

        private HashSet<Guid> ReadPickedBranches()
        {
            var raw = _http.HttpContext?.Request.Headers[BranchHeader].ToString();
            if (string.IsNullOrWhiteSpace(raw)) return new HashSet<Guid>();

            return raw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                      .Select(part => Guid.TryParse(part, out var id) ? id : Guid.Empty)
                      .Where(id => id != Guid.Empty)
                      .ToHashSet();
        }
    }
}

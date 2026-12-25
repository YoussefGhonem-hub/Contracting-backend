using Contracting.Domain.Entities;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.AccessDtos;
using ErrorOr;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Infrustructure.Access
{
    public interface IAccessManagementService
    {
        Task<MyAccessDto> GetMyAccessAsync(CancellationToken ct = default);
        List<PermissionGroupDto> GetPermissionCatalogue();

        Task<List<ProfileDto>> GetProfilesAsync(CancellationToken ct = default);
        Task<ErrorOr<ProfileDto>> CreateProfileAsync(SaveProfileDto dto, CancellationToken ct = default);
        Task<ErrorOr<ProfileDto>> UpdateProfileAsync(Guid id, SaveProfileDto dto, CancellationToken ct = default);
        Task<ErrorOr<Deleted>> DeleteProfileAsync(Guid id, CancellationToken ct = default);

        Task<PaginatedList<AccessUserDto>> GetUsersAsync(AccessUserFilterDto filter, CancellationToken ct = default);
        Task<ErrorOr<AccessUserDto>> GetUserAsync(Guid id, CancellationToken ct = default);
        Task<ErrorOr<AccessUserDto>> CreateUserAsync(CreateAccessUserDto dto, CancellationToken ct = default);
        Task<ErrorOr<AccessUserDto>> UpdateUserAsync(Guid id, UpdateAccessUserDto dto, CancellationToken ct = default);
    }

    /// <summary>
    /// Profiles (Identity roles that carry permissions), back-office users, and their country
    /// access. Every write here enforces the escalation rules from the design (§7):
    /// <list type="bullet">
    /// <item>the caller needs <see cref="Permissions.Access.Manage"/>, which only works for an
    ///       all-countries user;</item>
    /// <item>nobody grants a permission or a country they do not hold themselves;</item>
    /// <item>nobody edits their own access;</item>
    /// <item>only a SuperAdmin assigns the SuperAdmin profile or edits a SuperAdmin.</item>
    /// </list>
    /// </summary>
    public sealed class AccessManagementService : IAccessManagementService
    {
        /// <summary>Roles managed on other screens (engineer dialog, client creation) — never assigned or edited here.</summary>
        private static readonly HashSet<string> ManagedElsewhere = new(StringComparer.OrdinalIgnoreCase)
        {
            RoleNames.Teamleadengineer, RoleNames.Siteengineer, RoleNames.Officeengineer, RoleNames.Client
        };

        private static readonly HashSet<string> SystemRoles = new(RoleNames.All, StringComparer.OrdinalIgnoreCase);

        private readonly ApplicationDbContext _db;
        private readonly ICurrentAccess _access;
        private readonly UserManager<ApplicationUser> _users;
        private readonly RoleManager<ApplicationRole> _roles;

        public AccessManagementService(
            ApplicationDbContext db,
            ICurrentAccess access,
            UserManager<ApplicationUser> users,
            RoleManager<ApplicationRole> roles)
        {
            _db = db;
            _access = access;
            _users = users;
            _roles = roles;
        }

        // ── Me ──────────────────────────────────────────────────────────────────────────────────

        public async Task<MyAccessDto> GetMyAccessAsync(CancellationToken ct = default)
        {
            var access = await _access.GetAsync(ct);

            var branches = _db.Branches.AsNoTracking();
            if (!access.HasAllBranches && !access.IsSystem)
            {
                var allowed = access.AllowedBranchIds.ToList();
                branches = branches.Where(b => allowed.Contains(b.Id));
            }

            return new MyAccessDto
            {
                IsSuperAdmin   = access.IsSuperAdmin,
                HasAllBranches = access.HasAllBranches,
                Branches       = await branches.OrderBy(b => b.nameEn).Select(ToBranchDto()).ToListAsync(ct),
                Permissions    = access.Permissions.OrderBy(p => p).ToList()
            };
        }

        public List<PermissionGroupDto> GetPermissionCatalogue()
            => Permissions.All
                .GroupBy(p => p.Module)
                .Select(g => new PermissionGroupDto
                {
                    Module = g.Key,
                    Permissions = g.Select(p => new PermissionItemDto
                    {
                        Key = p.Key, NameEn = p.NameEn, NameAr = p.NameAr, GlobalOnly = p.GlobalOnly
                    }).ToList()
                })
                .ToList();

        // ── Profiles ────────────────────────────────────────────────────────────────────────────

        public async Task<List<ProfileDto>> GetProfilesAsync(CancellationToken ct = default)
        {
            var roles = await _db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync(ct);
            var roleIds = roles.Select(r => r.Id).ToList();

            var claims = await _db.RoleClaims.AsNoTracking()
                .Where(c => roleIds.Contains(c.RoleId) && c.ClaimType == Permissions.ClaimType)
                .Select(c => new { c.RoleId, c.ClaimValue })
                .ToListAsync(ct);

            var userCounts = await _db.UserRoles.AsNoTracking()
                .GroupBy(ur => ur.RoleId)
                .Select(g => new { RoleId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

            return roles.Select(r => ToProfileDto(
                    r,
                    claims.Where(c => c.RoleId == r.Id && c.ClaimValue != null).Select(c => c.ClaimValue!),
                    userCounts.GetValueOrDefault(r.Id)))
                .ToList();
        }

        public async Task<ErrorOr<ProfileDto>> CreateProfileAsync(SaveProfileDto dto, CancellationToken ct = default)
        {
            var access = await _access.GetAsync(ct);
            var guard = access.EnsureHas(Permissions.Access.Manage);
            if (guard.IsError) return guard.Errors;

            var name = dto.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length < 2 || name.Length > 50)
                return Error.Validation("Profile.NameRequired", "Give the profile a name of 2 to 50 characters.");

            if (SystemRoles.Contains(name) || await _roles.RoleExistsAsync(name))
                return Error.Conflict("Profile.NameTaken", $"A profile named '{name}' already exists.");

            var permissionCheck = ValidatePermissions(dto.Permissions, access);
            if (permissionCheck.IsError) return permissionCheck.Errors;

            var role = new ApplicationRole
            {
                Name = name,
                NormalizedName = name.ToUpperInvariant(),
                DisplayName = string.IsNullOrWhiteSpace(dto.DisplayName) ? name : dto.DisplayName.Trim()
            };

            var created = await _roles.CreateAsync(role);
            if (!created.Succeeded)
                return Error.Validation("Profile.CreateFailed", string.Join(" ", created.Errors.Select(e => e.Description)));

            await ReplacePermissionsAsync(role.Id, permissionCheck.Value, ct);
            AccessCacheVersion.Bump();

            return ToProfileDto(role, permissionCheck.Value, 0);
        }

        public async Task<ErrorOr<ProfileDto>> UpdateProfileAsync(Guid id, SaveProfileDto dto, CancellationToken ct = default)
        {
            var access = await _access.GetAsync(ct);
            var guard = access.EnsureHas(Permissions.Access.Manage);
            if (guard.IsError) return guard.Errors;

            var role = await _roles.FindByIdAsync(id.ToString());
            if (role is null)
                return Error.NotFound("Profile.NotFound", "Profile not found.");

            if (!PermissionsEditable(role.Name))
                return Error.Validation("Profile.NotEditable",
                    $"The '{role.Name}' profile is built in and its permissions cannot be changed here.");

            var permissionCheck = ValidatePermissions(dto.Permissions, access);
            if (permissionCheck.IsError) return permissionCheck.Errors;

            // Every listed permission must already be held by the caller (checked above), so
            // editing a profile — including one the caller has — can never widen their own access.
            if (!string.IsNullOrWhiteSpace(dto.DisplayName))
            {
                role.DisplayName = dto.DisplayName.Trim();
                await _roles.UpdateAsync(role);
            }

            await ReplacePermissionsAsync(role.Id, permissionCheck.Value, ct);
            AccessCacheVersion.Bump();

            var count = await _db.UserRoles.CountAsync(ur => ur.RoleId == role.Id, ct);
            return ToProfileDto(role, permissionCheck.Value, count);
        }

        public async Task<ErrorOr<Deleted>> DeleteProfileAsync(Guid id, CancellationToken ct = default)
        {
            var access = await _access.GetAsync(ct);
            var guard = access.EnsureHas(Permissions.Access.Manage);
            if (guard.IsError) return guard.Errors;

            var role = await _roles.FindByIdAsync(id.ToString());
            if (role is null)
                return Error.NotFound("Profile.NotFound", "Profile not found.");

            if (SystemRoles.Contains(role.Name ?? string.Empty))
                return Error.Validation("Profile.BuiltIn", $"The '{role.Name}' profile is built in and cannot be deleted.");

            var inUse = await _db.UserRoles.CountAsync(ur => ur.RoleId == id, ct);
            if (inUse > 0)
                return Error.Conflict("Profile.InUse",
                    $"{inUse} user(s) still have this profile. Give them another profile first.");

            var deleted = await _roles.DeleteAsync(role);
            if (!deleted.Succeeded)
                return Error.Failure("Profile.DeleteFailed", string.Join(" ", deleted.Errors.Select(e => e.Description)));

            AccessCacheVersion.Bump();
            return Result.Deleted;
        }

        // ── Users ───────────────────────────────────────────────────────────────────────────────

        public async Task<PaginatedList<AccessUserDto>> GetUsersAsync(AccessUserFilterDto filter, CancellationToken ct = default)
        {
            var managedElsewhere = ManagedElsewhere.Select(n => n.ToUpperInvariant()).ToList();

            // Back-office users: anyone holding a profile managed here, or any country access.
            var query = _db.Users.AsNoTracking().Where(u =>
                u.HasAllBranches
                || u.BranchAccess.Any()
                || _db.UserRoles.Any(ur => ur.UserId == u.Id
                    && _db.Roles.Any(r => r.Id == ur.RoleId && !managedElsewhere.Contains(r.NormalizedName!))));

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim();
                query = query.Where(u => (u.FullName != null && u.FullName.Contains(term))
                                      || (u.Email != null && u.Email.Contains(term)));
            }

            if (filter.BranchId.HasValue)
            {
                var branchId = filter.BranchId.Value;
                query = query.Where(u => u.HasAllBranches || u.BranchAccess.Any(a => a.BranchId == branchId));
            }

            if (filter.ProfileId.HasValue)
            {
                var profileId = filter.ProfileId.Value;
                query = query.Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == profileId));
            }

            var pageNumber = Math.Max(1, filter.PageNumber);
            var pageSize = Math.Clamp(filter.PageSize, 1, 100);

            var total = await query.CountAsync(ct);
            var ids = await query.OrderBy(u => u.FullName).ThenBy(u => u.Email)
                .Skip((pageNumber - 1) * pageSize).Take(pageSize)
                .Select(u => u.Id)
                .ToListAsync(ct);

            var items = await BuildUserDtosAsync(ids, ct);
            return new PaginatedList<AccessUserDto>(items, total, pageNumber, pageSize);
        }

        public async Task<ErrorOr<AccessUserDto>> GetUserAsync(Guid id, CancellationToken ct = default)
        {
            var items = await BuildUserDtosAsync(new List<Guid> { id }, ct);
            return items.Count == 0
                ? Error.NotFound("User.NotFound", "User not found.")
                : items[0];
        }

        public async Task<ErrorOr<AccessUserDto>> CreateUserAsync(CreateAccessUserDto dto, CancellationToken ct = default)
        {
            var access = await _access.GetAsync(ct);
            var guard = access.EnsureHas(Permissions.Access.Manage);
            if (guard.IsError) return guard.Errors;

            var email = dto.Email?.Trim();
            if (string.IsNullOrWhiteSpace(dto.FullName))
                return Error.Validation("User.NameRequired", "Enter the user's name.");
            if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                return Error.Validation("User.EmailRequired", "Enter a valid email address.");
            if (string.IsNullOrWhiteSpace(dto.Password))
                return Error.Validation("User.PasswordRequired", "Enter a password.");
            if (await _users.FindByEmailAsync(email) is not null)
                return Error.Conflict("User.EmailTaken", "A user with this email already exists.");

            var profiles = await ValidateProfilesAsync(dto.ProfileIds, access, ct);
            if (profiles.IsError) return profiles.Errors;

            var branches = await ValidateBranchesAsync(dto.HasAllBranches, dto.BranchIds, access, ct);
            if (branches.IsError) return branches.Errors;

            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = dto.FullName.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber) ? null : dto.PhoneNumber.Trim(),
                IsActive = true,
                HasAllBranches = dto.HasAllBranches
            };

            var created = await _users.CreateAsync(user, dto.Password);
            if (!created.Succeeded)
                return Error.Validation("User.CreateFailed", string.Join(" ", created.Errors.Select(e => e.Description)));

            var addRoles = await _users.AddToRolesAsync(user, profiles.Value.Select(r => r.Name!));
            if (!addRoles.Succeeded)
                return Error.Failure("User.RolesFailed", string.Join(" ", addRoles.Errors.Select(e => e.Description)));

            await ReplaceBranchAccessAsync(user.Id, dto.HasAllBranches ? new List<Guid>() : branches.Value, access.UserId, ct);
            await tx.CommitAsync(ct);

            AccessCacheVersion.Bump();
            return (await GetUserAsync(user.Id, ct)).Value;
        }

        public async Task<ErrorOr<AccessUserDto>> UpdateUserAsync(Guid id, UpdateAccessUserDto dto, CancellationToken ct = default)
        {
            var access = await _access.GetAsync(ct);
            var guard = access.EnsureHas(Permissions.Access.Manage);
            if (guard.IsError) return guard.Errors;

            if (access.UserId == id)
                return Error.Forbidden("User.CannotEditSelf",
                    "You cannot change your own profiles or countries. Ask another administrator.");

            var user = await _users.FindByIdAsync(id.ToString());
            if (user is null)
                return Error.NotFound("User.NotFound", "User not found.");

            if (string.IsNullOrWhiteSpace(dto.FullName))
                return Error.Validation("User.NameRequired", "Enter the user's name.");

            var currentRoles = await _users.GetRolesAsync(user);
            if (currentRoles.Contains(RoleNames.SuperAdmin, StringComparer.OrdinalIgnoreCase) && !access.IsSuperAdmin)
                return Error.Forbidden("User.SuperAdminOnly", "Only a Super Admin can change another Super Admin.");

            if (user.HasAllBranches && !access.HasAllBranches)
                return Error.Forbidden("User.AllCountriesOnly", "Only an all-countries administrator can change this user.");

            var profiles = await ValidateProfilesAsync(dto.ProfileIds, access, ct);
            if (profiles.IsError) return profiles.Errors;

            var branches = await ValidateBranchesAsync(dto.HasAllBranches, dto.BranchIds, access, ct);
            if (branches.IsError) return branches.Errors;

            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            user.FullName = dto.FullName.Trim();
            user.PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber) ? null : dto.PhoneNumber.Trim();
            user.IsActive = dto.IsActive;
            user.HasAllBranches = dto.HasAllBranches;

            var updated = await _users.UpdateAsync(user);
            if (!updated.Succeeded)
                return Error.Validation("User.UpdateFailed", string.Join(" ", updated.Errors.Select(e => e.Description)));

            // Replace only the profiles managed here; engineer roles and Client stay as they are.
            var wanted = profiles.Value.Select(r => r.Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var managedHere = currentRoles.Where(r => !ManagedElsewhere.Contains(r)).ToList();

            var toRemove = managedHere.Where(r => !wanted.Contains(r)).ToList();
            var toAdd = wanted.Where(r => !currentRoles.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();

            if (toRemove.Count > 0)
            {
                var removed = await _users.RemoveFromRolesAsync(user, toRemove);
                if (!removed.Succeeded)
                    return Error.Failure("User.RolesFailed", string.Join(" ", removed.Errors.Select(e => e.Description)));
            }
            if (toAdd.Count > 0)
            {
                var added = await _users.AddToRolesAsync(user, toAdd);
                if (!added.Succeeded)
                    return Error.Failure("User.RolesFailed", string.Join(" ", added.Errors.Select(e => e.Description)));
            }

            await ReplaceBranchAccessAsync(user.Id, dto.HasAllBranches ? new List<Guid>() : branches.Value, access.UserId, ct);
            await tx.CommitAsync(ct);

            AccessCacheVersion.Bump();
            return (await GetUserAsync(user.Id, ct)).Value;
        }

        // ── Validation ──────────────────────────────────────────────────────────────────────────

        private static ErrorOr<List<string>> ValidatePermissions(List<string>? requested, AccessContext access)
        {
            var permissions = (requested ?? new List<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var unknown = permissions.Where(p => !Permissions.IsKnown(p)).ToList();
            if (unknown.Count > 0)
                return Error.Validation("Profile.UnknownPermission", $"Unknown permission(s): {string.Join(", ", unknown)}.");

            var notHeld = permissions.Where(p => !access.Has(p)).ToList();
            if (notHeld.Count > 0)
                return Error.Forbidden("Profile.PermissionNotHeld",
                    $"You cannot grant permissions you do not have: {string.Join(", ", notHeld)}.");

            return permissions;
        }

        private async Task<ErrorOr<List<ApplicationRole>>> ValidateProfilesAsync(
            List<Guid>? profileIds, AccessContext access, CancellationToken ct)
        {
            var ids = (profileIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0)
                return Error.Validation("User.ProfileRequired", "Pick at least one profile.");

            var roles = await _db.Roles.Where(r => ids.Contains(r.Id)).ToListAsync(ct);
            if (roles.Count != ids.Count)
                return Error.Validation("User.ProfileNotFound", "One of the selected profiles does not exist.");

            var elsewhere = roles.Where(r => ManagedElsewhere.Contains(r.Name ?? string.Empty)).ToList();
            if (elsewhere.Count > 0)
                return Error.Validation("User.ProfileNotAssignable",
                    $"{string.Join(", ", elsewhere.Select(r => r.Name))} is managed from the engineer or client screens, not here.");

            if (roles.Any(r => string.Equals(r.Name, RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)) && !access.IsSuperAdmin)
                return Error.Forbidden("User.SuperAdminOnly", "Only a Super Admin can give the Super Admin profile.");

            // The profiles together must not grant anything the caller does not hold.
            var roleIds = roles.Select(r => r.Id).ToList();
            var granted = await _db.RoleClaims.AsNoTracking()
                .Where(c => roleIds.Contains(c.RoleId) && c.ClaimType == Permissions.ClaimType && c.ClaimValue != null)
                .Select(c => c.ClaimValue!)
                .Distinct()
                .ToListAsync(ct);

            var notHeld = granted.Where(Permissions.IsKnown).Where(p => !access.Has(p)).ToList();
            if (notHeld.Count > 0)
                return Error.Forbidden("User.PermissionNotHeld",
                    $"These profiles grant permissions you do not have: {string.Join(", ", notHeld)}.");

            return roles;
        }

        private async Task<ErrorOr<List<Guid>>> ValidateBranchesAsync(
            bool hasAllBranches, List<Guid>? branchIds, AccessContext access, CancellationToken ct)
        {
            if (hasAllBranches)
            {
                return access.HasAllBranches
                    ? new List<Guid>()
                    : Error.Forbidden("User.AllCountriesOnly", "Only an all-countries administrator can give access to every country.");
            }

            var ids = (branchIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0)
                return Error.Validation("User.CountryRequired",
                    "Pick at least one country, or tick \"All countries\". A user with no country sees nothing.");

            var existing = await _db.Branches.AsNoTracking().Where(b => ids.Contains(b.Id)).Select(b => b.Id).ToListAsync(ct);
            if (existing.Count != ids.Count)
                return Error.Validation("User.CountryNotFound", "One of the selected countries does not exist.");

            if (ids.Any(id => !access.CanAccessBranch(id)))
                return Error.Forbidden("User.CountryNotHeld", "You cannot give access to a country you do not have yourself.");

            return ids;
        }

        // ── Writes ──────────────────────────────────────────────────────────────────────────────

        private async Task ReplacePermissionsAsync(Guid roleId, List<string> permissions, CancellationToken ct)
        {
            var existing = await _db.RoleClaims
                .Where(c => c.RoleId == roleId && c.ClaimType == Permissions.ClaimType)
                .ToListAsync(ct);
            _db.RoleClaims.RemoveRange(existing);

            _db.RoleClaims.AddRange(permissions.Select(p => new IdentityRoleClaim<Guid>
            {
                RoleId = roleId,
                ClaimType = Permissions.ClaimType,
                ClaimValue = p
            }));

            await _db.SaveChangesAsync(ct);
        }

        private async Task ReplaceBranchAccessAsync(Guid userId, List<Guid> branchIds, Guid? grantedBy, CancellationToken ct)
        {
            var existing = await _db.UserBranchAccess.Where(a => a.UserId == userId).ToListAsync(ct);
            _db.UserBranchAccess.RemoveRange(existing.Where(a => !branchIds.Contains(a.BranchId)));

            var now = Contracting.Shared.Common.DateTimeHelper.Now;
            foreach (var branchId in branchIds.Where(b => existing.All(a => a.BranchId != b)))
            {
                _db.UserBranchAccess.Add(new UserBranchAccess
                {
                    UserId = userId,
                    BranchId = branchId,
                    CreatedDate = now,
                    CreatedBy = grantedBy
                });
            }

            await _db.SaveChangesAsync(ct);
        }

        // ── Mapping ─────────────────────────────────────────────────────────────────────────────

        private async Task<List<AccessUserDto>> BuildUserDtosAsync(List<Guid> ids, CancellationToken ct)
        {
            if (ids.Count == 0) return new List<AccessUserDto>();

            var users = await _db.Users.AsNoTracking()
                .Where(u => ids.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName, u.Email, u.PhoneNumber, u.IsActive, u.HasAllBranches })
                .ToListAsync(ct);

            var roles = await (from ur in _db.UserRoles.AsNoTracking()
                               join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                               where ids.Contains(ur.UserId)
                               select new { ur.UserId, r.Id, r.Name, r.DisplayName })
                              .ToListAsync(ct);

            var branches = await _db.UserBranchAccess.AsNoTracking()
                .Where(a => ids.Contains(a.UserId) && a.Branch != null)
                .Select(a => new
                {
                    a.UserId,
                    Branch = new AccessBranchDto
                    {
                        Id = a.BranchId,
                        NameEn = a.Branch!.nameEn,
                        NameAr = a.Branch.nameAr,
                        Currency = a.Branch.currency
                    }
                })
                .ToListAsync(ct);

            var engineerUserIds = await _db.Engineers.AsNoTracking()
                .Where(e => ids.Contains(e.ApplicationUserId))
                .Select(e => e.ApplicationUserId)
                .ToListAsync(ct);

            // Keep the order the caller asked for (the page's sort).
            return ids
                .Select(id => users.FirstOrDefault(u => u.Id == id))
                .Where(u => u is not null)
                .Select(u => new AccessUserDto
                {
                    Id = u!.Id,
                    FullName = u.FullName,
                    Email = u.Email,
                    PhoneNumber = u.PhoneNumber,
                    IsActive = u.IsActive,
                    HasAllBranches = u.HasAllBranches,
                    Branches = branches.Where(b => b.UserId == u.Id).Select(b => b.Branch).OrderBy(b => b.NameEn).ToList(),
                    Profiles = roles.Where(r => r.UserId == u.Id && !ManagedElsewhere.Contains(r.Name ?? string.Empty))
                                    .Select(r => new ProfileRefDto { Id = r.Id, Name = r.Name ?? string.Empty, DisplayName = r.DisplayName })
                                    .ToList(),
                    OtherRoles = roles.Where(r => r.UserId == u.Id && ManagedElsewhere.Contains(r.Name ?? string.Empty))
                                      .Select(r => r.Name!)
                                      .ToList(),
                    IsEngineer = engineerUserIds.Contains(u.Id)
                })
                .ToList();
        }

        private static ProfileDto ToProfileDto(ApplicationRole role, IEnumerable<string> permissions, int userCount)
        {
            var name = role.Name ?? string.Empty;
            return new ProfileDto
            {
                Id = role.Id,
                Name = name,
                DisplayName = role.DisplayName,
                IsSystem = SystemRoles.Contains(name),
                PermissionsEditable = PermissionsEditable(name),
                Assignable = !ManagedElsewhere.Contains(name),
                UserCount = userCount,
                Permissions = string.Equals(name, RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                    ? Permissions.All.Select(p => p.Key).ToList()
                    : permissions.Where(Permissions.IsKnown).Distinct().OrderBy(p => p).ToList()
            };
        }

        /// <summary>SuperAdmin holds everything implicitly; engineer roles and Client carry no permissions.</summary>
        private static bool PermissionsEditable(string? roleName)
            => !string.IsNullOrEmpty(roleName)
               && !string.Equals(roleName, RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
               && !ManagedElsewhere.Contains(roleName);

        private static System.Linq.Expressions.Expression<Func<Domain.Entities.master.Branch, AccessBranchDto>> ToBranchDto()
            => b => new AccessBranchDto { Id = b.Id, NameEn = b.nameEn, NameAr = b.nameAr, Currency = b.currency };
    }
}

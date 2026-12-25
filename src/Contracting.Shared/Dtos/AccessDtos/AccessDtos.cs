namespace Contracting.Shared.Dtos.AccessDtos
{
    // ── GET /api/Auth/me/access ─────────────────────────────────────────────────────────────────

    /// <summary>What the signed-in user may see (countries) and do (permissions). Drives the apps' menus and the country switcher.</summary>
    public class MyAccessDto
    {
        public bool IsSuperAdmin { get; set; }
        public bool HasAllBranches { get; set; }
        /// <summary>The countries the user may pick in the switcher. Every branch for an all-countries user.</summary>
        public List<AccessBranchDto> Branches { get; set; } = new();
        public List<string> Permissions { get; set; } = new();
    }

    public class AccessBranchDto
    {
        public Guid Id { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public string? Currency { get; set; }
    }

    // ── Permission catalogue ────────────────────────────────────────────────────────────────────

    public class PermissionGroupDto
    {
        public string Module { get; set; } = string.Empty;
        public List<PermissionItemDto> Permissions { get; set; } = new();
    }

    public class PermissionItemDto
    {
        public string Key { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        /// <summary>Takes effect only for users who see every country.</summary>
        public bool GlobalOnly { get; set; }
    }

    // ── Profiles (Identity roles carrying permissions) ──────────────────────────────────────────

    public class ProfileDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        /// <summary>Built in: cannot be renamed or deleted.</summary>
        public bool IsSystem { get; set; }
        /// <summary>False for SuperAdmin (holds everything implicitly), the engineer roles and Client.</summary>
        public bool PermissionsEditable { get; set; }
        /// <summary>Can be given to a user from the Users screen. Engineer roles and Client are managed elsewhere.</summary>
        public bool Assignable { get; set; }
        public int UserCount { get; set; }
        public List<string> Permissions { get; set; } = new();
    }

    public class SaveProfileDto
    {
        /// <summary>Required when creating; ignored when updating (a profile's name is its identity).</summary>
        public string? Name { get; set; }
        public string? DisplayName { get; set; }
        public List<string> Permissions { get; set; } = new();
    }

    public class ProfileRefDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
    }

    // ── Back-office users ───────────────────────────────────────────────────────────────────────

    public class AccessUserDto
    {
        public Guid Id { get; set; }
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public bool IsActive { get; set; }
        public bool HasAllBranches { get; set; }
        public List<AccessBranchDto> Branches { get; set; } = new();
        public List<ProfileRefDto> Profiles { get; set; } = new();
        /// <summary>Roles managed outside this screen (engineer roles, Client) — shown read-only.</summary>
        public List<string> OtherRoles { get; set; } = new();
        public bool IsEngineer { get; set; }
    }

    public class AccessUserFilterDto
    {
        public string? Search { get; set; }
        public Guid? BranchId { get; set; }
        public Guid? ProfileId { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class CreateAccessUserDto
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public List<Guid> ProfileIds { get; set; } = new();
        public bool HasAllBranches { get; set; }
        /// <summary>Required (at least one) unless <see cref="HasAllBranches"/>.</summary>
        public List<Guid> BranchIds { get; set; } = new();
    }

    public class UpdateAccessUserDto
    {
        public string FullName { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public List<Guid> ProfileIds { get; set; } = new();
        public bool HasAllBranches { get; set; }
        public List<Guid> BranchIds { get; set; } = new();
        public bool IsActive { get; set; } = true;
    }
}

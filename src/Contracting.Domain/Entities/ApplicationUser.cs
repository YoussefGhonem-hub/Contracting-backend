using Contracting.Domain.Entities.helper;
using Microsoft.AspNetCore.Identity;

namespace Contracting.Domain.Entities;

public class ApplicationUser : IdentityUser<Guid>
{
    public string? FullName { get; set; }
    public string? AvatarUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public UserSignature? Signature { get; set; }

    /// <summary>
    /// Sees every branch (country), including ones added later — the owner's account. Everyone
    /// else is limited to <see cref="BranchAccess"/> plus the branches of their own departments.
    ///
    /// Defaults to false on purpose: a user nobody gave a country to sees nothing, rather than
    /// everything. The migration that introduced it set it for the existing back-office users so
    /// nobody's view changed on release day.
    /// </summary>
    public bool HasAllBranches { get; set; }

    /// <summary>Branches this user may see, granted explicitly (a partner's account, back-office staff).</summary>
    public ICollection<UserBranchAccess> BranchAccess { get; set; } = new List<UserBranchAccess>();
}

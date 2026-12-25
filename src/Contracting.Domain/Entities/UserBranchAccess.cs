using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities;

/// <summary>
/// "This user may see this branch (country)." Explicit grants for accounts that have no
/// department of their own — a partner's login, accounts staff. Engineers do not need rows here:
/// the branches of their departments are always in their scope.
///
/// Ignored for a user with <see cref="ApplicationUser.HasAllBranches"/>.
/// </summary>
public class UserBranchAccess
{
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }

    public DateTimeOffset CreatedDate { get; set; }
    public Guid? CreatedBy { get; set; }
}

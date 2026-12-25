using Contracting.Shared.Constants;
using ErrorOr;

namespace Contracting.Infrustructure.Access
{
    /// <summary>
    /// Everything the caller is allowed, resolved once per HTTP request: <b>where</b> (which
    /// branches = countries) and <b>what</b> (which permissions).
    ///
    /// Two branch sets on purpose:
    /// <list type="bullet">
    /// <item><see cref="AllowedBranchIds"/> — what the caller may ever see. Get-by-id and every
    ///       write check against this (<see cref="CanAccessBranch"/>), so a link to a UAE record
    ///       still opens for the owner while the switcher is on Egypt.</item>
    /// <item><see cref="EffectiveBranchIds"/> — allowed ∩ the country picked in the switcher
    ///       (<c>X-Branch-Ids</c> header). Lists, counts and dashboards use this
    ///       (<c>.InScope(access)</c>).</item>
    /// </list>
    /// </summary>
    public sealed class AccessContext
    {
        private static readonly IReadOnlySet<Guid> NoBranches = new HashSet<Guid>();

        public Guid? UserId { get; init; }

        /// <summary>
        /// No signed-in user: a background job (Hangfire) or an anonymous public-report link.
        /// Unrestricted — those paths are protected by other means (no HTTP caller / unguessable id).
        /// </summary>
        public bool IsSystem { get; init; }

        public bool IsSuperAdmin { get; init; }

        /// <summary>Sees every branch, including ones added later.</summary>
        public bool HasAllBranches { get; init; }

        /// <summary>Branches the caller may see. Empty when <see cref="HasAllBranches"/> (meaning: all).</summary>
        public IReadOnlySet<Guid> AllowedBranchIds { get; init; } = NoBranches;

        /// <summary>
        /// The branches lists should be limited to. <c>null</c> = no restriction (an all-countries
        /// user with "All countries" picked, or a system caller). An empty set means the caller sees
        /// nothing — a back-office account nobody gave a country to.
        /// </summary>
        public IReadOnlySet<Guid>? EffectiveBranchIds { get; init; }

        /// <summary>Effective permissions: global-only ones are already dropped for country-limited users.</summary>
        public IReadOnlySet<string> Permissions { get; init; } = new HashSet<string>();

        /// <summary>Role names held, from the database (not the token).</summary>
        public IReadOnlySet<string> Roles { get; init; } = new HashSet<string>();

        /// <summary>
        /// SuperAdmin is not short-circuited here on purpose: its <see cref="Permissions"/> already
        /// hold every permission, minus the global-only ones when it is limited to some countries.
        /// </summary>
        public bool Has(string permission)
            => IsSystem || Permissions.Contains(permission);

        /// <summary>
        /// May the caller see a record of this branch? A record with no branch is visible only to
        /// all-countries callers — it cannot be attributed to a country, so it is not handed to a
        /// country-limited one.
        /// </summary>
        public bool CanAccessBranch(Guid? branchId)
        {
            if (IsSystem || HasAllBranches) return true;
            return branchId.HasValue && AllowedBranchIds.Contains(branchId.Value);
        }

        /// <summary>
        /// Guard for get-by-id and writes. NotFound rather than Forbidden, so the endpoint does not
        /// confirm that a record exists in a country the caller cannot see.
        /// </summary>
        public ErrorOr<Success> EnsureCanAccessBranch(Guid? branchId, string what = "Record")
            => CanAccessBranch(branchId)
                ? Result.Success
                : Error.NotFound($"{what}.NotFound", $"{what} not found.");

        /// <summary>For an endpoint that should refuse instead of filter.</summary>
        public ErrorOr<Success> EnsureHas(string permission)
            => Has(permission)
                ? Result.Success
                : Error.Forbidden("Access.PermissionRequired",
                    $"You do not have the '{permission}' permission.");
    }

    internal static class AccessContextExtensions
    {
        /// <summary>Global-only permissions take effect only for a user who sees every country.</summary>
        public static HashSet<string> EffectivePermissions(IEnumerable<string> granted, bool hasAllBranches)
            => granted
                .Where(Permissions.IsKnown)
                .Where(p => hasAllBranches || !Permissions.IsGlobalOnly(p))
                .ToHashSet(StringComparer.Ordinal);
    }
}

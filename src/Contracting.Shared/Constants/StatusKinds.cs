namespace Contracting.Shared.Constants
{
    /// <summary>
    /// Semantic meaning of a <c>master.Statuses</c> row — what the system should *do* when a
    /// request sits in it, independently of what the status is called.
    ///
    /// Before this existed, behaviour was decided by substring-matching the status name against
    /// keyword lists ("completed", "rejected", "missing information", …). That breaks as soon as
    /// an admin adds their own statuses: a stage named "Review Completed" would trigger the
    /// goods-receipt flow, and one named "Rejected Items Review" would make the request look
    /// final and block every further action. Declaring the kind explicitly removes that coupling,
    /// which is what makes user-defined workflow stages safe.
    ///
    /// <see cref="Custom"/> means "this status carries no special behaviour" — the normal choice
    /// for an intermediate workflow stage.
    /// </summary>
    public static class StatusKinds
    {
        /// <summary>Freshly created / awaiting pickup. Was: new, pending, open, submitted, created.</summary>
        public const string New = "New";
        /// <summary>Being worked on. Was: in progress, progress, processing, working.</summary>
        public const string InProgress = "InProgress";
        /// <summary>Past its end date. Set automatically by the nightly job. Was: delay, delayed, late, overdue.</summary>
        public const string Delayed = "Delayed";
        /// <summary>Work finished. Triggers the goods-receipt loop in departments that require it. Was: completed, complete, done, finished, finish, closed.</summary>
        public const string Completed = "Completed";
        /// <summary>Turned down. Terminal — no further action is accepted. Was: rejected, reject, denied, deny.</summary>
        public const string Rejected = "Rejected";
        /// <summary>Sent back to the creator for more information. Was: missing information, missing info, missing_information.</summary>
        public const string PendingInfo = "PendingInfo";
        /// <summary>Paused. Was: the ON_HOLD code.</summary>
        public const string OnHold = "OnHold";
        /// <summary>Cancelled by a participant. Terminal.</summary>
        public const string Cancelled = "Cancelled";
        /// <summary>No special behaviour — an ordinary intermediate stage.</summary>
        public const string Custom = "Custom";

        public static readonly string[] All =
        {
            New, InProgress, Delayed, Completed, Rejected, PendingInfo, OnHold, Cancelled, Custom
        };

        public static bool IsValid(string? kind)
            => kind is not null && All.Contains(kind, StringComparer.OrdinalIgnoreCase);

        /// <summary>Kinds after which a request accepts no further action.</summary>
        public static bool IsTerminal(string? kind)
            => string.Equals(kind, Rejected, StringComparison.OrdinalIgnoreCase)
            || string.Equals(kind, Cancelled, StringComparison.OrdinalIgnoreCase);
    }
}

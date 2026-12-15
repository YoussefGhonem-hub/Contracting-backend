namespace Contracting.Shared.Constants
{
    /// <summary>
    /// Actions a caller can take on a workflow-driven request. These are sent as the existing
    /// <c>actionType</c> on each request type's action endpoint, so clients keep one call.
    ///
    /// Once a request is workflow-driven, a raw target status is no longer accepted — the stage
    /// decides the status. That is what makes "requests must pass through the stages
    /// sequentially" actually hold.
    /// </summary>
    public static class WorkflowActions
    {
        /// <summary>Approve the current stage and advance to the next one.</summary>
        public const string Approve = "approve";
        /// <summary>Send the request back to an earlier stage. Requires a comment.</summary>
        public const string Return = "return";
        /// <summary>Reject the request. Terminal.</summary>
        public const string Reject = "reject";

        /// <summary>
        /// Send the request back to whoever raised it because something is missing, and wait.
        /// Requires a comment saying what is needed.
        ///
        /// This is not the same as <see cref="Return"/>: a return moves the request to an earlier
        /// *stage*, which the first stage has none of. Asking the requester for information is the
        /// only way out of a first-stage review other than approving or rejecting outright, and
        /// rejecting is terminal — far too blunt for "you forgot the unit of measure".
        ///
        /// The request keeps its stage, so once the requester updates it, it resumes exactly where
        /// it was rather than starting the workflow again.
        /// </summary>
        public const string MissingInfo = "missing_info";

        /// <summary>
        /// Put a request that has already finished its workflow back onto a review stage, so its
        /// line items can be adjusted and approved again. Requires a comment saying why.
        ///
        /// The case this exists for: a review stage cuts a quantity, the workflow completes, the
        /// goods are received against the reduced figure, and the site then needs the rest. The
        /// approved quantity can only be changed by a stage that allows item adjustment, and once
        /// the workflow is over there is no such stage left — the request is finished with no way
        /// back into review. Reopening is that way back.
        ///
        /// Unlike <see cref="Return"/>, which moves a request between stages it is currently
        /// sitting at, this one applies only when the request is NOT at a stage any more.
        /// </summary>
        public const string Reopen = "reopen";

        /// <summary>Accepted spellings of <see cref="MissingInfo"/>, matching the other request types' actions.</summary>
        private static readonly string[] MissingInfoAliases = { MissingInfo, "missinginfo", "needs_update" };

        public static readonly string[] All = { Approve, Return, Reject, MissingInfo, Reopen };

        public static bool IsWorkflowAction(string? actionType)
            => actionType is not null
            && (All.Contains(actionType.Trim(), StringComparer.OrdinalIgnoreCase)
                || MissingInfoAliases.Contains(actionType.Trim(), StringComparer.OrdinalIgnoreCase));

        public static bool Is(string? actionType, string action)
        {
            if (actionType is null) return false;
            var trimmed = actionType.Trim();

            return action == MissingInfo
                ? MissingInfoAliases.Contains(trimmed, StringComparer.OrdinalIgnoreCase)
                : trimmed.Equals(action, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Activity <c>ActionType</c> values written by the workflow engine.</summary>
    public static class WorkflowActivityTypes
    {
        public const string StageApproved = "StageApproved";
        public const string StageReturned = "StageReturned";
        public const string StageRejected = "StageRejected";
        /// <summary>A reviewer asked the requester for missing information.</summary>
        public const string InfoRequested = "InfoRequested";
        /// <summary>The requester updated the request, so it resumed at the stage that was waiting.</summary>
        public const string InfoProvided = "InfoProvided";
        public const string WorkflowStarted = "WorkflowStarted";
        public const string WorkflowCompleted = "WorkflowCompleted";
        /// <summary>A review stage cut quantities, excluded lines or substituted materials.</summary>
        public const string ItemsAdjusted = "ItemsAdjusted";

        /// <summary>
        /// The department holding a finished request corrected line items itself, without
        /// reopening — its own earlier cut, not a review stage's.
        /// </summary>
        public const string ItemsCorrectedByDepartment = "ItemsCorrectedByDepartment";
        /// <summary>A completed request was put back onto a review stage.</summary>
        public const string WorkflowReopened = "WorkflowReopened";

        /// <summary>
        /// A stage was passed over because it does not apply to this request: it reviews only
        /// requesters of particular partners, and this requester is not one of them. Written with
        /// the skipped stage as <c>ToStageId</c> and the reason in <c>Comments</c>, so the
        /// timeline shows the jump instead of leaving a gap nobody can account for.
        /// </summary>
        public const string StageSkipped = "StageSkipped";
    }
}

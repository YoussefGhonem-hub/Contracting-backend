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

        public static readonly string[] All = { Approve, Return, Reject };

        public static bool IsWorkflowAction(string? actionType)
            => actionType is not null && All.Contains(actionType.Trim(), StringComparer.OrdinalIgnoreCase);

        public static bool Is(string? actionType, string action)
            => actionType is not null && actionType.Trim().Equals(action, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Activity <c>ActionType</c> values written by the workflow engine.</summary>
    public static class WorkflowActivityTypes
    {
        public const string StageApproved = "StageApproved";
        public const string StageReturned = "StageReturned";
        public const string StageRejected = "StageRejected";
        public const string WorkflowStarted = "WorkflowStarted";
        public const string WorkflowCompleted = "WorkflowCompleted";
        public const string ItemsAdjusted = "ItemsAdjusted";
    }
}

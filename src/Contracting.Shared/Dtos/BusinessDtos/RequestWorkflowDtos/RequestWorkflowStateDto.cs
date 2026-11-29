namespace Contracting.Shared.BusinessDtos.RequestWorkflowDtos
{
    /// <summary>
    /// Where one request stands in its workflow, and what the caller is allowed to do about it.
    /// Clients render the stage stepper and their action buttons from this instead of inferring
    /// anything from the status name.
    /// </summary>
    public class RequestWorkflowStateDto
    {
        /// <summary>False when this request has no workflow — the client keeps its old status-based UI.</summary>
        public bool HasWorkflow { get; set; }

        public Guid? WorkflowId { get; set; }
        public int Version { get; set; }
        public string? WorkflowNameEn { get; set; }
        public string? WorkflowNameAr { get; set; }

        public Guid? CurrentStageId { get; set; }
        public int CurrentSequence { get; set; }
        public int TotalStages { get; set; }

        /// <summary>
        /// The department the request will land in once it completes — the one it was originally
        /// addressed to. The stages are a review gate in front of it, not a replacement for it.
        /// </summary>
        public Guid? DestinationDepartmentId { get; set; }
        public string? DestinationDepartmentNameEn { get; set; }
        public string? DestinationDepartmentNameAr { get; set; }

        /// <summary>True once the request has passed its final stage.</summary>
        public bool IsComplete { get; set; }
        /// <summary>True when the request was rejected — terminal, no further action.</summary>
        public bool IsRejected { get; set; }

        // What the signed-in user may do right now, given the current stage's department and
        // the same team-lead / assignee rules the rest of the system uses.
        public bool CanApprove { get; set; }

        /// <summary>
        /// Send the request to an earlier **stage**. False at the first stage — there is no
        /// earlier stage to send it to. Use <see cref="CanRequestInfo"/> to go back to the
        /// requester instead.
        /// </summary>
        public bool CanReturn { get; set; }

        public bool CanReject { get; set; }

        /// <summary>
        /// Ask the requester for missing information. The request keeps its place in the workflow
        /// and resumes at this same stage once they update it. This is the way out of a
        /// first-stage review when something is missing, since there is nothing to return to and
        /// rejecting is terminal.
        /// </summary>
        public bool CanRequestInfo { get; set; }

        /// <summary>
        /// True while the request is sitting with the requester awaiting the information a
        /// reviewer asked for. Nothing can be asked again until they respond.
        /// </summary>
        public bool IsAwaitingInfo { get; set; }
        /// <summary>The current stage allows line-item adjustment and the caller is authorized for it.</summary>
        public bool CanAdjustItems { get; set; }
        /// <summary>Why the caller cannot act, when they cannot. Null when they can.</summary>
        public string? BlockedReason { get; set; }

        public List<RequestWorkflowStageStateDto> Stages { get; set; } = new();
    }

    public class RequestWorkflowStageStateDto
    {
        public Guid StageId { get; set; }
        public int Sequence { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public Guid DepartmentId { get; set; }
        public string? DepartmentNameEn { get; set; }
        public string? DepartmentNameAr { get; set; }
        public Guid StatusId { get; set; }
        public bool CanAdjustItems { get; set; }
        public bool IsFinal { get; set; }

        /// <summary>Approved | Current | Pending | Returned | Rejected.</summary>
        public string State { get; set; } = RequestWorkflowStageStates.Pending;

        // Filled from the activity log for stages that have been acted on.
        public Guid? ActionedById { get; set; }
        public string? ActionedByName { get; set; }
        public DateTimeOffset? ActionedAt { get; set; }
        public string? Comments { get; set; }
    }

    public static class RequestWorkflowStageStates
    {
        /// <summary>Passed — someone approved it.</summary>
        public const string Approved = "Approved";
        /// <summary>Where the request is sitting now.</summary>
        public const string Current = "Current";
        /// <summary>Not reached yet.</summary>
        public const string Pending = "Pending";
        /// <summary>Was approved, then the request was sent back past it.</summary>
        public const string Returned = "Returned";
        /// <summary>The request was rejected at this stage.</summary>
        public const string Rejected = "Rejected";
    }
}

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

        /// <summary>Every stage the workflow is configured with, skipped ones included.</summary>
        public int TotalStages { get; set; }

        /// <summary>
        /// How many stages this particular request actually passes through — <see cref="TotalStages"/>
        /// minus the partner-only stages that do not cover its requester. Equal to
        /// <see cref="TotalStages"/> on every ordinary request.
        /// </summary>
        public int ApplicableStages { get; set; }

        /// <summary>
        /// The stages this request skips, in order. Each one is still present in
        /// <see cref="Stages"/> with <c>isSkipped</c> true and a reason to show, so the stepper can
        /// render it greyed out and explain the jump rather than silently omit a step.
        /// </summary>
        public List<Guid> SkippedStageIds { get; set; } = new();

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
        /// <summary>
        /// The caller may change line items right now. True in two different situations, told
        /// apart by <see cref="IsDepartmentCorrection"/>:
        /// <list type="bullet">
        /// <item>the request is at a stage that allows adjustment and the caller is authorized for
        ///       that stage — a review;</item>
        /// <item>the workflow has finished and the caller is authorized for the department holding
        ///       the request — a correction of that department's own adjustments.</item>
        /// </list>
        /// </summary>
        public bool CanAdjustItems { get; set; }

        /// <summary>
        /// Qualifies <see cref="CanAdjustItems"/>: true means the caller is editing a <b>finished</b>
        /// request as the department holding it, not reviewing a stage. In that mode only rows this
        /// department itself adjusted (or that nobody adjusted) may be changed — a row a review
        /// stage cut is refused and needs <c>reopen</c> instead. The client can keep its edit screen
        /// as it is and surface the refusal, or grey out rows whose
        /// <c>adjustedBy</c> sits outside the department.
        /// </summary>
        public bool IsDepartmentCorrection { get; set; }

        /// <summary>
        /// The caller may send this finished request back to a review stage. Only ever true on a
        /// completed workflow, for the department currently holding the request — the department
        /// that discovers downstream that the approved quantities cannot be worked with. The client
        /// offers the stages in <see cref="ReopenableStageIds"/> and must collect a reason.
        /// </summary>
        public bool CanReopen { get; set; }

        /// <summary>
        /// The stages a reopen may target, in order. These are the stages that can adjust line
        /// items, since changing them is the reason to reopen; the last one is the default. Empty
        /// when <see cref="CanReopen"/> is false.
        /// </summary>
        public List<Guid> ReopenableStageIds { get; set; } = new();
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

        /// <summary>
        /// The department reviewing this stage for this request. **Null when the stage is skipped**
        /// — see <see cref="IsSkipped"/>; there is no department precisely because none was found.
        /// </summary>
        public Guid? DepartmentId { get; set; }
        public string? DepartmentNameEn { get; set; }
        public string? DepartmentNameAr { get; set; }
        public Guid StatusId { get; set; }
        public bool CanAdjustItems { get; set; }
        public bool IsFinal { get; set; }

        /// <summary>
        /// This request does not pass through this stage. It happens on a partner-only stage —
        /// one routed by the requester's partner with no default department — when the requester
        /// has no partner, or their partner has no department configured here. The request goes
        /// straight to the next stage that does apply.
        ///
        /// The stage is still listed, in its real position, so the stepper shows the whole
        /// workflow and marks this step as not applicable instead of appearing to lose a step.
        /// <see cref="State"/> is <c>Skipped</c> whenever this is true.
        /// </summary>
        public bool IsSkipped { get; set; }

        /// <summary>
        /// Why the stage was skipped, ready to show — it names the requester's partner when there
        /// is one. Null unless <see cref="IsSkipped"/> is true.
        /// </summary>
        public string? SkipReasonEn { get; set; }
        public string? SkipReasonAr { get; set; }

        /// <summary>Approved | Current | Pending | Returned | Rejected | Skipped.</summary>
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
        /// <summary>
        /// Not part of this request's route at all — a partner-only stage whose requester is not
        /// one of its partners. Shown greyed out with its reason, never acted on.
        /// </summary>
        public const string Skipped = "Skipped";
    }
}

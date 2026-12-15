using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface.business
{
    /// <summary>
    /// Drives the configurable stage workflow for every request type that implements
    /// <see cref="IWorkflowDrivenRequest"/>.
    ///
    /// The engine owns the rules — which stage is next, who may act, what status and department
    /// the request lands in. It deliberately does **not** write activity rows or call
    /// SaveChanges: each request type has its own activity table, so the caller applies the
    /// returned transition and logs it in its own shape. That keeps one copy of the rules without
    /// forcing four different tables into one abstraction.
    /// </summary>
    public interface IRequestWorkflowEngine
    {
        /// <summary>
        /// Attaches the branch's active workflow for this request type to a newly created request:
        /// sets WorkflowId, CurrentStageId to the first stage, OriginDepartmentId to where it was
        /// submitted, and moves DepartmentId/StatusId to the first stage's.
        ///
        /// Returns null when no workflow is configured — the request then behaves exactly as it
        /// did before this feature existed. Does not save.
        /// </summary>
        Task<RequestWorkflowStage?> AttachAsync(
            IWorkflowDrivenRequest request,
            string requestType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Validates an approve / return / reject against the current stage and the caller's
        /// authorization, and returns what the caller should apply. Does not mutate or save.
        /// </summary>
        Task<ErrorOr<WorkflowTransition>> PrepareTransitionAsync(
            IWorkflowDrivenRequest request,
            string actionType,
            Guid? toStageId,
            string? comments,
            CancellationToken cancellationToken = default);

        /// <summary>Applies a prepared transition to the entity in memory. Does not save.</summary>
        void Apply(IWorkflowDrivenRequest request, WorkflowTransition transition);

        /// <summary>
        /// Puts a request that was sent back for missing information into its stage's status
        /// again, so the reviewer who asked sees it as actionable. Call it after the requester has
        /// updated the request. Returns the status it moved to, or null when the request was not
        /// waiting on anything. Does not save.
        /// </summary>
        Task<Guid?> ResumeAfterInfoProvidedAsync(
            IWorkflowDrivenRequest request,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Where the request stands and what the caller may do. <paramref name="history"/> is the
        /// request's own activity rows mapped into a common shape by the caller.
        /// </summary>
        Task<RequestWorkflowStateDto> GetStateAsync(
            IWorkflowDrivenRequest request,
            IEnumerable<WorkflowStagePass> history,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// May the caller adjust line items right now, and in what capacity? Two ways in:
        ///
        /// <list type="number">
        /// <item>the request is at a stage that allows it and they are authorized for that stage's
        ///       department — a <b>review</b>;</item>
        /// <item>the workflow has finished and they are authorized for the department now holding
        ///       the request — a <b>department correction</b>.</item>
        /// </list>
        ///
        /// The second exists because the department a request was addressed to may be the one that
        /// cut a quantity in the first place. Making it reopen the workflow to undo its own cut
        /// would send the request back to stages that approved the line untouched and have nothing
        /// to decide. Whoever cut it, fixes it — see <c>IsDepartmentCorrection</c>.
        /// </summary>
        Task<ErrorOr<ItemAdjustmentPermit>> EnsureCanAdjustItemsAsync(
            IWorkflowDrivenRequest request,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// The other half of a department correction: of the rows being changed, which were
        /// adjusted from <b>outside</b> the department doing the correcting — by a review stage,
        /// whose decision is not the department's to overwrite. Those need a reopen instead.
        ///
        /// <paramref name="adjusterByRowId"/> maps each row the caller is about to change to the
        /// engineer recorded in its <c>AdjustedById</c>. Rows nobody has adjusted are simply left
        /// out of the map — the department is making the first cut on them, which is allowed.
        ///
        /// Each request type keeps its line items in its own table, so the caller builds the map
        /// and the engine answers the membership question, using both sources the rest of the
        /// system uses (the EngineerDepartments join table and the legacy department column).
        /// </summary>
        Task<List<Guid>> FindAdjustmentsOutsideDepartmentAsync(
            IReadOnlyDictionary<Guid, Guid> adjusterByRowId,
            Guid departmentId,
            CancellationToken cancellationToken = default);
    }

    /// <summary>Permission to change a request's line items, and the capacity it was granted in.</summary>
    public class ItemAdjustmentPermit
    {
        /// <summary>
        /// The review stage the request is sitting at. <b>Null for a department correction</b> —
        /// a finished request is not at a stage.
        /// </summary>
        public RequestWorkflowStage? Stage { get; init; }

        /// <summary>
        /// True when the workflow has finished and the department holding the request is editing
        /// rather than a stage reviewing. The caller must then enforce "whoever cut it, fixes it":
        /// a row a review stage adjusted is not this department's to overwrite — that one needs
        /// <c>WorkflowActions.Reopen</c>.
        /// </summary>
        public bool IsDepartmentCorrection { get; init; }

        /// <summary>The department the caller was authorized against.</summary>
        public Guid DepartmentId { get; init; }
    }

    /// <summary>What a validated action resolves to. Produced by the engine, applied by the caller.</summary>
    public class WorkflowTransition
    {
        public Guid? FromStageId { get; init; }
        public Guid? ToStageId { get; init; }
        public Guid? FromStatusId { get; init; }
        public Guid ToStatusId { get; init; }
        public Guid? FromDepartmentId { get; init; }
        public Guid? ToDepartmentId { get; init; }

        /// <summary>Activity ActionType to record — see <c>WorkflowActivityTypes</c>.</summary>
        public string ActivityType { get; init; } = string.Empty;
        public string? Comments { get; init; }

        /// <summary>The final stage was approved: the request is now complete.</summary>
        public bool IsCompletion { get; init; }
        /// <summary>The request was rejected.</summary>
        public bool IsRejection { get; init; }

        /// <summary>
        /// The reviewer asked the requester for missing information. The request keeps its stage
        /// and department and only changes status, so it resumes where it paused.
        /// </summary>
        public bool IsInfoRequest { get; init; }

        /// <summary>
        /// Set when completion lands on a department with RequiresGoodsReceipt — the caller should
        /// run its existing goods-receipt handoff.
        /// </summary>
        public bool TriggersGoodsReceipt { get; init; }

        /// <summary>
        /// A finished request was put back onto a review stage. The caller must undo whatever
        /// completion set up — for a purchase request that means clearing the pending goods-receipt
        /// handoff, because the quantities the site was asked to receive are the very thing being
        /// reviewed again.
        /// </summary>
        public bool IsReopen { get; init; }

        /// <summary>
        /// Stages this move passed straight over because they do not apply to this request — a
        /// partner-only stage (routed by the requester's partner, with no default department)
        /// whose routing table has no entry for this requester's partner.
        ///
        /// In sequence order, and empty on every ordinary transition. The caller writes one
        /// <c>StageSkipped</c> activity row per entry so the timeline explains why the request
        /// jumped from one stage to a later one instead of the next.
        /// </summary>
        public List<SkippedStage> SkippedStages { get; init; } = new();
    }

    /// <summary>
    /// A stage a request passed over, and why — ready to write into an activity row.
    /// <paramref name="Reason"/> is bilingual in one string, because the activity log stores a
    /// single comment and both languages have to be readable from it.
    /// </summary>
    public record SkippedStage(Guid StageId, int Sequence, string? NameEn, string? NameAr, string Reason);

    /// <summary>One entry from a request's activity log, in the shape the engine needs.</summary>
    public record WorkflowStagePass(
        Guid? FromStageId,
        Guid? ToStageId,
        string? ActionType,
        Guid? EngineerId,
        string? EngineerName,
        DateTimeOffset At,
        string? Comments);
}

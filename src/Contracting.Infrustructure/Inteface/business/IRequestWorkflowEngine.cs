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
        /// True when the caller may adjust line items right now: the current stage allows it and
        /// they are authorized for that stage's department.
        /// </summary>
        Task<ErrorOr<RequestWorkflowStage>> EnsureCanAdjustItemsAsync(
            IWorkflowDrivenRequest request,
            CancellationToken cancellationToken = default);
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
    }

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

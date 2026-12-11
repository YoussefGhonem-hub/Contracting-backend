namespace Contracting.Domain.Common
{
    /// <summary>
    /// Implemented by every request type that a configurable stage workflow can drive, so one
    /// engine can advance all of them.
    ///
    /// <see cref="DepartmentId"/> is "the department that owns this request right now" — it moves
    /// as stages advance. <see cref="OriginDepartmentId"/> keeps the department it was originally
    /// submitted to, for historical reporting.
    ///
    /// <see cref="WorkflowStatusId"/> exists because the concrete types disagree on nullability
    /// (<c>EngineerRequest.StatusId</c> is non-nullable, the others are not). Each type
    /// implements it explicitly so EF never maps it as a column of its own.
    ///
    /// <see cref="WorkflowAssignedToId"/> is likewise an alias: the types name their assignee field
    /// differently (<c>assignToId</c> / <c>AssignedToId</c>) and transfer requests have none at
    /// all. The engine needs it to let a team lead delegate a stage to one of their own engineers,
    /// so it is read-only here — assignment itself stays with each service.
    ///
    /// <see cref="WorkflowRequesterId"/> is the same kind of alias for "the engineer who raised
    /// this": the types name it <c>EngineerId</c>, <c>RequestedById</c> and <c>SupervisorId</c>.
    /// The engine needs it to look up the requester's partner for a partner-routed stage. Read-only
    /// — the requester is set once, at creation, by each service.
    /// </summary>
    public interface IWorkflowDrivenRequest
    {
        Guid Id { get; }
        Guid? WorkflowId { get; set; }
        Guid? CurrentStageId { get; set; }
        Guid? DepartmentId { get; set; }
        Guid? OriginDepartmentId { get; set; }
        Guid? WorkflowStatusId { get; set; }
        Guid? WorkflowAssignedToId { get; }
        Guid? WorkflowRequesterId { get; }
    }
}

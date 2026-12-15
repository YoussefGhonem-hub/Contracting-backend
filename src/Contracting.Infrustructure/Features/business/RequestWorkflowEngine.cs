using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.Constants;
using Contracting.Shared.CurrentUser;
using ErrorOr;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Infrustructure.Features.business;

/// <inheritdoc cref="IRequestWorkflowEngine"/>
public class RequestWorkflowEngine : IRequestWorkflowEngine
{
    private readonly ApplicationDbContext _db;

    public RequestWorkflowEngine(ApplicationDbContext db) => _db = db;

    // ---------------- ATTACH ----------------

    public async Task<RequestWorkflowStage?> AttachAsync(
        IWorkflowDrivenRequest request,
        string requestType,
        CancellationToken cancellationToken = default)
    {
        if (!RequestTypeKeys.IsWorkflowable(requestType)) return null;
        if (request.DepartmentId is null || request.DepartmentId == Guid.Empty) return null;

        // The workflow is configured per branch, and the branch comes from the department the
        // request was submitted to. That same department also selects the workflow: it may have
        // one of its own, otherwise it follows the branch default. Read it before the lines below
        // overwrite DepartmentId with the first stage's department.
        var addressedDepartmentId = request.DepartmentId.Value;

        var branchId = await _db.Departmentes
            .AsNoTracking()
            .Where(d => d.Id == addressedDepartmentId)
            .Select(d => (Guid?)d.BranchId)
            .FirstOrDefaultAsync(cancellationToken);

        if (branchId is null) return null;

        var stages = await LoadActiveStagesAsync(
            branchId.Value, requestType, addressedDepartmentId, cancellationToken);
        if (stages.Count == 0) return null;

        // Stages may be partner-routed, so the department each one lands in has to be resolved
        // rather than read straight off the stage — and a partner-only stage resolves to nothing
        // for a requester who is not one of its partners. The request therefore starts at the
        // first stage that actually applies to it, not blindly at sequence 1.
        var partnerId = await GetRequesterPartnerIdAsync(request, cancellationToken);
        var stageDepartments = await ResolveStageDepartmentsAsync(stages, partnerId, cancellationToken);

        var first = stages.FirstOrDefault(s => stageDepartments[s.Id].HasValue);

        // Every stage was partner-only and none of them covers this requester. Saving a workflow
        // like that is refused, so this can only be old or hand-edited configuration: fall back to
        // attaching nothing, which leaves the request on its ordinary status ladder rather than
        // parking it at a stage nobody owns.
        if (first is null) return null;

        var firstDepartmentId = stageDepartments[first.Id]!.Value;

        // DepartmentId becomes "where the request is now"; OriginDepartmentId remembers where it
        // was submitted. For a workflow whose first stage is the submitting department these are
        // the same, which is the normal case.
        request.OriginDepartmentId = request.DepartmentId;
        request.WorkflowId = first.RequestWorkflowId;
        request.CurrentStageId = first.Id;
        request.DepartmentId = firstDepartmentId;
        request.WorkflowStatusId = first.StatusId;

        return first;
    }

    // ---------------- TRANSITION ----------------

    public async Task<ErrorOr<WorkflowTransition>> PrepareTransitionAsync(
        IWorkflowDrivenRequest request,
        string actionType,
        Guid? toStageId,
        string? comments,
        CancellationToken cancellationToken = default)
    {
        if (request.WorkflowId is null)
            return Error.Validation("Workflow.NotWorkflowDriven",
                "This request is not running a workflow.");

        // Reopening is the one action that applies to a request with NO current stage — that is
        // precisely its precondition — so it is handled before the check below rejects exactly
        // that state.
        if (WorkflowActions.Is(actionType, WorkflowActions.Reopen))
            return await BuildReopenAsync(request, toStageId, comments, cancellationToken);

        if (request.CurrentStageId is null)
            return Error.Validation("Workflow.NotWorkflowDriven",
                "This request is not running a workflow.");

        var stages = await LoadStagesAsync(request.WorkflowId.Value, cancellationToken);
        if (stages.Count == 0)
            return Error.Failure("Workflow.NoStages",
                "The workflow attached to this request has no stages.");

        var current = stages.FirstOrDefault(s => s.Id == request.CurrentStageId.Value);
        if (current is null)
            return Error.Failure("Workflow.StageNotInWorkflow",
                "The request's current stage does not belong to its workflow.");

        // Terminal states accept nothing further.
        var currentStatus = await _db.Statuses.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == (request.WorkflowStatusId ?? Guid.Empty), cancellationToken);
        if (currentStatus.IsTerminal())
            return Error.Validation("Workflow.AlreadyTerminal",
                "This request has been rejected or cancelled and accepts no further action.");

        // Resolved once here and threaded through: every stage in this workflow mapped to the
        // department that actually reviews it for *this* request's requester. A partner-routed
        // stage belongs to the requester's partner department, so authorization has to be checked
        // against that department and not against the stage's fixed fallback — otherwise the
        // fallback department's lead could action a stage that was never routed to them, and the
        // partner department that the request is actually sitting in could not.
        var stageDepartments = await ResolveStageDepartmentsAsync(request, stages, cancellationToken);

        // The request is sitting here, so this stage resolved when it arrived. Falling back to the
        // request's own department covers configuration edited underneath an in-flight request.
        var currentDepartmentId = stageDepartments[current.Id] ?? request.DepartmentId ?? Guid.Empty;

        var authorized = await IsAuthorizedForStageAsync(
            currentDepartmentId, request.WorkflowAssignedToId, cancellationToken);
        if (authorized.IsError) return authorized.Errors;

        if (WorkflowActions.Is(actionType, WorkflowActions.Approve))
            return await BuildApproveAsync(request, stages, current, stageDepartments, comments, cancellationToken);

        if (WorkflowActions.Is(actionType, WorkflowActions.Return))
            return BuildReturn(request, stages, current, stageDepartments, toStageId, comments);

        if (WorkflowActions.Is(actionType, WorkflowActions.Reject))
            return await BuildRejectAsync(request, current, comments, cancellationToken);

        if (WorkflowActions.Is(actionType, WorkflowActions.MissingInfo))
            return await BuildMissingInfoAsync(request, current, currentStatus, comments, cancellationToken);

        return Error.Validation("Workflow.UnknownAction",
            $"Unknown workflow action '{actionType}'. Valid values: {string.Join(", ", WorkflowActions.All)}.");
    }

    /// <summary>
    /// Puts a request whose workflow has finished back onto a review stage.
    ///
    /// Only the department currently holding the request may do this — the one the workflow handed
    /// it to, which is the department that discovers the problem (Purchasing cannot buy the rest of
    /// a quantity a review cut). Authorization therefore runs against
    /// <c>request.DepartmentId</c>, not against a stage: the request is not at one.
    ///
    /// <paramref name="toStageId"/> names the stage to go back to. Omitted, it picks the LAST stage
    /// that can adjust items, because adjusting items is the reason to reopen; falling back to the
    /// last stage overall would otherwise drop the request at a stage that cannot change anything.
    /// Picking the last rather than the first keeps the re-review as short as the configuration
    /// allows — the caller can still name an earlier stage to send it further back.
    ///
    /// A reason is mandatory. Reopening undoes a completion that people have already acted on, so
    /// the trail has to say why.
    /// </summary>
    private async Task<ErrorOr<WorkflowTransition>> BuildReopenAsync(
        IWorkflowDrivenRequest request,
        Guid? toStageId,
        string? comments,
        CancellationToken cancellationToken)
    {
        if (request.CurrentStageId is not null)
            return Error.Validation("Workflow.NotCompleted",
                "This request is still inside its workflow. Use return to send it to an earlier stage.");

        if (string.IsNullOrWhiteSpace(comments))
            return Error.Validation("Workflow.ReopenReasonRequired",
                "Say why the request is being reopened.");

        var stages = await LoadStagesAsync(request.WorkflowId!.Value, cancellationToken);
        if (stages.Count == 0)
            return Error.Failure("Workflow.NoStages",
                "The workflow attached to this request has no stages.");

        // Which stages apply to THIS requester — a partner-only stage their partner is not routed
        // to was skipped the first time round and cannot be reopened at.
        var partnerId = await GetRequesterPartnerIdAsync(request, cancellationToken);
        var stageDepartments = await ResolveStageDepartmentsAsync(stages, partnerId, cancellationToken);

        RequestWorkflowStage? target;
        if (toStageId.HasValue && toStageId.Value != Guid.Empty)
        {
            target = stages.FirstOrDefault(s => s.Id == toStageId.Value);
            if (target is null)
                return Error.Validation("Workflow.StageNotInWorkflow",
                    "The stage to reopen at does not belong to this request's workflow.");

            if (!stageDepartments[target.Id].HasValue)
                return Error.Validation("Workflow.StageNotApplicable",
                    "That stage was skipped for this request — the requester's partner is not routed to it "
                    + "and the stage has no default department — so there is nobody there to reopen it at.");
        }
        else
        {
            target = stages.Where(s => s.CanAdjustItems && stageDepartments[s.Id].HasValue)
                           .OrderBy(s => s.Sequence)
                           .LastOrDefault();
            if (target is null)
                return Error.Validation("Workflow.NoAdjustableStage",
                    "This workflow has no stage that can adjust line items for this request, so there is nothing to reopen it at. Name a stage explicitly if you still want to.");
        }

        // The department holding the request now is the one allowed to reopen it.
        var holdingDepartmentId = request.DepartmentId ?? Guid.Empty;
        if (holdingDepartmentId == Guid.Empty)
            return Error.Validation("Workflow.NoDepartment",
                "This request is not in a department, so there is nobody to authorize reopening it.");

        var authorized = await IsAuthorizedForStageAsync(
            holdingDepartmentId, request.WorkflowAssignedToId, cancellationToken);
        if (authorized.IsError) return authorized.Errors;

        var targetDepartmentId = stageDepartments[target.Id]!.Value;

        return new WorkflowTransition
        {
            FromStageId      = null,              // it was not at a stage
            ToStageId        = target.Id,
            FromStatusId     = request.WorkflowStatusId,
            ToStatusId       = target.StatusId,
            FromDepartmentId = request.DepartmentId,
            ToDepartmentId   = targetDepartmentId,
            ActivityType     = WorkflowActivityTypes.WorkflowReopened,
            Comments         = comments,
            IsReopen         = true
        };
    }

    private async Task<ErrorOr<WorkflowTransition>> BuildApproveAsync(
        IWorkflowDrivenRequest request,
        List<RequestWorkflowStage> stages,
        RequestWorkflowStage current,
        IReadOnlyDictionary<Guid, Guid?> stageDepartments,
        string? comments,
        CancellationToken cancellationToken)
    {
        // Not simply "the next stage": a partner-only stage that this requester's partner is not
        // routed to has no department to review them at, so it is passed over. Everything
        // in between is recorded on the transition, so the timeline says which steps were skipped
        // and the stepper can explain why.
        var next = NextApplicableStage(stages, stageDepartments, current.Sequence);

        var passedOver = stages
            .Where(s => s.Sequence > current.Sequence
                     && (next is null || s.Sequence < next.Sequence)
                     && !stageDepartments[s.Id].HasValue)
            .OrderBy(s => s.Sequence)
            .ToList();

        var skipped = new List<SkippedStage>();
        if (passedOver.Count > 0)
        {
            var partner = await GetRequesterPartnerAsync(request, cancellationToken);
            var (en, ar) = BuildSkipReason(partner.Id, partner.NameEn, partner.NameAr);
            skipped = passedOver
                .Select(s => new SkippedStage(s.Id, s.Sequence, s.NameEn, s.NameAr, $"{en} / {ar}"))
                .ToList();
        }

        // Final stage (or nothing after it): approving completes the request, and it lands in the
        // department it was originally addressed to.
        //
        // The stages are a review gate — the requirement is an intermediate review "before
        // requests reach Procurement", so Procurement here means whoever the requester actually
        // sent it to. Resting it in the last reviewer's department instead would mean a request
        // raised to Purchasing finishes inside Engineering and Purchasing never sees it.
        // Falls back to the final stage's department for rows with no recorded origin.
        if (current.IsFinal || next is null)
        {
            var destinationDepartmentId = request.OriginDepartmentId
                ?? stageDepartments[current.Id]
                ?? request.DepartmentId
                ?? Guid.Empty;

            var requiresGoodsReceipt = destinationDepartmentId != Guid.Empty
                && await _db.Departmentes.AsNoTracking()
                    .AnyAsync(d => d.Id == destinationDepartmentId && d.RequiresGoodsReceipt, cancellationToken);

            return new WorkflowTransition
            {
                FromStageId = current.Id,
                // The workflow is over, so the request is no longer sitting *at* a stage. Leaving
                // the last stage set made the request look workflow-driven for ever, which meant
                // the department it was handed to could never do its normal work on it — no
                // status change, no timeline. The review gate is passed; from here it is an
                // ordinary request again. FromStageId above keeps the audit trail intact.
                ToStageId = null,
                FromStatusId = request.WorkflowStatusId,
                ToStatusId = current.StatusId,
                FromDepartmentId = request.DepartmentId,
                ToDepartmentId = destinationDepartmentId,
                ActivityType = WorkflowActivityTypes.WorkflowCompleted,
                Comments = comments,
                IsCompletion = true,
                TriggersGoodsReceipt = requiresGoodsReceipt,
                SkippedStages = skipped
            };
        }

        return new WorkflowTransition
        {
            FromStageId = current.Id,
            ToStageId = next.Id,
            FromStatusId = request.WorkflowStatusId,
            ToStatusId = next.StatusId,
            FromDepartmentId = request.DepartmentId,
            // The next stage may be partner-routed, so this is the department resolved for this
            // request's requester, not the stage's configured fallback.
            ToDepartmentId = stageDepartments[next.Id]!.Value,
            ActivityType = WorkflowActivityTypes.StageApproved,
            Comments = comments,
            SkippedStages = skipped
        };
    }

    private static ErrorOr<WorkflowTransition> BuildReturn(
        IWorkflowDrivenRequest request,
        List<RequestWorkflowStage> stages,
        RequestWorkflowStage current,
        IReadOnlyDictionary<Guid, Guid?> stageDepartments,
        Guid? toStageId,
        string? comments)
    {
        // Sending work back is a judgement someone downstream has to act on, so it must say why.
        if (string.IsNullOrWhiteSpace(comments))
            return Error.Validation("Workflow.CommentRequired",
                "A comment is required when returning a request to an earlier stage.");

        RequestWorkflowStage? target;
        if (toStageId.HasValue && toStageId.Value != Guid.Empty)
        {
            target = stages.FirstOrDefault(s => s.Id == toStageId.Value);
            if (target is null)
                return Error.NotFound("Workflow.StageNotFound",
                    "The stage to return to does not belong to this workflow.");

            if (target.Sequence >= current.Sequence)
                return Error.Validation("Workflow.NotAnEarlierStage",
                    "A request can only be returned to a stage earlier than the current one.");

            // A partner-only stage that this requester's partner is not routed to was never
            // reviewed on the way up and has no department to send it back to.
            if (!stageDepartments[target.Id].HasValue)
                return Error.Validation("Workflow.StageNotApplicable",
                    "That stage was skipped for this request — the requester's partner is not routed to it "
                    + "and the stage has no default department — so there is nobody there to send it back to.");
        }
        else
        {
            // Default: one stage back — the last earlier stage that actually applies to this
            // request, so the default never lands on a step that was skipped on the way up.
            target = stages.Where(s => s.Sequence < current.Sequence)
                           .OrderBy(s => s.Sequence)
                           .LastOrDefault(s => stageDepartments[s.Id].HasValue);
            if (target is null)
                return Error.Validation("Workflow.AtFirstStage",
                    "This request is at the first stage and cannot be returned any further.");
        }

        return new WorkflowTransition
        {
            FromStageId = current.Id,
            ToStageId = target.Id,
            FromStatusId = request.WorkflowStatusId,
            ToStatusId = target.StatusId,
            FromDepartmentId = request.DepartmentId,
            // Returning has to land in the same department that stage was routed to on the way
            // up, so the reviewer who already saw it is the one who sees it again.
            ToDepartmentId = stageDepartments[target.Id]!.Value,
            ActivityType = WorkflowActivityTypes.StageReturned,
            Comments = comments
        };
    }

    private async Task<ErrorOr<WorkflowTransition>> BuildRejectAsync(
        IWorkflowDrivenRequest request,
        RequestWorkflowStage current,
        string? comments,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(comments))
            return Error.Validation("Workflow.CommentRequired",
                "A comment is required when rejecting a request.");

        var rejectedId = await _db.Statuses.AsNoTracking()
            .Where(s => s.Code == MasterStatusCodes.Rejected)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (rejectedId is null)
            return Error.Failure("Workflow.RejectedStatusMissing",
                "The 'Rejected' status is not configured in this system.");

        return new WorkflowTransition
        {
            FromStageId = current.Id,
            ToStageId = current.Id,
            FromStatusId = request.WorkflowStatusId,
            ToStatusId = rejectedId.Value,
            FromDepartmentId = request.DepartmentId,
            ToDepartmentId = request.DepartmentId,
            ActivityType = WorkflowActivityTypes.StageRejected,
            Comments = comments,
            IsRejection = true
        };
    }

    /// <summary>
    /// Sends the request back to whoever raised it for missing information, without losing its
    /// place: the stage and the owning department stay exactly as they are, only the status
    /// changes. <see cref="ResumeAfterInfoProvidedAsync"/> puts the status back once the requester
    /// has updated it.
    /// </summary>
    private async Task<ErrorOr<WorkflowTransition>> BuildMissingInfoAsync(
        IWorkflowDrivenRequest request,
        RequestWorkflowStage current,
        Status? currentStatus,
        string? comments,
        CancellationToken cancellationToken)
    {
        // The requester has to be told what is actually missing, or the request just bounces back.
        if (string.IsNullOrWhiteSpace(comments))
            return Error.Validation("Workflow.CommentRequired",
                "Say what information is missing — the requester needs to know what to add.");

        if (currentStatus.Is(StatusKinds.PendingInfo))
            return Error.Validation("Workflow.AlreadyAwaitingInfo",
                "This request is already waiting on the requester for more information.");

        var pendingInfoStatusId = await ResolvePendingInfoStatusIdAsync(cancellationToken);
        if (pendingInfoStatusId is null)
            return Error.Failure("Workflow.MissingInfoStatusMissing",
                "The 'Missing Information' status is not configured in this system.");

        return new WorkflowTransition
        {
            // Stage and department unchanged — this is a pause, not a move. That is what lets the
            // request pick up at the same stage instead of starting the workflow over.
            FromStageId = current.Id,
            ToStageId = current.Id,
            FromStatusId = request.WorkflowStatusId,
            ToStatusId = pendingInfoStatusId.Value,
            FromDepartmentId = request.DepartmentId,
            ToDepartmentId = request.DepartmentId,
            ActivityType = WorkflowActivityTypes.InfoRequested,
            Comments = comments,
            IsInfoRequest = true
        };
    }

    /// <summary>
    /// Puts a request that was waiting on the requester back into its stage's status, so the
    /// reviewer who asked for the information sees it as actionable again. Returns the status it
    /// moved to, or null when the request was not waiting on anything. Does not save.
    /// </summary>
    public async Task<Guid?> ResumeAfterInfoProvidedAsync(
        IWorkflowDrivenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.WorkflowId is null || request.CurrentStageId is null) return null;

        var currentStatus = await _db.Statuses.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == (request.WorkflowStatusId ?? Guid.Empty), cancellationToken);

        if (!currentStatus.Is(StatusKinds.PendingInfo)) return null;

        var stage = await _db.RequestWorkflowStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.CurrentStageId.Value, cancellationToken);
        if (stage is null) return null;

        request.WorkflowStatusId = stage.StatusId;
        return stage.StatusId;
    }

    private async Task<Guid?> ResolvePendingInfoStatusIdAsync(CancellationToken cancellationToken)
    {
        // Prefer the semantic kind; fall back to the known code for a database whose kinds were
        // never filled in.
        var byKind = await _db.Statuses.AsNoTracking()
            .Where(s => s.Kind == StatusKinds.PendingInfo)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (byKind is not null) return byKind;

        return await _db.Statuses.AsNoTracking()
            .Where(s => s.Code == MasterStatusCodes.MissingInformation)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void Apply(IWorkflowDrivenRequest request, WorkflowTransition transition)
    {
        request.CurrentStageId = transition.ToStageId;
        request.WorkflowStatusId = transition.ToStatusId;
        request.DepartmentId = transition.ToDepartmentId;
    }

    // ---------------- STATE ----------------

    public async Task<RequestWorkflowStateDto> GetStateAsync(
        IWorkflowDrivenRequest request,
        IEnumerable<WorkflowStagePass> history,
        CancellationToken cancellationToken = default)
    {
        if (request.WorkflowId is null)
            return new RequestWorkflowStateDto { HasWorkflow = false };

        var workflow = await _db.RequestWorkflows.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == request.WorkflowId.Value, cancellationToken);

        var stages = await LoadStagesAsync(request.WorkflowId.Value, cancellationToken);
        if (stages.Count == 0)
            return new RequestWorkflowStateDto { HasWorkflow = false };

        // The stepper must show the departments this request is actually travelling through, so a
        // partner-routed stage reads as the requester's partner department rather than the fixed
        // fallback nobody will ever see.
        // The partner is named in the skip reason, so the stepper says *which* partner is not
        // routed rather than leaving the reader to work it out.
        var partner = await GetRequesterPartnerAsync(request, cancellationToken);
        var stageDepartments = await ResolveStageDepartmentsAsync(stages, partner.Id, cancellationToken);

        var departmentIds = stageDepartments.Values.Where(v => v.HasValue).Select(v => v!.Value).Distinct().ToList();
        if (request.OriginDepartmentId.HasValue) departmentIds.Add(request.OriginDepartmentId.Value);

        var departments = await _db.Departmentes.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .Select(d => new { d.Id, d.nameEn, d.nameAr })
            .ToListAsync(cancellationToken);

        var current = stages.FirstOrDefault(s => s.Id == request.CurrentStageId);
        var currentStatus = await _db.Statuses.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == (request.WorkflowStatusId ?? Guid.Empty), cancellationToken);

        var isRejected = currentStatus.Is(StatusKinds.Rejected) || currentStatus.Is(StatusKinds.Cancelled);
        var passes = history.OrderBy(h => h.At).ToList();

        // Completion clears CurrentStageId — the request has left the workflow. A workflow id with
        // no current stage is therefore the signal that it finished, and the activity log
        // corroborates it. (A rejected request keeps its stage so the stepper can show where it
        // was turned down.)
        var isComplete = current is null
            && passes.Any(p => p.ActionType == WorkflowActivityTypes.WorkflowCompleted);

        var stageStates = new List<RequestWorkflowStageStateDto>();
        foreach (var stage in stages)
        {
            var stageDepartmentId = stageDepartments[stage.Id];
            var dept = departments.FirstOrDefault(d => d.Id == (stageDepartmentId ?? Guid.Empty));
            var lastPassFrom = passes.LastOrDefault(p => p.FromStageId == stage.Id);

            // A partner-only stage with nobody to review this particular requester. The stage is
            // still listed — it is part of the workflow — but marked skipped and told why, so the
            // stepper explains the jump instead of looking like a step went missing.
            var isSkipped = !stageDepartmentId.HasValue;
            string? skipEn = null, skipAr = null;
            if (isSkipped)
                (skipEn, skipAr) = BuildSkipReason(partner.Id, partner.NameEn, partner.NameAr);

            string state;
            if (isSkipped)
                state = RequestWorkflowStageStates.Skipped;
            else if (isComplete)
                // Every stage was passed to get here.
                state = RequestWorkflowStageStates.Approved;
            else if (isRejected && current is not null && stage.Id == current.Id)
                state = RequestWorkflowStageStates.Rejected;
            else if (current is not null && stage.Sequence < current.Sequence)
                state = RequestWorkflowStageStates.Approved;
            else if (current is not null && stage.Id == current.Id)
                state = RequestWorkflowStageStates.Current;
            else if (lastPassFrom is not null)
                // Past this stage once, then returned behind it — the earlier approval no longer stands.
                state = RequestWorkflowStageStates.Returned;
            else
                state = RequestWorkflowStageStates.Pending;

            stageStates.Add(new RequestWorkflowStageStateDto
            {
                StageId = stage.Id,
                Sequence = stage.Sequence,
                NameEn = stage.NameEn,
                NameAr = stage.NameAr,
                DepartmentId = stageDepartmentId,
                DepartmentNameEn = dept?.nameEn,
                DepartmentNameAr = dept?.nameAr,
                StatusId = stage.StatusId,
                CanAdjustItems = stage.CanAdjustItems,
                IsFinal = stage.IsFinal,
                IsSkipped = isSkipped,
                SkipReasonEn = skipEn,
                SkipReasonAr = skipAr,
                State = state,
                ActionedById = lastPassFrom?.EngineerId,
                ActionedByName = lastPassFrom?.EngineerName,
                ActionedAt = lastPassFrom?.At,
                Comments = lastPassFrom?.Comments
            });
        }

        var finalStage = stages.LastOrDefault(s => s.IsFinal) ?? stages[^1];
        var destinationId = request.OriginDepartmentId
            ?? stageDepartments[finalStage.Id]
            ?? request.DepartmentId;
        var destination = departments.FirstOrDefault(d => d.Id == (destinationId ?? Guid.Empty));

        var state2 = new RequestWorkflowStateDto
        {
            HasWorkflow = true,
            WorkflowId = request.WorkflowId,
            Version = workflow?.Version ?? 1,
            WorkflowNameEn = workflow?.NameEn,
            WorkflowNameAr = workflow?.NameAr,
            CurrentStageId = current?.Id,
            // A finished workflow has no current stage; reporting the last sequence keeps the
            // "3 of 3" header reading sensibly instead of dropping to "0 of 3".
            CurrentSequence = current?.Sequence ?? (isComplete ? stages.Count : 0),
            TotalStages = stages.Count,
            // What this particular request actually goes through, once partner-only stages that
            // do not cover its requester are taken out. TotalStages still counts every configured
            // stage, so an existing "x of y" header keeps working unchanged.
            ApplicableStages = stageStates.Count(s => !s.IsSkipped),
            SkippedStageIds = stageStates.Where(s => s.IsSkipped).Select(s => s.StageId).ToList(),
            DestinationDepartmentId = destinationId,
            DestinationDepartmentNameEn = destination?.nameEn,
            DestinationDepartmentNameAr = destination?.nameAr,
            IsComplete = isComplete,
            IsRejected = isRejected,
            IsAwaitingInfo = currentStatus.Is(StatusKinds.PendingInfo),
            Stages = stageStates
        };

        if (current is null || isRejected || isComplete)
        {
            // Completed is not "blocked": the review is finished and the owning department now
            // handles the request normally, so the client should fall back to its ordinary
            // status/assignment UI rather than show a workflow obstruction.
            state2.BlockedReason = isRejected ? "This request has been rejected." : null;

            // A finished request can be sent back for another review — the department holding it is
            // the one that finds out the approved quantities do not work. Rejected is terminal and
            // stays that way.
            if (isComplete && !isRejected && request.DepartmentId.HasValue)
            {
                var mayAct = await IsAuthorizedForStageAsync(
                    request.DepartmentId.Value, request.WorkflowAssignedToId, cancellationToken);

                if (!mayAct.IsError)
                {
                    var reopenTargets = stages
                        .Where(s => s.CanAdjustItems && stageDepartments[s.Id].HasValue)
                        .ToList();
                    if (reopenTargets.Count > 0)
                    {
                        state2.CanReopen = true;
                        state2.ReopenableStageIds = reopenTargets.Select(s => s.Id).ToList();
                    }

                    // The holding department may correct its own adjustments without reopening.
                    // Which rows is not the engine's business — it does not know the item tables —
                    // so the flag says "the edit screen is available", and the per-row rule
                    // ("a row a review stage cut needs a reopen") is enforced on submit.
                    state2.CanAdjustItems = true;
                    state2.IsDepartmentCorrection = true;
                }
            }

            return state2;
        }

        var authorized = await IsAuthorizedForStageAsync(
            stageDepartments[current.Id] ?? request.DepartmentId ?? Guid.Empty,
            request.WorkflowAssignedToId, cancellationToken);
        if (authorized.IsError)
        {
            state2.BlockedReason = authorized.FirstError.Description;
            return state2;
        }

        state2.CanApprove = true;
        state2.CanReject = true;
        // Only an earlier stage that applies to this request counts — a skipped one was never
        // reviewed and has nobody to send it back to.
        state2.CanReturn = stages.Any(s => s.Sequence < current.Sequence && stageDepartments[s.Id].HasValue);
        state2.CanAdjustItems = current.CanAdjustItems;

        // Available at every stage, including the first, which has no earlier stage to return to.
        // Not offered twice while the request is already out with the requester.
        state2.CanRequestInfo = !state2.IsAwaitingInfo;
        return state2;
    }

    // ---------------- ITEM ADJUSTMENT ----------------

    public async Task<ErrorOr<ItemAdjustmentPermit>> EnsureCanAdjustItemsAsync(
        IWorkflowDrivenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.WorkflowId is null)
            return Error.Validation("Workflow.NotWorkflowDriven",
                "This request is not running a workflow, so there is no review stage to adjust items in.");

        // ── Department correction ────────────────────────────────────────────────────
        // The workflow is over and the request is sitting with the department it was addressed to.
        // That department may itself have cut a quantity — nothing says the only cuts come from
        // review stages — and when the site disputes its own cut, sending the request back through
        // stages that approved the line untouched would ask them to re-decide something they never
        // decided. So the holding department may edit directly, under the same team-lead /
        // assignee rules. The caller enforces the other half of the rule: it may only touch rows
        // that a review stage did NOT adjust.
        if (request.CurrentStageId is null)
        {
            var holdingDepartmentId = request.DepartmentId ?? Guid.Empty;
            if (holdingDepartmentId == Guid.Empty)
                return Error.Validation("Workflow.NoDepartment",
                    "This request is not in a department, so there is nobody authorized to adjust its items.");

            var mayCorrect = await IsAuthorizedForStageAsync(
                holdingDepartmentId, request.WorkflowAssignedToId, cancellationToken);
            if (mayCorrect.IsError) return mayCorrect.Errors;

            return new ItemAdjustmentPermit
            {
                Stage = null,
                IsDepartmentCorrection = true,
                DepartmentId = holdingDepartmentId
            };
        }

        var stage = await _db.RequestWorkflowStages.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.CurrentStageId.Value, cancellationToken);

        if (stage is null)
            return Error.Failure("Workflow.StageNotFound", "The request's current stage no longer exists.");

        if (!stage.CanAdjustItems)
            return Error.Validation("Workflow.StageCannotAdjustItems",
                "The stage this request is currently at does not allow adjusting line items.");

        var partnerId = await GetRequesterPartnerIdAsync(request, cancellationToken);
        // The request is sitting at this stage, so it resolved when it arrived here; the request's
        // own department covers configuration that was edited underneath it since.
        var stageDepartmentId = await ResolveStageDepartmentAsync(stage, partnerId, cancellationToken)
            ?? request.DepartmentId ?? Guid.Empty;

        var authorized = await IsAuthorizedForStageAsync(
            stageDepartmentId, request.WorkflowAssignedToId, cancellationToken);
        if (authorized.IsError) return authorized.Errors;

        return new ItemAdjustmentPermit
        {
            Stage = stage,
            IsDepartmentCorrection = false,
            DepartmentId = stageDepartmentId
        };
    }

    public async Task<List<Guid>> FindAdjustmentsOutsideDepartmentAsync(
        IReadOnlyDictionary<Guid, Guid> adjusterByRowId,
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        if (adjusterByRowId.Count == 0 || departmentId == Guid.Empty) return new List<Guid>();

        var engineerIds = adjusterByRowId.Values.Distinct().ToList();

        // IgnoreQueryFilters on both: an adjuster who has since been soft-deleted, or whose
        // membership row was tidied away, must not suddenly read as an outsider and turn a row the
        // department legitimately owns into one it is locked out of.
        var viaJoinTable = await _db.EngineerDepartments.AsNoTracking().IgnoreQueryFilters()
            .Where(ed => engineerIds.Contains(ed.EngineerId) && ed.DepartmentId == departmentId)
            .Select(ed => ed.EngineerId)
            .ToListAsync(cancellationToken);

        var viaLegacyColumn = await _db.Engineers.AsNoTracking().IgnoreQueryFilters()
            .Where(e => engineerIds.Contains(e.Id) && e.DepartmentId == departmentId)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        var inDepartment = viaJoinTable.Concat(viaLegacyColumn).ToHashSet();

        return adjusterByRowId
            .Where(kv => !inDepartment.Contains(kv.Value))
            .Select(kv => kv.Key)
            .ToList();
    }

    // ---------------- AUTHORIZATION ----------------

    /// <summary>
    /// Who may act on a stage, using the same rules the rest of the system already applies to a
    /// request's department:
    ///
    /// <list type="bullet">
    /// <item>an admin, always;</item>
    /// <item>the stage department's team lead;</item>
    /// <item>the engineer the request is <b>assigned to</b>, so a team lead who is not the one
    ///       reviewing can delegate the stage to one of their own engineers;</item>
    /// <item>any engineer in the department when it has no team lead.</item>
    /// </list>
    ///
    /// <paramref name="assignedToId"/> is the request's current assignee. An assignee who has
    /// since left the department does not inherit the stage — the membership check still applies.
    ///
    /// <paramref name="stageDepartmentId"/> is the stage's <b>resolved</b> department, not
    /// <c>stage.DepartmentId</c>. For a partner-routed stage those differ, and taking the raw
    /// column would hand the stage to the fallback department's lead while locking out the partner
    /// department the request is actually sitting in. The caller resolves it; this method only
    /// enforces.
    /// </summary>
    private async Task<ErrorOr<Success>> IsAuthorizedForStageAsync(
        Guid stageDepartmentId,
        Guid? assignedToId,
        CancellationToken cancellationToken)
    {
        var roles = CurrentUser.Roles;
        if (roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                        || r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase)))
            return Result.Success;

        if (!Guid.TryParse(CurrentUser.UserId, out var userId))
            return Error.Unauthorized("Workflow.Unauthorized", "You are not signed in.");

        var engineerId = await _db.Engineers.AsNoTracking()
            .Where(e => e.ApplicationUserId == userId && !e.IsDeleted)
            .Select(e => e.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (engineerId == Guid.Empty)
            return Error.Unauthorized("Workflow.Unauthorized",
                "Your account is not linked to an engineer record.");

        if (await IsTeamLeadOfAsync(engineerId, stageDepartmentId, cancellationToken))
            return Result.Success;

        var isMember = await IsMemberOfAsync(engineerId, stageDepartmentId, cancellationToken);

        if (!isMember)
            return Error.Forbidden("Workflow.Unauthorized",
                "This request is waiting on another department.");

        // The team lead delegated this request to this engineer, so the stage is theirs to review:
        // adjust quantities, approve, return, reject or ask the requester for more.
        if (assignedToId.HasValue && assignedToId.Value == engineerId)
            return Result.Success;

        // A plain member of the stage's department. If the department has a team lead, the stage is
        // theirs until they assign it to someone; otherwise any member may act — a department with
        // no lead must not be a dead end, which is how the rest of the system has always treated
        // one.
        var departmentHasTeamLead = await DepartmentHasTeamLeadAsync(stageDepartmentId, cancellationToken);
        if (departmentHasTeamLead)
            return Error.Forbidden("Workflow.TeamLeadOnly",
                "Only the team lead of this department, or the engineer they assign it to, can action this stage.");

        return Result.Success;
    }

    /// <summary>
    /// Is this engineer the team lead of this department?
    ///
    /// Two sources, deliberately the same two <see cref="DepartmentHasTeamLeadAsync"/> uses:
    /// the EngineerDepartments role, and — for engineers that predate that table — the legacy
    /// department column combined with the identity-level Team Lead role.
    ///
    /// The pair has to stay in step. When "does this department have a lead?" counted the legacy
    /// shape but "is this person its lead?" did not, a department could be judged to have a lead
    /// that nobody satisfied: every member was told only the team lead may act, and the supposed
    /// lead was not recognised as one. Nobody could action the stage at all.
    /// </summary>
    private async Task<bool> IsTeamLeadOfAsync(Guid engineerId, Guid departmentId, CancellationToken cancellationToken)
    {
        var viaDeptRole = await _db.EngineerDepartments.AsNoTracking()
            .AnyAsync(ed => ed.EngineerId == engineerId
                         && ed.DepartmentId == departmentId
                         && ed.Engineer != null && !ed.Engineer.IsDeleted
                         && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer,
                      cancellationToken);
        if (viaDeptRole) return true;

        return await (from eng in _db.Engineers
                      join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                      join role in _db.Roles on userRole.RoleId equals role.Id
                      where eng.Id == engineerId
                            && eng.DepartmentId == departmentId
                            && role.Name == RoleNames.Teamleadengineer
                      select eng.Id).AnyAsync(cancellationToken);
    }

    private async Task<bool> IsMemberOfAsync(Guid engineerId, Guid departmentId, CancellationToken cancellationToken)
        => await _db.EngineerDepartments.AsNoTracking()
               .AnyAsync(ed => ed.EngineerId == engineerId && ed.DepartmentId == departmentId, cancellationToken)
        || await _db.Engineers.AsNoTracking()
               .AnyAsync(e => e.Id == engineerId && e.DepartmentId == departmentId, cancellationToken);

    /// <summary>
    /// Does this department have a team lead who could actually act? Mirrors
    /// <see cref="IsTeamLeadOfAsync"/> exactly — see the note there for why that matters.
    /// </summary>
    private async Task<bool> DepartmentHasTeamLeadAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        // A soft-deleted engineer cannot sign in, so counting one as the department's lead makes
        // the department look led while nobody can actually act on its stage. The soft-delete
        // filter already excludes them from _db.Engineers below; EngineerDepartments rows survive
        // their engineer's deletion, so that side has to say so explicitly.
        var viaDeptRole = await _db.EngineerDepartments.AsNoTracking()
            .AnyAsync(ed => ed.DepartmentId == departmentId
                         && ed.Engineer != null && !ed.Engineer.IsDeleted
                         && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer,
                      cancellationToken);
        if (viaDeptRole) return true;

        return await (from eng in _db.Engineers
                      join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                      join role in _db.Roles on userRole.RoleId equals role.Id
                      where eng.DepartmentId == departmentId && role.Name == RoleNames.Teamleadengineer
                      select eng.Id).AnyAsync(cancellationToken);
    }

    // ---------------- PARTNER ROUTING ----------------

    /// <summary>
    /// The requester's partner with its name, for the places that have to explain a routing
    /// decision rather than only make one. One query instead of two.
    /// </summary>
    private async Task<(Guid? Id, string? NameEn, string? NameAr)> GetRequesterPartnerAsync(
        IWorkflowDrivenRequest request, CancellationToken cancellationToken)
    {
        var partnerId = await GetRequesterPartnerIdAsync(request, cancellationToken);
        if (partnerId is null || partnerId == Guid.Empty) return (null, null, null);

        // IgnoreQueryFilters for the same reason as everywhere else here: a retired partner still
        // has to be nameable on a request that was routed under it.
        var partner = await _db.Partners.AsNoTracking().IgnoreQueryFilters()
            .Where(p => p.Id == partnerId.Value)
            .Select(p => new { p.nameEn, p.nameAr })
            .FirstOrDefaultAsync(cancellationToken);

        return (partnerId, partner?.nameEn, partner?.nameAr);
    }

    /// <summary>
    /// Why a stage does not apply to this requester, in both languages. One wording, used by the
    /// stepper and by the activity log, so the two can never drift apart.
    /// </summary>
    private static (string En, string Ar) BuildSkipReason(Guid? partnerId, string? pEn, string? pAr)
    {
        if (partnerId is null)
            return ("Skipped — the requester has no partner, and this step is only for requesters "
                    + "whose partner is routed to a department here.",
                    "تم تخطّيها — مقدّم الطلب مش تابع لأى partner، والمرحلة دى مخصصة فقط لمقدّمى "
                    + "الطلبات اللى الـ partner بتاعهم متوجّه لإدارة فى المرحلة دى.");

        var en = pEn ?? pAr ?? "their partner";
        var ar = pAr ?? pEn ?? "الـ partner بتاعه";
        return ($"Skipped — partner '{en}' has no department configured on this step, and the step "
                + "has no default department.",
                $"تم تخطّيها — الـ partner '{ar}' مفيش ليه إدارة متظبطة فى المرحلة دى، والمرحلة "
                + "مالهاش إدارة افتراضية.");
    }

    /// <summary>
    /// Which shareholder partner the person who raised this request belongs to, or null when they
    /// belong to none (or the branch is not run by partners at all, which is every branch today
    /// except Egypt). Null is not an error: a partner-routed stage with a fallback department
    /// still takes them, and a partner-only one is simply skipped.
    /// </summary>
    private async Task<Guid?> GetRequesterPartnerIdAsync(
        IWorkflowDrivenRequest request, CancellationToken cancellationToken)
    {
        var requesterId = request.WorkflowRequesterId;
        if (requesterId is null || requesterId == Guid.Empty) return null;

        // IgnoreQueryFilters: an employee who has since been soft-deleted must not change where
        // their in-flight requests are routed. Without this the engineer row vanishes, the partner
        // reads as null, and a request mid-approval silently jumps from the partner's department
        // to the stage's fallback — with the people holding it losing access at the same moment.
        return await _db.Engineers.AsNoTracking().IgnoreQueryFilters()
            .Where(e => e.Id == requesterId.Value)
            .Select(e => e.PartnerId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Maps every stage of a workflow to the department that actually reviews it for this
    /// particular request: the stage's own department for a <c>Fixed</c> stage, and the department
    /// mapped to the requester's partner for a <c>ByRequesterPartner</c> one.
    ///
    /// A null value means <b>this stage does not apply to this request</b> and is skipped. That
    /// happens on a partner-routed stage with no default department when the requester has no
    /// partner, or when their partner has no route configured here — the stage was declared
    /// partner-only, and this requester is not one of its partners. A partner-routed stage that
    /// does carry a default department still falls back to it exactly as before, so nothing about
    /// existing configuration changes.
    ///
    /// One query for the whole workflow rather than one per stage, because the stepper in
    /// <see cref="GetStateAsync"/> needs all of them at once.
    /// </summary>
    private async Task<Dictionary<Guid, Guid?>> ResolveStageDepartmentsAsync(
        IWorkflowDrivenRequest request,
        IReadOnlyCollection<RequestWorkflowStage> stages,
        CancellationToken cancellationToken)
    {
        var partnerRouted = stages
            .Where(s => StageRoutingModes.ByRequesterPartner.Equals(
                            s.RoutingMode, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // No partner-routed stage in this workflow — which is every workflow configured before
        // this feature existed — so the requester's partner is not even worth looking up.
        if (partnerRouted.Count == 0)
            return stages.ToDictionary(s => s.Id, s => Normalize(s.DepartmentId));

        var partnerId = await GetRequesterPartnerIdAsync(request, cancellationToken);
        return await ResolveStageDepartmentsAsync(stages, partnerId, cancellationToken);
    }

    private static Guid? Normalize(Guid? id) => id is null || id == Guid.Empty ? null : id;

    private async Task<Dictionary<Guid, Guid?>> ResolveStageDepartmentsAsync(
        IReadOnlyCollection<RequestWorkflowStage> stages,
        Guid? partnerId,
        CancellationToken cancellationToken)
    {
        var map = stages.ToDictionary(s => s.Id, s => Normalize(s.DepartmentId));

        var partnerRoutedStageIds = stages
            .Where(s => StageRoutingModes.ByRequesterPartner.Equals(
                            s.RoutingMode, StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Id)
            .ToList();

        if (partnerRoutedStageIds.Count == 0) return map;

        // No partner at all: every partner-routed stage keeps whatever default it has, which is
        // null for the partner-only ones — those are the stages this requester skips.
        if (partnerId is null || partnerId == Guid.Empty) return map;

        // IgnoreQueryFilters for the same reason as the requester lookup: retiring a partner or
        // tidying a route must not re-route requests that are already mid-approval under it.
        // Editing a workflow does not mutate these rows — an edit creates a new version with its
        // own stages and its own routes — so an in-flight request always resolves against the
        // table it started on.
        var routes = await _db.RequestWorkflowStagePartnerRoutes.AsNoTracking().IgnoreQueryFilters()
            .Where(r => partnerRoutedStageIds.Contains(r.RequestWorkflowStageId)
                     && r.PartnerId == partnerId.Value)
            .Select(r => new { r.RequestWorkflowStageId, r.DepartmentId })
            .ToListAsync(cancellationToken);

        foreach (var route in routes)
        {
            if (route.DepartmentId != Guid.Empty)
                map[route.RequestWorkflowStageId] = route.DepartmentId;
        }

        return map;
    }

    /// <summary>
    /// The first stage at or after <paramref name="afterSequence"/> that this request actually has
    /// a department for — i.e. the next stage that is not skipped. Null when there is none left.
    /// </summary>
    private static RequestWorkflowStage? NextApplicableStage(
        IEnumerable<RequestWorkflowStage> stages,
        IReadOnlyDictionary<Guid, Guid?> stageDepartments,
        int afterSequence)
        => stages.Where(s => s.Sequence > afterSequence)
                 .OrderBy(s => s.Sequence)
                 .FirstOrDefault(s => stageDepartments[s.Id].HasValue);

    private async Task<Guid?> ResolveStageDepartmentAsync(
        RequestWorkflowStage stage, Guid? partnerId, CancellationToken cancellationToken)
    {
        var map = await ResolveStageDepartmentsAsync(new[] { stage }, partnerId, cancellationToken);
        return map[stage.Id];
    }

    // ---------------- STAGE LOADING ----------------

    /// <summary>
    /// Picks the workflow a request addressed to <paramref name="departmentId"/> should run, and
    /// returns its stages.
    ///
    /// A department may have a workflow of its own; if it does not, it follows the branch-wide
    /// default (<c>DepartmentId IS NULL</c>), which is what every workflow configured before
    /// per-department workflows existed is. No default and no override means no workflow, exactly
    /// as before.
    ///
    /// Both candidates are fetched in one query and chosen in memory: the department-scoped row
    /// sorts first, so "override wins, else default" needs no second round trip.
    /// </summary>
    private async Task<List<RequestWorkflowStage>> LoadActiveStagesAsync(
        Guid branchId, string requestType, Guid departmentId, CancellationToken cancellationToken)
    {
        var candidates = await _db.RequestWorkflows.AsNoTracking()
            .Where(w => w.BranchId == branchId
                     && w.RequestType == requestType
                     && w.IsActive
                     && (w.DepartmentId == null || w.DepartmentId == departmentId))
            .Select(w => new { w.Id, w.DepartmentId })
            .ToListAsync(cancellationToken);

        var workflowId = candidates
            .OrderByDescending(w => w.DepartmentId.HasValue)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefault();

        return workflowId is null
            ? new List<RequestWorkflowStage>()
            : await LoadStagesAsync(workflowId.Value, cancellationToken);
    }

    private Task<List<RequestWorkflowStage>> LoadStagesAsync(Guid workflowId, CancellationToken cancellationToken)
        => _db.RequestWorkflowStages.AsNoTracking()
            .Where(s => s.RequestWorkflowId == workflowId)
            .OrderBy(s => s.Sequence)
            .ToListAsync(cancellationToken);
}

using Contracting.Domain.Entities.business;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Infrustructure.Inteface.Helper;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using Contracting.Shared.Common;
using Contracting.Shared.Constants;
using Contracting.Shared.CurrentUser;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;
using Contracting.Shared.Resources;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace Contracting.Infrustructure.Features.business
{
    public class TransferRequestService : ITransferRequestService
    {
        private readonly ApplicationDbContext _db;
        private readonly Storage.AWS3.Services.IStorageService _storageService;
        private readonly INotificationService _notificationService;
        private readonly IStringLocalizer<SharedResources> _localizer;
        private readonly ILogger<TransferRequestService> _logger;
        private readonly IRequestWorkflowEngine _workflow;

        public TransferRequestService(
            ApplicationDbContext db,
            Storage.AWS3.Services.IStorageService storageService,
            INotificationService notificationService,
            IStringLocalizer<SharedResources> localizer,
            ILogger<TransferRequestService> logger,
            IRequestWorkflowEngine workflow)
        {
            _workflow = workflow;
            _db = db;
            _storageService = storageService;
            _notificationService = notificationService;
            _localizer = localizer;
            _logger = logger;
        }

        public async Task<ErrorOr<GetTransferRequestDto>> CreateAsync(CreateTransferRequestDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var engineer = await _db.Engineers
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId!));

            if (dto.DestinationProjectId == null && string.IsNullOrWhiteSpace(dto.DestinationWarehouse))
                return Error.Validation("TransferRequest.DestinationRequired", "Destination project or warehouse must be selected.");

            if (dto.Items == null || dto.Items.Count == 0)
                return Error.Validation("TransferRequest.ItemsRequired", "At least one item must be added.");

            var request = new TransferRequest
            {
                RequestNumber = await GenerateRequestNumberAsync(),
                RequestDate = dto.RequestDate,
                SourceProjectId = dto.SourceProjectId == Guid.Empty ? null : dto.SourceProjectId,
                SourceWarehouse = dto.SourceWarehouse,
                DestinationProjectId = dto.DestinationProjectId == Guid.Empty ? null : dto.DestinationProjectId,
                DestinationWarehouse = dto.DestinationWarehouse,
                RequestedById = engineer?.Id,
                Notes = dto.Notes,
                StatusId = s.New,
                // Transfers had no department of their own; it was always inferred from the
                // requester. Storing it makes stage routing possible and keeps the inferred value
                // identical to what the old queries derived.
                DepartmentId = engineer?.DepartmentId
            };

            foreach (var itemDto in dto.Items)
            {
                if (itemDto.Quantity <= 0)
                    return Error.Validation("TransferRequest.InvalidQuantity", "Item quantity must be greater than zero.");

                request.Items.Add(new TransferRequestItem
                {
                    ItemCode = itemDto.ItemCode,
                    ItemName = itemDto.ItemName,
                    Unit = itemDto.Unit,
                    Quantity = itemDto.Quantity,
                    Notes = itemDto.Notes
                });
            }

            if (dto.Attachments != null && dto.Attachments.Any())
            {
                var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
                if (uploaded != null)
                    foreach (var f in uploaded)
                        request.Attachments.Add(new TransferRequestAttachment
                        {
                            Key = f.Key, FileName = f.FileName, Extension = f.Extension,
                            FileSize = f.FileSize, Url = f.Url
                        });
            }

            request.Activities.Add(new TransferRequestActivity
            {
                EngineerId = engineer?.Id,
                ToStatusId = s.New,
                ActionType = "Submitted"
            });

            // Attach the branch's configured workflow, when there is one. With none configured
            // nothing changes and the transfer follows the original status ladder.
            var firstStage = await _workflow.AttachAsync(request, RequestTypeKeys.TransferRequest);
            if (firstStage is not null)
            {
                request.Activities.Add(new TransferRequestActivity
                {
                    EngineerId   = engineer?.Id,
                    FromStatusId = s.New,
                    ToStatusId   = firstStage.StatusId,
                    ToStageId    = firstStage.Id,
                    ActionType   = WorkflowActivityTypes.WorkflowStarted
                });
            }

            await _db.TransferRequests.AddAsync(request);
            await _db.SaveChangesAsync();

            return await GetByIdAsync(request.Id);
        }

        public async Task<ErrorOr<GetTransferRequestDto>> UpdateAsync(UpdateTransferRequestDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var request = await _db.TransferRequests
                .Include(r => r.Items)
                .Include(r => r.Attachments)
                .FirstOrDefaultAsync(r => r.Id == dto.Id && !r.IsDeleted);

            if (request is null) return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

            // Missing Information is editable for the same reason it is on every other request
            // type: a reviewer who sends a request back for more detail has to leave the requester
            // able to supply it. Without this, `missing_info` on a transfer request was a dead end.
            if (request.StatusId != s.New && request.StatusId != s.MissingInformation)
                return Error.Validation("TransferRequest.CannotEdit",
                    "Only PendingReceipt or missing-information requests can be edited.");

            bool wasInMissingInfo = request.StatusId == s.MissingInformation;

            // A transfer running a configured workflow resumes at the stage that asked for the
            // information, taking that stage's own status, so it picks up where it paused.
            Guid? resumedStatusId = null;
            if (wasInMissingInfo && request.CurrentStageId.HasValue)
                resumedStatusId = await _workflow.ResumeAfterInfoProvidedAsync(request);

            if (dto.RequestDate.HasValue) request.RequestDate = dto.RequestDate.Value;
            if (dto.SourceProjectId.HasValue) request.SourceProjectId = dto.SourceProjectId == Guid.Empty ? null : dto.SourceProjectId;
            if (dto.SourceWarehouse is not null) request.SourceWarehouse = dto.SourceWarehouse;
            if (dto.DestinationProjectId.HasValue) request.DestinationProjectId = dto.DestinationProjectId == Guid.Empty ? null : dto.DestinationProjectId;
            if (dto.DestinationWarehouse is not null) request.DestinationWarehouse = dto.DestinationWarehouse;
            if (dto.Notes is not null) request.Notes = dto.Notes;

            if (dto.Items != null)
            {
                _db.TransferRequestItems.RemoveRange(request.Items);
                foreach (var itemDto in dto.Items)
                {
                    if (itemDto.Quantity <= 0)
                        return Error.Validation("TransferRequest.InvalidQuantity", "Item quantity must be greater than zero.");
                    request.Items.Add(new TransferRequestItem
                    {
                        TransferRequestId = request.Id,
                        ItemCode = itemDto.ItemCode, ItemName = itemDto.ItemName,
                        Unit = itemDto.Unit, Quantity = itemDto.Quantity, Notes = itemDto.Notes
                    });
                }
            }

            if (dto.Attachments != null && dto.Attachments.Any())
            {
                var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
                if (uploaded != null)
                    foreach (var f in uploaded)
                        request.Attachments.Add(new TransferRequestAttachment
                        {
                            TransferRequestId = request.Id,
                            Key = f.Key, FileName = f.FileName, Extension = f.Extension,
                            FileSize = f.FileSize, Url = f.Url
                        });
            }

            if (wasInMissingInfo)
            {
                var engineer = await _db.Engineers.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ApplicationUserId == (CurrentUser.Id ?? Guid.Empty));

                if (resumedStatusId.HasValue)
                {
                    // ResumeAfterInfoProvidedAsync already put the stage's status on the tracked
                    // entity; the stage is carried on both sides because nothing moved.
                    await _db.TransferRequestActivities.AddAsync(new TransferRequestActivity
                    {
                        TransferRequestId = request.Id,
                        EngineerId        = engineer?.Id,
                        FromStatusId      = s.MissingInformation,
                        ToStatusId        = resumedStatusId.Value,
                        FromStageId       = request.CurrentStageId,
                        ToStageId         = request.CurrentStageId,
                        ActionType        = WorkflowActivityTypes.InfoProvided,
                        Comments          = "The requester supplied the missing information."
                    });
                }
                else
                {
                    // No workflow: back to the ordinary pending state, as the other types do.
                    request.StatusId = s.New;
                    await _db.TransferRequestActivities.AddAsync(new TransferRequestActivity
                    {
                        TransferRequestId = request.Id,
                        EngineerId        = engineer?.Id,
                        FromStatusId      = s.MissingInformation,
                        ToStatusId        = s.New,
                        ActionType        = "Resubmit"
                    });
                }
            }

            await _db.SaveChangesAsync();
            return await GetByIdAsync(request.Id);
        }

        public async Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var request = await _db.TransferRequests.FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);
            if (request is null) return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");
            if (request.StatusId != s.New)
                return Error.Validation("TransferRequest.CannotDelete", "Only PendingReceipt requests can be deleted.");

            request.MarkAsDeleted(CurrentUser.Id ?? Guid.Empty);
            await _db.SaveChangesAsync();
            return GenericResponse.SuccessResult("Deleted successfully.");
        }

        public async Task<ErrorOr<GetTransferRequestDto>> GetByIdAsync(Guid id)
        {
            var request = await _db.TransferRequests
                .Include(r => r.SourceProject)
                .Include(r => r.DestinationProject)
                .Include(r => r.RequestedBy)
                .Include(r => r.AssignedTo)
                .Include(r => r.Department)
                .Include(r => r.OriginDepartment)
                .Include(r => r.Status)
                .Include(r => r.Items)
                .Include(r => r.Attachments)
                .Include(r => r.Activities).ThenInclude(a => a.Engineer)
                .Include(r => r.Activities).ThenInclude(a => a.FromStatus)
                .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

            if (request is null) return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");
            return MapToDto(request);
        }

        /// <summary>
        /// Where this transfer sits in its workflow, and what the caller may do about it — the same
        /// contract as the engineer-request endpoint of the same name, so one client screen serves
        /// both. <c>hasWorkflow = false</c> means no workflow is configured for this request type,
        /// and the client keeps its existing status-based UI.
        ///
        /// Scoped exactly like <c>GetByIdAsync</c> above, which applies no per-department filter of
        /// its own — this endpoint deliberately does not introduce one.
        /// </summary>
        public async Task<ErrorOr<RequestWorkflowStateDto>> GetWorkflowStateAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var request = await _db.TransferRequests
                .Include(r => r.Activities).ThenInclude(a => a.Engineer)
                .Where(r => r.Id == id && !r.IsDeleted)
                .AsSplitQuery()
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);

            if (request is null)
                return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

            var history = (request.Activities ?? new List<TransferRequestActivity>())
                .Select(a => new WorkflowStagePass(
                    a.FromStageId,
                    a.ToStageId,
                    a.ActionType,
                    a.EngineerId,
                    a.Engineer == null ? null : $"{a.Engineer.nameEn} / {a.Engineer.nameAr}",
                    a.CreatedDate,
                    a.Comments));

            return await _workflow.GetStateAsync(request, history, cancellationToken);
        }

        // ---------------- ASSIGNMENT ----------------

        /// <summary>
        /// Assigns the transfer request to an engineer, or hands it to a different one. Covers the
        /// first assignment as well as a later change, because a workflow stage advance clears the
        /// assignee and the receiving team lead has to be able to distribute the work. Same rules
        /// as the other request types' reassign.
        /// </summary>
        public async Task<ErrorOr<GetTransferRequestDto>> ReassignAsync(
            Guid id, ReassignTransferRequestDto dto)
        {
            if (dto is null || dto.AssignedToId == Guid.Empty)
                return Error.Validation("TransferRequest.AssignedToRequired",
                    "Choose the engineer to assign this request to.");

            var request = await _db.TransferRequests
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

            if (request is null)
                return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

            if (string.IsNullOrEmpty(CurrentUser.UserId) || !Guid.TryParse(CurrentUser.UserId, out var currentUserId))
                return Error.Unauthorized("Auth.Unauthorized", "User is not authenticated.");

            var newAssignee = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == dto.AssignedToId && !e.IsDeleted);
            if (newAssignee is null)
                return Error.NotFound("TransferRequest.EngineerNotFound", "Assigned engineer not found.");

            if (request.AssignedToId == dto.AssignedToId)
                return Error.Validation("TransferRequest.AlreadyAssigned",
                    "The request is already assigned to this engineer.");

            var actingEngineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == currentUserId);

            var isCurrentlyAssigned = request.AssignedToId.HasValue
                                   && request.AssignedToId.Value != Guid.Empty;

            if (request.DepartmentId.HasValue && actingEngineer != null)
            {
                var departmentId = request.DepartmentId.Value;
                var isManager = await IsEngineerTeamLeadOfDepartmentAsync(actingEngineer.Id, departmentId);
                var isCurrentAssignee = isCurrentlyAssigned
                                     && request.AssignedToId == actingEngineer.Id;

                if (await DepartmentHasTeamLeadAsync(departmentId))
                {
                    if (!isManager && !isCurrentAssignee)
                        return Error.Forbidden("TransferRequest.TeamLeadOnly",
                            "Only the department team lead or the current assignee can reassign this request.");
                }
                else if (isCurrentlyAssigned)
                {
                    if (!isCurrentAssignee)
                        return Error.Forbidden("TransferRequest.AssigneeOnly",
                            "This request is assigned to another engineer, and the department has no team lead who could reassign it.");
                }
                else
                {
                    var isMember = await _db.EngineerDepartments
                            .AnyAsync(ed => ed.EngineerId == actingEngineer.Id && ed.DepartmentId == departmentId)
                        || await _db.Engineers
                            .AnyAsync(e => e.Id == actingEngineer.Id && e.DepartmentId == departmentId);

                    if (!isMember)
                        return Error.Forbidden("TransferRequest.NotInDepartment",
                            "This request is with another department, so it cannot be assigned from here.");
                }

                var assigneeInDepartment = await _db.EngineerDepartments
                        .AnyAsync(ed => ed.EngineerId == dto.AssignedToId && ed.DepartmentId == departmentId)
                    || newAssignee.DepartmentId == departmentId;

                if (!assigneeInDepartment)
                    return Error.Validation("TransferRequest.AssigneeNotInDepartment",
                        $"{newAssignee.nameEn} is not a member of the department that holds this request.");
            }

            request.AssignedToId = dto.AssignedToId;

            await _db.TransferRequestActivities.AddAsync(new TransferRequestActivity
            {
                TransferRequestId = request.Id,
                EngineerId        = actingEngineer?.Id,
                FromStatusId      = request.StatusId,
                ToStatusId        = request.StatusId ?? Guid.Empty,
                FromStageId       = request.CurrentStageId,
                ToStageId         = request.CurrentStageId,
                ActionType        = isCurrentlyAssigned ? "reassign" : "assign",
                Comments          = dto.Comments
            });

            await _db.SaveChangesAsync();

            try
            {
                // Not when the caller assigned it to themselves ("assign to me").
                if (newAssignee.ApplicationUserId != Guid.Empty && newAssignee.ApplicationUserId != currentUserId)
                    await _notificationService.SendNotificationToUserAsync(
                        newAssignee.ApplicationUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationTransferAssignedTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationTransferAssignedBody, request.RequestNumber),
                        request.Id,
                        request.DepartmentId);
            }
            catch (Exception ex)
            {
                // A failed push must never undo an assignment that is already committed.
                _logger.LogError(ex,
                    "TransferRequest {RequestId}: failed to notify the new assignee.", request.Id);
            }

            return await GetByIdAsync(request.Id);
        }

        /// <summary>
        /// Does this department have a team lead who could actually act? A soft-deleted engineer
        /// cannot sign in, so one must not count — the department would look led while nobody
        /// could act on its requests.
        /// </summary>
        private async Task<bool> DepartmentHasTeamLeadAsync(Guid departmentId)
        {
            var viaDeptRole = await _db.EngineerDepartments
                .AnyAsync(ed => ed.DepartmentId == departmentId
                             && ed.Engineer != null && !ed.Engineer.IsDeleted
                             && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer);
            if (viaDeptRole) return true;

            return await (from eng in _db.Engineers
                          join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                          join role in _db.Roles on userRole.RoleId equals role.Id
                          where eng.DepartmentId == departmentId
                                && role.Name == RoleNames.Teamleadengineer
                          select eng.Id).AnyAsync();
        }

        /// <summary>Mirrors <see cref="DepartmentHasTeamLeadAsync"/> for a single engineer, so the
        /// two can never disagree about who leads a department.</summary>
        private async Task<bool> IsEngineerTeamLeadOfDepartmentAsync(Guid engineerId, Guid departmentId)
        {
            var viaDeptRole = await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == engineerId
                             && ed.DepartmentId == departmentId
                             && ed.Engineer != null && !ed.Engineer.IsDeleted
                             && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer);
            if (viaDeptRole) return true;

            return await (from eng in _db.Engineers
                          join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                          join role in _db.Roles on userRole.RoleId equals role.Id
                          where eng.Id == engineerId
                                && eng.DepartmentId == departmentId
                                && role.Name == RoleNames.Teamleadengineer
                          select eng.Id).AnyAsync();
        }

        // ---------------- COST CONTROL / FINANCE LINE REVIEW ----------------

        /// <summary>
        /// What the review screen needs per transferred line, and the current review state.
        /// Read-only, and scoped exactly like <c>GetByIdAsync</c>, which applies no per-department
        /// filter of its own.
        /// </summary>
        public async Task<ErrorOr<LineItemReviewSummaryDto>> GetLineItemReviewContextAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var request = await _db.TransferRequests
                .Include(r => r.Items).ThenInclude(i => i.AdjustedBy)
                .Where(r => r.Id == id && !r.IsDeleted)
                .AsSplitQuery()
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);

            if (request is null)
                return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

            return BuildLineReviewSummary(request.Items);
        }

        /// <summary>
        /// Applies a reviewer's decisions: cut a transferred quantity, or strike a line off with a
        /// reason. The requested quantity is never overwritten and no row is ever deleted, so the
        /// original request stays auditable and the requester can see what was cut and why.
        /// </summary>
        public async Task<ErrorOr<LineItemReviewSummaryDto>> ReviewLineItemsAsync(
            Guid id, ReviewLineItemsDto dto, CancellationToken cancellationToken = default)
        {
            var request = await _db.TransferRequests
                .Include(r => r.Items)
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted, cancellationToken);

            if (request is null)
                return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

            var permitResult = await _workflow.EnsureCanAdjustItemsAsync(request, cancellationToken);
            if (permitResult.IsError) return permitResult.Errors;
            var permit = permitResult.Value;

            if (dto.Items is null || dto.Items.Count == 0)
                return Error.Validation("Review.NoItems", "No item adjustments were supplied.");

            // "Whoever cut it, fixes it" — the holding department correcting a finished request may
            // only touch rows it adjusted itself or that nobody touched. A row a review stage cut
            // needs a reopen, not a quiet overwrite.
            if (permit.IsDepartmentCorrection)
            {
                var adjusters = (request.Items ?? new List<TransferRequestItem>())
                    .Where(i => dto.Items.Any(d => d.ItemId == i.Id) && i.AdjustedById.HasValue)
                    .ToDictionary(i => i.Id, i => i.AdjustedById!.Value);

                var blocked = await _workflow.FindAdjustmentsOutsideDepartmentAsync(
                    adjusters, permit.DepartmentId, cancellationToken);

                if (blocked.Count > 0)
                    return Error.Validation("Review.AdjustedByAnotherDepartment",
                        $"{blocked.Count} of the item(s) sent were adjusted by a review stage, not by this department. "
                        + "Reopen the request to change those, or leave them out of this edit.");
            }

            var engineerId = await _db.Engineers
                .Where(e => e.ApplicationUserId == (CurrentUser.Id ?? Guid.Empty))
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            var now = DateTimeHelper.Now;
            var unresolved = new List<Guid>();
            var adjusted = 0;

            foreach (var decision in dto.Items)
            {
                if (decision.IsExcluded && string.IsNullOrWhiteSpace(decision.ExclusionReason))
                    return Error.Validation("Review.ReasonRequired",
                        "A reason is required for every item being excluded.");

                var item = request.Items?.FirstOrDefault(i => i.Id == decision.ItemId);
                if (item is null) { unresolved.Add(decision.ItemId); continue; }

                if (decision.ApprovedAmount.HasValue)
                {
                    if (decision.ApprovedAmount.Value < 0)
                        return Error.Validation("Review.NegativeAmount",
                            "An approved quantity cannot be negative.");

                    // A review exists to cut a request down to what is approved, not to inflate it.
                    if (decision.ApprovedAmount.Value > item.Quantity)
                        return Error.Validation("Review.AboveRequested",
                            $"Approved quantity ({decision.ApprovedAmount}) cannot exceed the requested quantity ({item.Quantity}).");

                    item.ApprovedQuantity = decision.ApprovedAmount.Value;
                }

                item.IsExcluded = decision.IsExcluded;
                item.ExclusionReason = decision.IsExcluded ? decision.ExclusionReason : null;
                item.AdjustedById = engineerId;
                item.AdjustedAt = now;
                adjusted++;
            }

            if (unresolved.Count > 0)
                return Error.NotFound("Review.ItemNotFound",
                    $"Item(s) {string.Join(", ", unresolved)} are not on this transfer request.");

            var excludedCount = dto.Items.Count(i => i.IsExcluded);
            await _db.TransferRequestActivities.AddAsync(new TransferRequestActivity
            {
                TransferRequestId = request.Id,
                EngineerId        = engineerId,
                FromStatusId      = request.StatusId,
                ToStatusId        = request.StatusId ?? Guid.Empty,
                FromStageId       = permit.Stage?.Id,
                ToStageId         = permit.Stage?.Id,
                ActionType        = permit.IsDepartmentCorrection
                    ? WorkflowActivityTypes.ItemsCorrectedByDepartment
                    : WorkflowActivityTypes.ItemsAdjusted,
                Comments          = string.IsNullOrWhiteSpace(dto.Comments)
                    ? $"{adjusted} item(s) reviewed, {excludedCount} excluded."
                    : $"{dto.Comments} ({adjusted} item(s) reviewed, {excludedCount} excluded.)"
            }, cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);

            return await GetLineItemReviewContextAsync(id, cancellationToken);
        }

        private static LineItemReviewSummaryDto BuildLineReviewSummary(
            ICollection<TransferRequestItem>? items)
        {
            var rows = (items ?? new List<TransferRequestItem>())
                .Select(i => new LineItemReviewContextDto
                {
                    ItemId          = i.Id,
                    AmountKind      = "Quantity",
                    Code            = i.ItemCode,
                    Name            = i.ItemName,
                    Unit            = i.Unit,
                    Notes           = i.Notes,
                    RequestedAmount = i.Quantity,
                    ApprovedAmount  = i.ApprovedQuantity,
                    IsExcluded      = i.IsExcluded,
                    ExclusionReason = i.ExclusionReason,
                    AdjustedByName  = i.AdjustedBy == null
                        ? null : $"{i.AdjustedBy.nameEn} / {i.AdjustedBy.nameAr}",
                    AdjustedAt      = i.AdjustedAt,
                    EffectiveAmount = i.EffectiveQuantity
                })
                .ToList();

            return new LineItemReviewSummaryDto
            {
                ItemCount      = rows.Count,
                AdjustedCount  = rows.Count(r => r.ApprovedAmount.HasValue || r.IsExcluded),
                ExcludedCount  = rows.Count(r => r.IsExcluded),
                RequestedTotal = rows.Sum(r => r.RequestedAmount),
                EffectiveTotal = rows.Sum(r => r.EffectiveAmount),
                Items          = rows
            };
        }

        public async Task<PaginatedList<GetTransferRequestDto>> GetAllAsync(TransferRequestFilterDto filter)
        {
            var query = _db.TransferRequests
                .Include(r => r.SourceProject)
                .Include(r => r.DestinationProject)
                .Include(r => r.RequestedBy).ThenInclude(e => e.Department)
                .Include(r => r.AssignedTo)
                .Include(r => r.Department)
                .Include(r => r.OriginDepartment)
                .Include(r => r.Status)
                .Include(r => r.Items)
                .Include(r => r.Attachments)
                .Include(r => r.Activities).ThenInclude(a => a.Engineer)
                .Include(r => r.Activities).ThenInclude(a => a.FromStatus)
                .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
                .Where(r => !r.IsDeleted)
                .AsNoTracking();

            // Branch isolation: Admins see all; everyone else sees only their branch.
            var roles = CurrentUser.Roles;
            var isAdmin = roles.Any(r =>
                r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase) ||
                r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

            if (!isAdmin)
            {
                var engineer = await _db.Engineers
                    .Include(e => e.Department)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId!));

                var userBranchId = engineer?.Department?.BranchId;

                if (userBranchId.HasValue)
                {
                    query = query.Where(r =>
                        (r.SourceProject != null && r.SourceProject.BranchId == userBranchId) ||
                        (r.DestinationProject != null && r.DestinationProject.BranchId == userBranchId) ||
                        (r.SourceProject == null && r.DestinationProject == null &&
                         r.RequestedBy != null && r.RequestedBy.Department != null &&
                         r.RequestedBy.Department.BranchId == userBranchId));
                }
                else
                {
                    // Fail closed: a non-admin user whose branch cannot be resolved
                    // (no engineer record or no department/branch) must never see other
                    // branches' data — restrict to their own requests only.
                    var engineerId = engineer?.Id ?? Guid.Empty;
                    query = query.Where(r => r.RequestedById == engineerId);
                }
            }

            if (filter.StatusId.HasValue)
                query = query.Where(r => r.StatusId == filter.StatusId);

            if (filter.DepartmentId.HasValue)
                query = query.Where(r => r.DepartmentId == filter.DepartmentId);

            if (filter.SourceProjectId.HasValue)
                query = query.Where(r => r.SourceProjectId == filter.SourceProjectId);

            if (filter.DestinationProjectId.HasValue)
                query = query.Where(r => r.DestinationProjectId == filter.DestinationProjectId);

            if (filter.RequestedById.HasValue)
                query = query.Where(r => r.RequestedById == filter.RequestedById);

            if (filter.FromDate.HasValue) query = query.Where(r => r.RequestDate >= filter.FromDate);
            if (filter.ToDate.HasValue) query = query.Where(r => r.RequestDate <= filter.ToDate);

            if (!string.IsNullOrWhiteSpace(filter.Search))
                query = query.Where(r => r.RequestNumber!.Contains(filter.Search));

            var totalCount = await query.CountAsync();
            var items = await query
                .OrderByDescending(r => r.CreatedDate)
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync();

            return new PaginatedList<GetTransferRequestDto>(
                items.Select(MapToDto).ToList(),
                totalCount, filter.PageIndex, filter.PageSize);
        }

        public async Task<ErrorOr<GetTransferRequestDto>> TakeActionAsync(Guid id, TransferRequestActionDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var request = await _db.TransferRequests
                .Include(r => r.RequestedBy).ThenInclude(e => e!.Department)
                .Include(r => r.AssignedTo)
                .Include(r => r.Department)
                .Include(r => r.OriginDepartment)
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

            if (request is null) return Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

            var engineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId!));

            var fromStatusId = request.StatusId;
            Guid toStatusId;
            var actionLower = dto.ActionType.Trim().ToLower();

            // Transfers running a configured stage workflow go through the engine instead of the
            // hard-coded ladder below: the stage decides the status and the owning department.
            //
            // Reopen is the exception to "must be at a stage": it is how a FINISHED request is put
            // back onto a review stage, so having no current stage is its precondition. The engine
            // rejects it when the request is still at one.
            if (WorkflowActions.IsWorkflowAction(actionLower)
                && (request.CurrentStageId.HasValue
                    || (request.WorkflowId.HasValue && WorkflowActions.Is(actionLower, WorkflowActions.Reopen))))
                return await TakeWorkflowActionAsync(request, engineer, dto, actionLower);

            switch (actionLower)
            {
                case "submit":
                    if (request.StatusId != s.InProgress)
                        return Error.Validation("TransferRequest.InvalidAction", "Only Draft requests can be submitted.");
                    toStatusId = s.New;
                    break;
                case "confirmreceipt":
                    if (request.StatusId != s.New)
                        return Error.Validation("TransferRequest.InvalidAction", "Request must be in PendingReceipt status.");
                    if (dto.Items.Any(i => i.ReceivedQuantity < 0))
                        return Error.Validation("TransferRequest.InvalidQuantity", "Received quantity cannot be negative.");
                    toStatusId = s.Completed;
                    break;
                case "confirmpartialreceipt":
                    if (request.StatusId != s.New)
                        return Error.Validation("TransferRequest.InvalidAction", "Request must be in PendingReceipt status.");
                    if (!dto.Items.Any())
                        return Error.Validation("TransferRequest.ItemsRequired", "At least one item with received quantity is required for partial receipt.");
                    if (dto.Items.Any(i => i.ReceivedQuantity < 0))
                        return Error.Validation("TransferRequest.InvalidQuantity", "Received quantity cannot be negative.");
                    toStatusId = s.Completed;
                    break;
                case "acknowledge":
                    if (!request.NeedsAcknowledgment)
                        return Error.Validation("TransferRequest.NoAcknowledgmentNeeded", "This request does not require acknowledgment.");
                    toStatusId = request.StatusId ?? s.Completed;
                    break;
                case "cancel":
                    if (request.StatusId == s.Completed)
                        return Error.Validation("TransferRequest.InvalidAction", "Closed requests cannot be cancelled.");
                    toStatusId = s.Rejected;
                    break;
                case "hold":
                case "on_hold":
                    if (!s.Hold.HasValue)
                        return Error.Validation("TransferRequest.HoldNotConfigured", "The 'On Hold' status is not configured.");
                    if (request.StatusId == s.Completed || request.StatusId == s.Rejected)
                        return Error.Validation("TransferRequest.InvalidAction", "Cannot put a completed or cancelled request on hold.");
                    if (request.StatusId == s.Hold.Value)
                        return Error.Validation("TransferRequest.AlreadyOnHold", "This request is already on hold.");
                    toStatusId = s.Hold.Value;
                    break;
                case "resume":
                    if (!s.Hold.HasValue || request.StatusId != s.Hold.Value)
                        return Error.Validation("TransferRequest.InvalidAction", "Only on-hold requests can be resumed.");
                    toStatusId = s.InProgress;
                    break;
                default:
                    return Error.Validation("TransferRequest.UnknownAction", $"Unknown action: {dto.ActionType}");
            }

            // Save received quantities per item for confirm actions
            if ((actionLower == "confirmreceipt" || actionLower == "confirmpartialreceipt") && dto.Items.Any())
            {
                var itemIds = dto.Items.Select(i => i.ItemId).ToList();
                var items = await _db.TransferRequestItems
                    .Where(i => i.TransferRequestId == id && itemIds.Contains(i.Id))
                    .ToListAsync();

                foreach (var item in items)
                {
                    var receipt = dto.Items.FirstOrDefault(i => i.ItemId == item.Id);
                    if (receipt is not null)
                        item.ReceivedQuantity = Math.Min(receipt.ReceivedQuantity, item.Quantity);
                }

                // For ConfirmReceipt: any item not explicitly listed defaults to full quantity
                if (actionLower == "confirmreceipt")
                {
                    var specifiedIds = itemIds.ToHashSet();
                    var unspecifiedItems = await _db.TransferRequestItems
                        .Where(i => i.TransferRequestId == id && !specifiedIds.Contains(i.Id) && i.ReceivedQuantity == null)
                        .ToListAsync();
                    foreach (var item in unspecifiedItems)
                        item.ReceivedQuantity = item.Quantity;
                }
            }

            // Determine NeedsAcknowledgment flag changes
            bool needsAcknowledgment = request.NeedsAcknowledgment;
            bool isCompletionAction = actionLower == "confirmreceipt" || actionLower == "confirmpartialreceipt";
            List<Guid> notifyDepartmentIds = new();

            if (isCompletionAction)
            {
                // Resolve the branch — prefer requester's department, fall back to source/destination project
                Guid? branchId = request.RequestedBy?.Department?.BranchId;

                if (!branchId.HasValue && request.SourceProjectId.HasValue)
                    branchId = await _db.Projects
                        .Where(p => p.Id == request.SourceProjectId.Value)
                        .Select(p => (Guid?)p.BranchId)
                        .FirstOrDefaultAsync();

                if (!branchId.HasValue && request.DestinationProjectId.HasValue)
                    branchId = await _db.Projects
                        .Where(p => p.Id == request.DestinationProjectId.Value)
                        .Select(p => (Guid?)p.BranchId)
                        .FirstOrDefaultAsync();

                if (branchId.HasValue)
                {
                    // All departments in this branch that opted in to transfer notifications
                    notifyDepartmentIds = await _db.Departmentes
                        .Where(d => d.BranchId == branchId.Value && d.NotifyOnTransferComplete && !d.IsDeleted)
                        .Select(d => d.Id)
                        .ToListAsync();

                    if (notifyDepartmentIds.Any())
                        needsAcknowledgment = true;
                }
            }
            else if (actionLower == "acknowledge")
            {
                needsAcknowledgment = false;
            }

            await _db.TransferRequests
                .Where(r => r.Id == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.StatusId, toStatusId)
                    .SetProperty(r => r.NeedsAcknowledgment, needsAcknowledgment)
                    .SetProperty(r => r.ModifiedDate, DateTimeOffset.UtcNow)
                    .SetProperty(r => r.ModifiedBy, engineer != null ? engineer.Id : (Guid?)null));

            await _db.TransferRequestActivities.AddAsync(new TransferRequestActivity
            {
                TransferRequestId = id,
                EngineerId = engineer?.Id,
                FromStatusId = fromStatusId,
                ToStatusId = toStatusId,
                ActionType = dto.ActionType,
                Comments = dto.Comments
            });

            await _db.SaveChangesAsync();

            // Notify every engineer in every opted-in department (same branch) when the transfer
            // request is completed. Both membership paths (join-table and legacy FK) are covered.
            // This whole block runs AFTER the status/activity SaveChangesAsync above, so a failure
            // here must never look like it silently "did nothing" - every branch is logged so a
            // missing notification can actually be diagnosed instead of leaving zero trace.
            if (isCompletionAction && notifyDepartmentIds.Any())
            {
                var title = _localizer.Bilingual(SharedResourcesKeys.NotificationTransferCompletedTitle);
                var body  = _localizer.Bilingual(SharedResourcesKeys.NotificationTransferCompletedBody);

                foreach (var deptId in notifyDepartmentIds)
                {
                    try
                    {
                        var fromJoinTable = await _db.EngineerDepartments
                            .Where(ed => ed.DepartmentId == deptId && !ed.Engineer!.IsDeleted)
                            .Select(ed => ed.Engineer!.ApplicationUserId)
                            .ToListAsync();

                        var fromLegacy = await _db.Engineers
                            .Where(e => e.DepartmentId == deptId && !e.IsDeleted)
                            .Select(e => e.ApplicationUserId)
                            .ToListAsync();

                        var recipients = fromJoinTable
                            .Union(fromLegacy)
                            .Where(uid => uid != Guid.Empty)
                            .Distinct()
                            .ToList();

                        if (recipients.Count == 0)
                        {
                            _logger.LogWarning(
                                "TransferRequest {RequestId} completion: department {DepartmentId} is opted in to NotifyOnTransferComplete but has no engineers with a linked ApplicationUserId - nobody to notify.",
                                id, deptId);
                            continue;
                        }

                        foreach (var engineerUserId in recipients)
                        {
                            try
                            {
                                await _notificationService.SendFanOutNotificationAsync(
                                    engineerUserId,
                                    title,
                                    body,
                                    id,
                                    deptId,
                                    null,
                                    "Transfer");
                            }
                            catch (Exception ex)
                            {
                                // A failure notifying one recipient must not stop the rest of the
                                // department (or the other opted-in departments) from being notified.
                                _logger.LogError(ex,
                                    "TransferRequest {RequestId} completion: failed to notify user {UserId} in department {DepartmentId}.",
                                    id, engineerUserId, deptId);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "TransferRequest {RequestId} completion: failed to resolve/notify recipients for department {DepartmentId}.",
                            id, deptId);
                    }
                }
            }

            // Notify the original requester directly whenever their request reaches a terminal
            // state - this is independent of the opt-in department fan-out above (which is a
            // separate "let other departments know too" feature) and must fire regardless of
            // whether any department has NotifyOnTransferComplete enabled.
            if ((isCompletionAction || actionLower == "cancel") && request.RequestedBy is not null)
            {
                try
                {
                    var (titleKey, bodyKey) = isCompletionAction
                        ? (SharedResourcesKeys.NotificationTransferCompletedTitle, SharedResourcesKeys.NotificationTransferCompletedBody)
                        : (SharedResourcesKeys.NotificationTransferCancelledTitle, SharedResourcesKeys.NotificationTransferCancelledBody);

                    await _notificationService.SendNotificationToUserAsync(
                        request.RequestedBy.ApplicationUserId,
                        _localizer.Bilingual(titleKey),
                        _localizer.Bilingual(bodyKey),
                        id,
                        null,
                        null,
                        "Transfer");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "TransferRequest {RequestId} action {Action}: failed to notify requester {RequesterId}.",
                        id, actionLower, request.RequestedBy.Id);
                }
            }

            return await GetByIdAsync(request.Id);
        }

        private async Task<string> GenerateRequestNumberAsync()
        {
            var year = DateTime.UtcNow.Year;
            var count = await _db.TransferRequests.CountAsync(r => r.CreatedDate.Year == year);
            return $"TRF-{year}-{(count + 1):D5}";
        }

        /// <summary>
        /// Approve / return / reject one stage of a configured workflow. The engine owns the rules
        /// and the authorization; this applies the transition and logs it in this type's own
        /// activity table.
        /// </summary>
        private async Task<ErrorOr<GetTransferRequestDto>> TakeWorkflowActionAsync(
            TransferRequest request,
            Domain.Entities.master.Engineer? engineer,
            TransferRequestActionDto dto,
            string actionLower)
        {
            var prepared = await _workflow.PrepareTransitionAsync(
                request, actionLower, dto.ToStageId, dto.Comments);

            if (prepared.IsError) return prepared.Errors;

            var transition = prepared.Value;
            _workflow.Apply(request, transition);

            // The request moved department, so the previous stage's assignee is no longer the right
            // owner — it lands in the new department's queue unassigned.
            if (transition.ToDepartmentId != transition.FromDepartmentId)
            {
                request.AssignedToId = null;
            }
            else if (!request.AssignedToId.HasValue || request.AssignedToId.Value == Guid.Empty)
            {
                // A department with no team lead has nobody to distribute work, so its stage shows
                // to every member and whoever acts first takes it — the same claim-by-acting rule
                // the other request types apply, so a lead-less department is not a dead end.
                var stageDepartmentId = transition.ToDepartmentId ?? transition.FromDepartmentId;
                if (stageDepartmentId.HasValue && engineer is not null
                    && !await DepartmentHasTeamLeadAsync(stageDepartmentId.Value))
                {
                    request.AssignedToId = engineer.Id;
                }
            }

            _db.TransferRequestActivities.Add(new TransferRequestActivity
            {
                TransferRequestId = request.Id,
                EngineerId   = engineer?.Id,
                FromStatusId = transition.FromStatusId,
                ToStatusId   = transition.ToStatusId,
                FromStageId  = transition.FromStageId,
                ToStageId    = transition.ToStageId,
                ActionType   = transition.ActivityType,
                Comments     = transition.Comments
            });

            // One row per stage the request passed straight over, so the timeline accounts for
            // the jump instead of showing an unexplained gap.
            foreach (var skipped in transition.SkippedStages)
            {
                _db.TransferRequestActivities.Add(new TransferRequestActivity
                {
                    TransferRequestId = request.Id,
                    EngineerId   = engineer?.Id,
                    FromStatusId = transition.FromStatusId,
                    ToStatusId   = transition.ToStatusId,
                    FromStageId  = transition.FromStageId,
                    ToStageId    = skipped.StageId,
                    ActionType   = WorkflowActivityTypes.StageSkipped,
                    Comments     = $"{skipped.NameEn ?? $"Stage {skipped.Sequence}"}: {skipped.Reason}"
                });
            }

            await _db.SaveChangesAsync();

            return await GetByIdAsync(request.Id);
        }

        private static GetDropDownStatusDto? MapStatus(Status? s) => s is null ? null : new GetDropDownStatusDto
        {
            Id = s.Id,
            nameEn = s.nameEn,
            nameAr = s.nameAr,
            Code = s.Code,
            Kind = s.Kind,
            orderNumber = s.orderNumber,
            iconName = s.iconName
        };

        private GetTransferRequestDto MapToDto(TransferRequest r) => new()
        {
            Id = r.Id,
            RequestNumber = r.RequestNumber,
            RequestDate = r.RequestDate,
            SourceProjectId = r.SourceProjectId,
            SourceProject = r.SourceProject is null ? null : new GetProjectDto { Id = r.SourceProject.Id, nameEn = r.SourceProject.nameEn, nameAr = r.SourceProject.nameAr },
            SourceWarehouse = r.SourceWarehouse,
            DestinationProjectId = r.DestinationProjectId,
            DestinationProject = r.DestinationProject is null ? null : new GetProjectDto { Id = r.DestinationProject.Id, nameEn = r.DestinationProject.nameEn, nameAr = r.DestinationProject.nameAr },
            DestinationWarehouse = r.DestinationWarehouse,
            RequestedById = r.RequestedById,
            RequestedBy = r.RequestedBy is null ? null : new GetEngineerDto { Id = r.RequestedBy.Id, nameEn = r.RequestedBy.nameEn, nameAr = r.RequestedBy.nameAr },
            DepartmentId = r.DepartmentId,
            Department = r.Department is null ? null : new GetDepartmentDto { Id = r.Department.Id, nameEn = r.Department.nameEn, nameAr = r.Department.nameAr },
            OriginDepartmentId = r.OriginDepartmentId,
            OriginDepartment = r.OriginDepartment is null ? null : new GetDepartmentDto { Id = r.OriginDepartment.Id, nameEn = r.OriginDepartment.nameEn, nameAr = r.OriginDepartment.nameAr },
            AssignedToId = r.AssignedToId,
            AssignedTo = r.AssignedTo is null ? null : new GetEngineerDto { Id = r.AssignedTo.Id, nameEn = r.AssignedTo.nameEn, nameAr = r.AssignedTo.nameAr },
            Notes = r.Notes,
            StatusId = r.StatusId,
            Status = MapStatus(r.Status),
            CreatedDate = r.CreatedDate,
            Items = r.Items.Select(i => new GetTransferRequestItemDto
            {
                Id = i.Id, ItemCode = i.ItemCode, ItemName = i.ItemName,
                Unit = i.Unit, Quantity = i.Quantity, ReceivedQuantity = i.ReceivedQuantity, Notes = i.Notes
            }).ToList(),
            Attachments = r.Attachments.Select(a => new GetAttachmentDto
            {
                Id = a.Id, Key = a.Key, FileName = a.FileName,
                Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url
            }).ToList(),
            Activities = r.Activities.Select(a => new GetTransferRequestActivityDto
            {
                Id = a.Id,
                FromStatusId = a.FromStatusId,
                FromStatus = MapStatus(a.FromStatus),
                ToStatusId = a.ToStatusId,
                ToStatus = MapStatus(a.ToStatus),
                ActionType = a.ActionType,
                Comments = a.Comments,
                Engineer = a.Engineer is null ? null : new GetEngineerDto { Id = a.Engineer.Id, nameEn = a.Engineer.nameEn, nameAr = a.Engineer.nameAr },
                CreatedDate = a.CreatedDate
            }).ToList(),
            EngineerRequestNotes = r.Activities
                .Where(a => !string.IsNullOrWhiteSpace(a.Comments))
                .Select(a => new GetEngineerRequestNotesDto
                {
                    Id          = a.Id,
                    note        = a.Comments,
                    EngineerId  = a.EngineerId,
                    Engineer    = a.Engineer is null ? null : new GetEngineerDto { Id = a.Engineer.Id, nameEn = a.Engineer.nameEn, nameAr = a.Engineer.nameAr },
                    CreatedDate = a.CreatedDate,
                    Attachments = new List<GetAttachmentDto>()
                })
                .OrderBy(n => n.CreatedDate)
                .ToList(),
            NeedsAcknowledgment = r.NeedsAcknowledgment
        };
    }
}

using Contracting.Domain.Entities.business;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Shared.BusinessDtos.FinancialClearanceDto;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.Common;
using Contracting.Shared.Constants;
using Contracting.Shared.CurrentUser;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Contracting.Shared.Resources;

namespace Contracting.Infrustructure.Features.business
{
    public class FinancialClearanceService : IFinancialClearanceService
    {
        private readonly ApplicationDbContext _db;
        private readonly Storage.AWS3.Services.IStorageService _storageService;
        private readonly Contracting.Infrustructure.Inteface.Helper.INotificationService _notificationService;
        private readonly ILogger<FinancialClearanceService> _logger;
        private readonly IRequestWorkflowEngine _workflow;
        private readonly IStringLocalizer<SharedResources> _localizer;

        public FinancialClearanceService(
            ApplicationDbContext db,
            Storage.AWS3.Services.IStorageService storageService,
            Contracting.Infrustructure.Inteface.Helper.INotificationService notificationService,
            ILogger<FinancialClearanceService> logger,
            IRequestWorkflowEngine workflow,
            IStringLocalizer<SharedResources> localizer)
        {
            _db = db;
            _localizer = localizer;
            _storageService = storageService;
            _notificationService = notificationService;
            _logger = logger;
            _workflow = workflow;
        }

        public async Task<ErrorOr<GetFinancialClearanceDto>> CreateAsync(CreateFinancialClearanceDto dto)
        {
            // Date range is required on new clearances, and ToDate must not precede FromDate.
            if (!dto.FromDate.HasValue || !dto.ToDate.HasValue)
                return Error.Validation("FinancialClearance.DateRangeRequired", "Both From Date and To Date are required.");
            if (dto.ToDate.Value.Date < dto.FromDate.Value.Date)
                return Error.Validation("FinancialClearance.InvalidDateRange", "To Date must be on or after From Date.");

            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var engineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId!));

            var itemsTotal = dto.Items.Sum(i => i.Value);

            var clearance = new FinancialClearance
            {
                ClearanceNumber = await GenerateClearanceNumberAsync(),
                EmployeeName = dto.EmployeeName,
                DepartmentId = dto.DepartmentId == Guid.Empty ? null : dto.DepartmentId,
                ProjectId = dto.ProjectId == Guid.Empty ? null : dto.ProjectId,
                RequestDate = dto.RequestDate,
                FromDate = dto.FromDate,
                ToDate = dto.ToDate,
                AdvanceAmount = dto.AdvanceAmount,
                SpentAmount = itemsTotal,
                RemainingAmount = dto.AdvanceAmount - itemsTotal,
                Notes = dto.Notes,
                StatusId = s.New,
                RequestedById = engineer?.Id
            };

            foreach (var item in dto.Items)
            {
                clearance.Items.Add(new FinancialClearanceItem
                {
                    Code = item.Code,
                    ItemName = item.ItemName,
                    Description = item.Description,
                    Value = item.Value
                });
            }

            if (dto.Attachments != null && dto.Attachments.Any())
            {
                var files = dto.Attachments.ToList();
                var uploaded = await _storageService.UploadFiles(files);
                for (int i = 0; i < (uploaded?.Count ?? 0); i++)
                {
                    var f = uploaded![i];
                    clearance.Attachments.Add(new FinancialClearanceAttachment
                    {
                        Key = f.Key, FileName = f.FileName, Extension = f.Extension,
                        FileSize = f.FileSize, Url = f.Url,
                        AttachmentType = dto.AttachmentTypes != null && i < dto.AttachmentTypes.Count
                            ? dto.AttachmentTypes[i] : null
                    });
                }
            }

            clearance.Activities.Add(new FinancialClearanceActivity
            {
                EngineerId = engineer?.Id,
                ToStatusId = s.New,
                ActionType = "Created"
            });

            // Attach the branch's configured workflow, when there is one. With none configured
            // nothing changes and the clearance follows the original status ladder.
            var firstStage = await _workflow.AttachAsync(clearance, RequestTypeKeys.FinancialClearance);
            if (firstStage is not null)
            {
                clearance.Activities.Add(new FinancialClearanceActivity
                {
                    EngineerId   = engineer?.Id,
                    FromStatusId = s.New,
                    ToStatusId   = firstStage.StatusId,
                    ToStageId    = firstStage.Id,
                    ActionType   = WorkflowActivityTypes.WorkflowStarted
                });
            }

            await _db.FinancialClearances.AddAsync(clearance);
            await _db.SaveChangesAsync();

            // Notify the team lead of the selected department (or all department members if none).
            try
            {
                var deptId = clearance.DepartmentId;
                if (deptId.HasValue)
                {
                    var teamLeadUserId = await _db.EngineerDepartments
                        .Where(ed => ed.DepartmentId == deptId.Value
                                  && ed.Role != null
                                  && ed.Role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer)
                        .Select(ed => ed.Engineer!.ApplicationUserId)
                        .FirstOrDefaultAsync();

                    if (teamLeadUserId == Guid.Empty)
                    {
                        teamLeadUserId = await (from eng in _db.Engineers
                                                join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                                                join role in _db.Roles on userRole.RoleId equals role.Id
                                                where eng.DepartmentId == deptId.Value
                                                      && role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer
                                                select eng.ApplicationUserId)
                                           .FirstOrDefaultAsync();
                    }

                    if (teamLeadUserId != Guid.Empty)
                    {
                        await _notificationService.SendNotificationToUserAsync(
                            teamLeadUserId,
                            _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceNewTitle),
                            _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceNewBody, clearance.ClearanceNumber),
                            clearance.Id,
                            deptId);
                    }
                    else
                    {
                        var joinIds = await _db.EngineerDepartments
                            .Where(ed => ed.DepartmentId == deptId.Value && !ed.Engineer!.IsDeleted)
                            .Select(ed => ed.Engineer!.ApplicationUserId).ToListAsync();
                        var legacyIds = await _db.Engineers
                            .Where(e => e.DepartmentId == deptId.Value && !e.IsDeleted)
                            .Select(e => e.ApplicationUserId).ToListAsync();
                        foreach (var uid in joinIds.Union(legacyIds).Where(u => u != Guid.Empty).Distinct())
                            await _notificationService.SendNotificationToUserAsync(
                                uid,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceNewTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceNewBody, clearance.ClearanceNumber),
                                clearance.Id,
                                deptId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "FinancialClearance {ClearanceId}: failed to send creation notification.", clearance.Id);
            }

            return await GetByIdAsync(clearance.Id);
        }

        public async Task<ErrorOr<GetFinancialClearanceDto>> UpdateAsync(UpdateFinancialClearanceDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var clearance = await _db.FinancialClearances
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == dto.Id && !c.IsDeleted);

            if (clearance is null) return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");
            if (clearance.StatusId != s.New && clearance.StatusId != s.MissingInformation)
                return Error.Validation("FinancialClearance.CannotEdit", "Only new (draft) or missing-information clearances can be edited.");

            bool wasInMissingInfo = clearance.StatusId == s.MissingInformation;

            // A clearance running a configured workflow resumes at the stage that asked for the
            // information, taking that stage's own status — not the generic "In Progress" the
            // non-workflow path uses, which would skip past the reviewer who raised the question.
            // Returns null for anything not inside a workflow, so the old path is untouched.
            var isWorkflowDriven = clearance.CurrentStageId.HasValue;
            Guid? resumedStatusId = null;
            if (wasInMissingInfo && isWorkflowDriven)
                resumedStatusId = await _workflow.ResumeAfterInfoProvidedAsync(clearance);

            var finalEmployeeName = dto.EmployeeName ?? clearance.EmployeeName;
            // While a workflow holds the request, the department is the stage's and the edit must
            // not move it — otherwise answering a question drags the clearance out of the
            // department that is reviewing it.
            var finalDepartmentId = isWorkflowDriven
                ? clearance.DepartmentId
                : dto.DepartmentId.HasValue ? (dto.DepartmentId == Guid.Empty ? null : dto.DepartmentId) : clearance.DepartmentId;
            var finalProjectId    = dto.ProjectId.HasValue    ? (dto.ProjectId == Guid.Empty ? null : dto.ProjectId)       : clearance.ProjectId;
            var finalRequestDate  = dto.RequestDate ?? clearance.RequestDate;
            var finalNotes        = dto.Notes ?? clearance.Notes;

            var effectiveFrom = dto.FromDate ?? clearance.FromDate;
            var effectiveTo   = dto.ToDate   ?? clearance.ToDate;
            if (effectiveFrom.HasValue && effectiveTo.HasValue && effectiveTo.Value.Date < effectiveFrom.Value.Date)
                return Error.Validation("FinancialClearance.InvalidDateRange", "To Date must be on or after From Date.");

            var finalFromDate = dto.FromDate ?? clearance.FromDate;
            var finalToDate   = dto.ToDate   ?? clearance.ToDate;
            var finalAdvance  = dto.AdvanceAmount ?? clearance.AdvanceAmount;

            // Items — compute spent/remaining from incoming items (or keep existing if not replaced)
            decimal finalSpent     = clearance.SpentAmount;
            decimal finalRemaining = clearance.RemainingAmount;

            if (dto.Items != null)
            {
                finalSpent     = dto.Items.Sum(i => i.Value);
                finalRemaining = finalAdvance - finalSpent;
            }
            else
            {
                finalRemaining = finalAdvance - finalSpent;
            }

            bool hasScalarChanges =
                finalEmployeeName != clearance.EmployeeName ||
                finalDepartmentId != clearance.DepartmentId ||
                finalProjectId    != clearance.ProjectId    ||
                finalRequestDate  != clearance.RequestDate  ||
                finalNotes        != clearance.Notes        ||
                finalFromDate     != clearance.FromDate     ||
                finalToDate       != clearance.ToDate       ||
                finalAdvance      != clearance.AdvanceAmount||
                dto.Items         != null;

            if (hasScalarChanges || wasInMissingInfo)
            {
                await _db.FinancialClearances
                    .Where(c => c.Id == dto.Id)
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(c => c.EmployeeName,  finalEmployeeName)
                        .SetProperty(c => c.DepartmentId,  finalDepartmentId)
                        .SetProperty(c => c.ProjectId,     finalProjectId)
                        .SetProperty(c => c.RequestDate,   finalRequestDate)
                        .SetProperty(c => c.Notes,         finalNotes)
                        .SetProperty(c => c.FromDate,      finalFromDate)
                        .SetProperty(c => c.ToDate,        finalToDate)
                        .SetProperty(c => c.AdvanceAmount, finalAdvance)
                        .SetProperty(c => c.SpentAmount,   finalSpent)
                        .SetProperty(c => c.RemainingAmount, finalRemaining)
                        .SetProperty(c => c.StatusId,
                            wasInMissingInfo ? (resumedStatusId ?? s.InProgress) : clearance.StatusId));
            }

            if (dto.Items != null)
            {
                await _db.FinancialClearanceItems.IgnoreQueryFilters()
                    .Where(i => i.FinancialClearanceId == dto.Id)
                    .ExecuteDeleteAsync();

                foreach (var item in dto.Items)
                {
                    _db.FinancialClearanceItems.Add(new FinancialClearanceItem
                    {
                        FinancialClearanceId = dto.Id,
                        Code        = item.Code,
                        ItemName    = item.ItemName,
                        Description = item.Description,
                        Value       = item.Value
                    });
                }
            }

            if (dto.Attachments != null && dto.Attachments.Any())
            {
                var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
                for (int i = 0; i < (uploaded?.Count ?? 0); i++)
                {
                    var f = uploaded![i];
                    _db.FinancialClearanceAttachments.Add(new FinancialClearanceAttachment
                    {
                        FinancialClearanceId = dto.Id,
                        Key            = f.Key,
                        FileName       = f.FileName,
                        Extension      = f.Extension,
                        FileSize       = f.FileSize,
                        Url            = f.Url,
                        AttachmentType = dto.AttachmentTypes != null && i < dto.AttachmentTypes.Count
                            ? dto.AttachmentTypes[i] : null
                    });
                }
            }

            if (wasInMissingInfo)
            {
                var engineer = await _db.Engineers.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ApplicationUserId == (CurrentUser.Id ?? Guid.Empty));

                if (resumedStatusId.HasValue)
                {
                    // Inside a workflow: log it as the answer to a stage's question, carrying the
                    // stage on both sides because the request resumes exactly where it paused.
                    _db.FinancialClearanceActivities.Add(new FinancialClearanceActivity
                    {
                        FinancialClearanceId = dto.Id,
                        EngineerId           = engineer?.Id,
                        FromStatusId         = s.MissingInformation,
                        ToStatusId           = resumedStatusId.Value,
                        FromStageId          = clearance.CurrentStageId,
                        ToStageId            = clearance.CurrentStageId,
                        ActionType           = WorkflowActivityTypes.InfoProvided,
                        Comments             = "The requester supplied the missing information."
                    });
                }
                else
                {
                    _db.FinancialClearanceActivities.Add(new FinancialClearanceActivity
                    {
                        FinancialClearanceId = dto.Id,
                        EngineerId           = engineer?.Id,
                        FromStatusId         = s.MissingInformation,
                        ToStatusId           = s.InProgress,
                        ActionType           = "Resubmit"
                    });
                }
            }

            if (dto.Items != null || (dto.Attachments != null && dto.Attachments.Any()) || wasInMissingInfo)
                await _db.SaveChangesAsync();

            // Tell the stage that asked the question that the answer has arrived. Only for
            // workflow-driven clearances, so the existing non-workflow resubmit is unchanged.
            if (resumedStatusId.HasValue && clearance.DepartmentId.HasValue)
                await NotifyStageOfResumedClearanceAsync(
                    clearance.DepartmentId.Value, dto.Id, clearance.ClearanceNumber);

            return await GetByIdAsync(dto.Id);
        }

        /// <summary>
        /// Tells the department reviewing a workflow stage that the requester has answered: its
        /// team lead, or every member when it has no lead. Deliberately a separate method from the
        /// creation notification above rather than a refactor of it, so the long-standing creation
        /// path is left exactly as it was.
        /// </summary>
        private async Task NotifyStageOfResumedClearanceAsync(
            Guid departmentId, Guid clearanceId, string? clearanceNumber)
        {
            var title = _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceResumedTitle);
            var body = _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceResumedBody, clearanceNumber);

            try
            {
                var teamLeadUserId = await _db.EngineerDepartments
                    .Where(ed => ed.DepartmentId == departmentId
                              && ed.Engineer != null && !ed.Engineer.IsDeleted
                              && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer)
                    .Select(ed => ed.Engineer!.ApplicationUserId)
                    .FirstOrDefaultAsync();

                if (teamLeadUserId == Guid.Empty)
                {
                    teamLeadUserId = await (from eng in _db.Engineers
                                            join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                                            join role in _db.Roles on userRole.RoleId equals role.Id
                                            where eng.DepartmentId == departmentId
                                                  && role.Name == RoleNames.Teamleadengineer
                                            select eng.ApplicationUserId)
                                       .FirstOrDefaultAsync();
                }

                if (teamLeadUserId != Guid.Empty)
                {
                    await _notificationService.SendNotificationToUserAsync(
                        teamLeadUserId, title, body, clearanceId, departmentId);
                    return;
                }

                var joinIds = await _db.EngineerDepartments
                    .Where(ed => ed.DepartmentId == departmentId && !ed.Engineer!.IsDeleted)
                    .Select(ed => ed.Engineer!.ApplicationUserId).ToListAsync();
                var legacyIds = await _db.Engineers
                    .Where(e => e.DepartmentId == departmentId && !e.IsDeleted)
                    .Select(e => e.ApplicationUserId).ToListAsync();

                foreach (var uid in joinIds.Union(legacyIds).Where(u => u != Guid.Empty).Distinct())
                    await _notificationService.SendNotificationToUserAsync(
                        uid, title, body, clearanceId, departmentId);
            }
            catch (Exception ex)
            {
                // A failed push must never undo an update that is already committed.
                _logger.LogError(ex,
                    "FinancialClearance {ClearanceId}: failed to notify the stage of a resumed request.",
                    clearanceId);
            }
        }

        public async Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var clearance = await _db.FinancialClearances.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);
            if (clearance is null) return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");
            if (clearance.StatusId != s.New)
                return Error.Validation("FinancialClearance.CannotDelete", "Only new (draft) clearances can be deleted.");

            clearance.MarkAsDeleted(CurrentUser.Id ?? Guid.Empty);
            await _db.SaveChangesAsync();
            return GenericResponse.SuccessResult("Deleted successfully.");
        }

        public Task<ErrorOr<GetFinancialClearanceDto>> GetByIdAsync(Guid id)
            => GetByIdCoreAsync(id, applyVisibility: true);

        // Used by the anonymous printable-report endpoint: the visibility filter
        // reads CurrentUser and would return an empty set for anonymous callers.
        // Access control for this path is the unguessable request GUID.
        public Task<ErrorOr<GetFinancialClearanceDto>> GetByIdForPublicReportAsync(Guid id)
            => GetByIdCoreAsync(id, applyVisibility: false);

        private async Task<ErrorOr<GetFinancialClearanceDto>> GetByIdCoreAsync(Guid id, bool applyVisibility)
        {
            var query = _db.FinancialClearances
                .Include(c => c.Items)
                .Include(c => c.Department)
                .Include(c => c.Project)
                .Include(c => c.RequestedBy)
                .Include(c => c.AssignedTo)
                .Include(c => c.Status)
                .Include(c => c.Attachments)
                .Include(c => c.Activities).ThenInclude(a => a.Engineer)
                .Include(c => c.Activities).ThenInclude(a => a.FromStatus)
                .Include(c => c.Activities).ThenInclude(a => a.ToStatus)
                .Where(c => c.Id == id && !c.IsDeleted)
                .AsNoTracking();

            if (applyVisibility)
                query = await ApplyFinancialClearanceVisibilityAsync(query);
            var clearance = await query.FirstOrDefaultAsync();

            if (clearance is null) return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");
            return MapToDto(clearance);
        }

        /// <summary>
        /// Where this clearance sits in its workflow, and what the caller may do about it — the
        /// same contract as the engineer-request endpoint of the same name, so one client screen
        /// serves both. <c>hasWorkflow = false</c> means no workflow is configured for this
        /// request type, and the client keeps its existing status-based UI.
        /// </summary>
        public async Task<ErrorOr<RequestWorkflowStateDto>> GetWorkflowStateAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var query = _db.FinancialClearances
                .Include(c => c.Activities).ThenInclude(a => a.Engineer)
                .Where(c => c.Id == id && !c.IsDeleted)
                .AsSplitQuery();

            query = await ApplyFinancialClearanceVisibilityAsync(query);
            var clearance = await query.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

            if (clearance is null)
                return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");

            var history = (clearance.Activities ?? new List<FinancialClearanceActivity>())
                .Select(a => new WorkflowStagePass(
                    a.FromStageId,
                    a.ToStageId,
                    a.ActionType,
                    a.EngineerId,
                    a.Engineer == null ? null : $"{a.Engineer.nameEn} / {a.Engineer.nameAr}",
                    a.CreatedDate,
                    a.Comments));

            return await _workflow.GetStateAsync(clearance, history, cancellationToken);
        }

        // ---------------- COST CONTROL / FINANCE LINE REVIEW ----------------

        /// <summary>
        /// What the review screen needs per claimed line, and the current review state. Read-only,
        /// so it is scoped by the ordinary visibility rules rather than by who may adjust — the
        /// same way the engineer-request review context behaves.
        /// </summary>
        public async Task<ErrorOr<LineItemReviewSummaryDto>> GetLineItemReviewContextAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var query = _db.FinancialClearances
                .Include(c => c.Items).ThenInclude(i => i.AdjustedBy)
                .Where(c => c.Id == id && !c.IsDeleted)
                .AsSplitQuery();

            query = await ApplyFinancialClearanceVisibilityAsync(query);
            var clearance = await query.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

            if (clearance is null)
                return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");

            return BuildLineReviewSummary(clearance.Items);
        }

        /// <summary>
        /// Applies a reviewer's decisions: cut a claimed value, or strike a line off with a reason.
        /// The claimed value is never overwritten and no row is ever deleted, so the original claim
        /// stays auditable and the requester can see exactly what was cut and why.
        ///
        /// The item code a line is charged to can be corrected here too, by the reviewing stage
        /// and by the department holding the finished clearance — see <see cref="ItemCodeReview"/>.
        /// </summary>
        public async Task<ErrorOr<LineItemReviewSummaryDto>> ReviewLineItemsAsync(
            Guid id, ReviewLineItemsDto dto, CancellationToken cancellationToken = default)
        {
            var clearance = await _db.FinancialClearances
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken);

            if (clearance is null)
                return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");

            var permitResult = await _workflow.EnsureCanAdjustItemsAsync(clearance, cancellationToken);
            if (permitResult.IsError) return permitResult.Errors;
            var permit = permitResult.Value;

            if (dto.Items is null || dto.Items.Count == 0)
                return Error.Validation("Review.NoItems", "No item adjustments were supplied.");

            // "Whoever cut it, fixes it" — the holding department correcting a finished clearance
            // may only touch rows it adjusted itself or that nobody touched. A row a review stage
            // cut needs a reopen, not a quiet overwrite. Correcting only the item code overwrites
            // no decision, so those rows are not held to it.
            if (permit.IsDepartmentCorrection)
            {
                var adjusters = (clearance.Items ?? new List<FinancialClearanceItem>())
                    .Where(i => i.AdjustedById.HasValue
                             && dto.Items.Any(d => d.ItemId == i.Id && !IsItemCodeEditOnly(i, d, permit)))
                    .ToDictionary(i => i.Id, i => i.AdjustedById!.Value);

                var blocked = await _workflow.FindAdjustmentsOutsideDepartmentAsync(
                    adjusters, permit.DepartmentId, cancellationToken);

                if (blocked.Count > 0)
                    return Error.Validation("Review.AdjustedByAnotherDepartment",
                        $"{blocked.Count} of the item(s) sent were adjusted by a review stage, not by this department. "
                        + "Reopen the clearance to change those, or leave them out of this edit.");
            }

            var engineerId = await _db.Engineers
                .Where(e => e.ApplicationUserId == (CurrentUser.Id ?? Guid.Empty))
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            var now = DateTimeHelper.Now;
            var unresolved = new List<Guid>();
            var adjusted = 0;
            var excludedCount = 0;
            var codeChanges = new List<string>();

            foreach (var decision in dto.Items)
            {
                if (decision.IsExcluded && string.IsNullOrWhiteSpace(decision.ExclusionReason))
                    return Error.Validation("Review.ReasonRequired",
                        "A reason is required for every item being excluded.");

                var item = clearance.Items?.FirstOrDefault(i => i.Id == decision.ItemId);
                if (item is null) { unresolved.Add(decision.ItemId); continue; }

                // Decided before the code is written below, because it compares against it.
                var itemCodeEditOnly = IsItemCodeEditOnly(item, decision, permit);

                if (ItemCodeReview.Changes(decision, item.EffectiveCode))
                {
                    var newCode = ItemCodeReview.Normalize(decision.ItemCode);
                    if (newCode is { Length: > ItemCodeReview.MaxLength })
                        return Error.Validation("FinancialClearance.ItemCodeTooLong",
                            $"Item code for '{item.ItemName}' cannot exceed 100 characters.");

                    codeChanges.Add($"{item.ItemName}: {item.EffectiveCode ?? "—"} → {newCode ?? "—"}");
                    item.ApprovedCode = ItemCodeReview.ToStored(item.Code, newCode);
                }

                // AdjustedBy says who decided the value, and locks the row to them. Leaving it
                // alone is what keeps the row editable by both the stage and the department.
                if (itemCodeEditOnly) continue;

                if (decision.ApprovedAmount.HasValue)
                {
                    if (decision.ApprovedAmount.Value < 0)
                        return Error.Validation("Review.NegativeAmount",
                            "An approved value cannot be negative.");

                    // A review exists to cut a claim down to what is approved, not to inflate it.
                    if (decision.ApprovedAmount.Value > item.Value)
                        return Error.Validation("Review.AboveRequested",
                            $"Approved value ({decision.ApprovedAmount}) cannot exceed the claimed value ({item.Value}).");

                    item.ApprovedValue = decision.ApprovedAmount.Value;
                }

                item.IsExcluded = decision.IsExcluded;
                item.ExclusionReason = decision.IsExcluded ? decision.ExclusionReason : null;
                item.AdjustedById = engineerId;
                item.AdjustedAt = now;
                adjusted++;
                if (decision.IsExcluded) excludedCount++;
            }

            if (unresolved.Count > 0)
                return Error.NotFound("Review.ItemNotFound",
                    $"Item(s) {string.Join(", ", unresolved)} are not on this clearance.");

            // Every row came back exactly as it was: nothing to save, nothing worth a timeline entry.
            if (adjusted == 0 && codeChanges.Count == 0)
                return await GetLineItemReviewContextAsync(id, cancellationToken);

            var tally = ItemCodeReview.BuildTally(adjusted, excludedCount, codeChanges);

            await _db.FinancialClearanceActivities.AddAsync(new FinancialClearanceActivity
            {
                FinancialClearanceId = clearance.Id,
                EngineerId           = engineerId,
                FromStatusId         = clearance.StatusId,
                ToStatusId           = clearance.StatusId ?? Guid.Empty,
                FromStageId          = permit.Stage?.Id,
                ToStageId            = permit.Stage?.Id,
                ActionType           = permit.IsDepartmentCorrection
                    ? WorkflowActivityTypes.ItemsCorrectedByDepartment
                    : WorkflowActivityTypes.ItemsAdjusted,
                Comments             = string.IsNullOrWhiteSpace(dto.Comments)
                    ? tally
                    : $"{dto.Comments} ({tally})"
            }, cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);

            return await GetLineItemReviewContextAsync(id, cancellationToken);
        }

        private static bool IsItemCodeEditOnly(
            FinancialClearanceItem item, ReviewLineItemDto decision, ItemAdjustmentPermit permit)
            => ItemCodeReview.IsCodeEditOnly(decision, permit, item.EffectiveCode,
                item.ApprovedValue, item.IsExcluded, item.ExclusionReason);

        private static LineItemReviewSummaryDto BuildLineReviewSummary(
            ICollection<FinancialClearanceItem>? items)
        {
            var rows = (items ?? new List<FinancialClearanceItem>())
                .Select(i => new LineItemReviewContextDto
                {
                    ItemId          = i.Id,
                    AmountKind      = "Value",
                    Code            = i.EffectiveCode,
                    SubmittedCode   = i.Code,
                    Name            = i.ItemName,
                    Notes           = i.Description,
                    RequestedAmount = i.Value,
                    ApprovedAmount  = i.ApprovedValue,
                    IsExcluded      = i.IsExcluded,
                    ExclusionReason = i.ExclusionReason,
                    AdjustedByName  = i.AdjustedBy == null
                        ? null : $"{i.AdjustedBy.nameEn} / {i.AdjustedBy.nameAr}",
                    AdjustedAt      = i.AdjustedAt,
                    EffectiveAmount = i.EffectiveValue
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

        private async Task<bool> DepartmentHasTeamLeadAsync(Guid departmentId)
        {
            var teamleadRoleName = Contracting.Shared.Constants.RoleNames.Teamleadengineer;

            // A soft-deleted engineer cannot sign in, so one must not count as the department's
            // lead: the department would look led while nobody could act on its requests.
            var hasViaDepRole = await _db.EngineerDepartments
                .AnyAsync(ed => ed.DepartmentId == departmentId
                             && ed.Engineer != null && !ed.Engineer.IsDeleted
                             && ed.Role != null && ed.Role.Name == teamleadRoleName);
            if (hasViaDepRole) return true;

            return await (from eng in _db.Engineers
                          join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                          join role in _db.Roles on userRole.RoleId equals role.Id
                          where eng.DepartmentId == departmentId && role.Name == teamleadRoleName
                          select eng.Id).AnyAsync();
        }

        private async Task<bool> IsEngineerTeamLeadOfDepartmentAsync(Guid engineerId, Guid departmentId)
        {
            var teamleadRoleName = Contracting.Shared.Constants.RoleNames.Teamleadengineer;

            var isTeamLeadViaDeptRole = await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == engineerId
                             && ed.DepartmentId == departmentId
                             && ed.Role != null && ed.Role.Name == teamleadRoleName);
            if (isTeamLeadViaDeptRole) return true;

            return await (from eng in _db.Engineers
                          join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                          join role in _db.Roles on userRole.RoleId equals role.Id
                          where eng.Id == engineerId && eng.DepartmentId == departmentId && role.Name == teamleadRoleName
                          select eng.Id).AnyAsync();
        }

        // When a department has no team lead, there is nobody to run the "assign"/"submit" steps, so a
        // clearance can sit in New/MissingInformation forever. Lets any engineer belonging to that
        // department claim + approve it directly in one step. Mirrors LaborAttendanceService's
        // CanAutoClaimNoTeamLeadRequestAsync.
        private async Task<bool> CanAutoClaimNoTeamLeadRequestAsync(Guid? departmentId, Guid engineerId)
        {
            if (!departmentId.HasValue) return false;

            if (await DepartmentHasTeamLeadAsync(departmentId.Value)) return false;

            return await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == engineerId && ed.DepartmentId == departmentId.Value)
                || await _db.Engineers.AnyAsync(e => e.Id == engineerId && e.DepartmentId == departmentId.Value);
        }

        // Applies the "department without a team lead → visible to the whole department until claimed"
        // rule to a financial-clearance query. Admins and department team leads see everything in their
        // scope; other engineers only see unassigned clearances in team-lead-less departments they belong
        // to, plus anything already assigned to or requested by them. Mirrors
        // LaborAttendanceService.ApplyLaborAttendanceVisibilityAsync.
        private async Task<IQueryable<FinancialClearance>> ApplyFinancialClearanceVisibilityAsync(
            IQueryable<FinancialClearance> query)
        {
            var roles = CurrentUser.Roles;
            var isAdmin = roles.Any(r => r.Equals(Contracting.Shared.Constants.RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                      || r.Equals(Contracting.Shared.Constants.RoleNames.Admin, StringComparison.OrdinalIgnoreCase));
            if (isAdmin) return query;

            if (string.IsNullOrEmpty(CurrentUser.UserId) || !Guid.TryParse(CurrentUser.UserId, out var currentUserId))
                return query.Where(r => false);

            var engineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == currentUserId);

            if (engineer == null)
                return query.Where(r => false);

            var teamLeadDeptIds = await (from ed in _db.EngineerDepartments
                                         join role in _db.Roles on ed.RoleId equals role.Id
                                         where ed.EngineerId == engineer.Id && role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer
                                         select ed.DepartmentId)
                                        .ToListAsync();

            if (!teamLeadDeptIds.Any() && engineer.DepartmentId.HasValue)
            {
                var isTeamLeadViaRoles = await (from userRole in _db.UserRoles
                                                join role in _db.Roles on userRole.RoleId equals role.Id
                                                where userRole.UserId == engineer.ApplicationUserId
                                                      && role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer
                                                select role.Id).AnyAsync();
                if (isTeamLeadViaRoles)
                    teamLeadDeptIds.Add(engineer.DepartmentId.Value);
            }

            if (teamLeadDeptIds.Any())
            {
                return query.Where(r =>
                    (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                    || r.AssignedToId == engineer.Id
                    || r.RequestedById == engineer.Id);
            }

            var allEngineerDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id)
                .Select(ed => ed.DepartmentId)
                .ToListAsync();

            if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
                allEngineerDeptIds.Add(engineer.DepartmentId.Value);

            if (!allEngineerDeptIds.Any())
                return query.Where(r => r.RequestedById == engineer.Id || r.AssignedToId == engineer.Id);

            // A soft-deleted engineer cannot act, so counting one as the lead would leave the
            // department looking led while nobody can pick anything up — every member is then shown
            // only what is already assigned to them. EngineerDepartments rows outlive the engineer's
            // deletion, so this side has to say so; the legacy branch below reads _db.Engineers,
            // where the global soft-delete filter already excludes them. Matches
            // DepartmentHasTeamLeadAsync, which the workflow checks use.
            var deptIdsWithTeamLead = await (from ed in _db.EngineerDepartments
                                             join role in _db.Roles on ed.RoleId equals role.Id
                                             where allEngineerDeptIds.Contains(ed.DepartmentId)
                                                   && role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer
                                                   && ed.Engineer != null && !ed.Engineer.IsDeleted
                                             select ed.DepartmentId)
                                            .Distinct()
                                            .ToListAsync();

            var legacyTeamLeadDeptIds = await (from eng in _db.Engineers
                                               join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                                               join role in _db.Roles on userRole.RoleId equals role.Id
                                               where allEngineerDeptIds.Contains(eng.DepartmentId ?? Guid.Empty)
                                                     && role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer
                                               select eng.DepartmentId!.Value)
                                              .Distinct()
                                              .ToListAsync();

            foreach (var id2 in legacyTeamLeadDeptIds.Where(id2 => !deptIdsWithTeamLead.Contains(id2)))
                deptIdsWithTeamLead.Add(id2);

            var deptsWithoutTeamLead = allEngineerDeptIds.Where(d => !deptIdsWithTeamLead.Contains(d)).ToList();
            var deptsWithTeamLead = deptIdsWithTeamLead.Where(d => allEngineerDeptIds.Contains(d)).ToList();

            return query.Where(r =>
                (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                    && (r.AssignedToId == null || r.AssignedToId == Guid.Empty || r.AssignedToId == engineer.Id))
                || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.AssignedToId == engineer.Id)
                || r.AssignedToId == engineer.Id
                || r.RequestedById == engineer.Id);
        }

        public async Task<PaginatedList<GetFinancialClearanceDto>> GetAllAsync(FinancialClearanceFilterDto filter)
        {
            var query = _db.FinancialClearances
                .Include(c => c.Items)
                .Include(c => c.Department)
                .Include(c => c.Project)
                .Include(c => c.RequestedBy)
                .Include(c => c.AssignedTo)
                .Include(c => c.Status)
                .Include(c => c.Attachments)
                .Include(c => c.Activities).ThenInclude(a => a.Engineer)
                .Include(c => c.Activities).ThenInclude(a => a.FromStatus)
                .Include(c => c.Activities).ThenInclude(a => a.ToStatus)
                .Where(c => !c.IsDeleted)
                .AsNoTracking();

            query = await ApplyFinancialClearanceVisibilityAsync(query);

            if (filter.StatusId.HasValue)
                query = query.Where(c => c.StatusId == filter.StatusId);

            if (filter.ProjectId.HasValue)    query = query.Where(c => c.ProjectId == filter.ProjectId);
            if (filter.DepartmentId.HasValue) query = query.Where(c => c.DepartmentId == filter.DepartmentId);
            if (filter.BranchId.HasValue)     query = query.Where(c => c.Project != null && c.Project.BranchId == filter.BranchId);
            if (filter.RequestedById.HasValue) query = query.Where(c => c.RequestedById == filter.RequestedById);
            if (filter.AssignedToId.HasValue) query = query.Where(c => c.AssignedToId == filter.AssignedToId);
            if (filter.FromDate.HasValue)     query = query.Where(c => c.RequestDate >= filter.FromDate);
            if (filter.ToDate.HasValue)       query = query.Where(c => c.RequestDate <= filter.ToDate);
            if (!string.IsNullOrWhiteSpace(filter.Search))
                query = query.Where(c => c.ClearanceNumber!.Contains(filter.Search) || c.EmployeeName!.Contains(filter.Search));

            var totalCount = await query.CountAsync();
            var items = await query
                .OrderByDescending(c => c.CreatedDate)
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync();

            return new PaginatedList<GetFinancialClearanceDto>(
                items.Select(MapToDto).ToList(),
                totalCount, filter.PageIndex, filter.PageSize);
        }

        public async Task<ErrorOr<GetFinancialClearanceDto>> TakeActionAsync(Guid id, FinancialClearanceActionDto dto)
        {
            try
            {
                return await TakeActionInternalAsync(id, dto);
            }
            catch (Exception ex)
            {
                return Error.Failure("FinancialClearance.Error", ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async Task<ErrorOr<GetFinancialClearanceDto>> TakeActionInternalAsync(Guid id, FinancialClearanceActionDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var clearance = await _db.FinancialClearances
                .Include(c => c.Attachments)
                .Include(c => c.Activities)
                .Include(c => c.RequestedBy)
                .Include(c => c.AssignedTo)
                .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);

            if (clearance is null) return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");

            var engineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId!));

            var fromStatusId = clearance.StatusId;
            Guid toStatusId;
            Engineer? newlyAssignedEngineer = null;
            var actionLower = dto.ActionType.Trim().ToLower();

            // Clearances running a configured stage workflow go through the engine instead of the
            // hard-coded ladder below: the stage decides the status and the owning department.
            //
            // Reopen is the exception to "must be at a stage": it is how a FINISHED request is put
            // back onto a review stage, so having no current stage is its precondition. The engine
            // rejects it when the request is still at one.
            if (WorkflowActions.IsWorkflowAction(actionLower)
                && (clearance.CurrentStageId.HasValue
                    || (clearance.WorkflowId.HasValue && WorkflowActions.Is(actionLower, WorkflowActions.Reopen))))
                return await TakeWorkflowActionAsync(clearance, engineer, dto, actionLower);

            switch (actionLower)
            {
                case "assign":
                    if (clearance.StatusId == s.Completed || clearance.StatusId == s.Rejected)
                        return Error.Validation("FinancialClearance.InvalidAction", "Cannot assign a completed or rejected clearance.");
                    if (!dto.AssignedToId.HasValue || dto.AssignedToId == Guid.Empty)
                        return Error.Validation("FinancialClearance.AssignedToRequired", "AssignedToId is required for assign action.");

                    if (clearance.DepartmentId.HasValue && engineer != null)
                    {
                        var departmentId = clearance.DepartmentId.Value;
                        var isManager = await IsEngineerTeamLeadOfDepartmentAsync(engineer.Id, departmentId);

                        if (!isManager)
                        {
                            var departmentHasTeamLead = await DepartmentHasTeamLeadAsync(departmentId);
                            if (departmentHasTeamLead)
                                return Error.Unauthorized("FinancialClearance.Unauthorized", "Only the department team lead can assign this clearance.");

                            var isEngineerInDepartment = await _db.EngineerDepartments
                                .AnyAsync(ed => ed.EngineerId == engineer.Id && ed.DepartmentId == departmentId)
                                || engineer.DepartmentId == departmentId;
                            if (!isEngineerInDepartment)
                                return Error.Unauthorized("FinancialClearance.Unauthorized", "You are not authorized to assign this clearance.");

                            // No team lead in this department: a normal engineer may only claim the clearance for themselves.
                            if (dto.AssignedToId.Value != engineer.Id)
                                return Error.Unauthorized("FinancialClearance.Unauthorized", "This department has no team lead — you can only assign this clearance to yourself.");
                        }
                    }

                    var assignedEngineer = await _db.Engineers.AsNoTracking()
                        .FirstOrDefaultAsync(e => e.Id == dto.AssignedToId);
                    if (assignedEngineer is null)
                        return Error.NotFound("FinancialClearance.EngineerNotFound", "Assigned engineer not found.");
                    clearance.AssignedToId = dto.AssignedToId;
                    newlyAssignedEngineer = assignedEngineer;
                    toStatusId = s.InProgress;
                    break;

                case "submit":
                    // New → InProgress (first submit) or MissingInformation → InProgress (resubmit after fix)
                    if (clearance.StatusId != s.New && clearance.StatusId != s.MissingInformation)
                        return Error.Validation("FinancialClearance.InvalidAction", "Only new or missing-information clearances can be submitted.");
                    toStatusId = s.InProgress;
                    break;

                case "review":
                    // InProgress stays InProgress, just logs the review activity
                    if (clearance.StatusId != s.InProgress)
                        return Error.Validation("FinancialClearance.InvalidAction", "Only submitted clearances can be reviewed.");
                    toStatusId = s.InProgress;
                    break;

                case "approve":
                    // InProgress → Completed
                    if (clearance.StatusId != s.InProgress)
                    {
                        // No team lead in the department: the clearance may still be sitting in
                        // New/MissingInformation because there was never anyone to run the
                        // "assign"/"submit" steps. Let a department engineer claim + approve it directly.
                        if ((clearance.StatusId == s.New || clearance.StatusId == s.MissingInformation)
                            && engineer != null
                            && await CanAutoClaimNoTeamLeadRequestAsync(clearance.DepartmentId, engineer.Id))
                        {
                            clearance.AssignedToId = engineer.Id;
                            newlyAssignedEngineer = engineer;
                        }
                        else
                        {
                            return Error.Validation("FinancialClearance.InvalidAction", "Only submitted clearances can be approved.");
                        }
                    }
                    toStatusId = s.Completed;
                    break;

                case "close":
                    // Completed → Completed (only allowed after Approve, not after Close)
                    if (clearance.StatusId != s.Completed)
                        return Error.Validation("FinancialClearance.InvalidAction", "Only approved clearances can be closed.");

                    var lastActionType = clearance.Activities
                        .OrderByDescending(a => a.CreatedDate)
                        .FirstOrDefault()?.ActionType;
                    if (lastActionType?.Equals("close", StringComparison.OrdinalIgnoreCase) == true)
                        return Error.Validation("FinancialClearance.AlreadyClosed", "This clearance has already been closed.");

                    if (!clearance.Attachments.Any() && dto.Attachments == null)
                        return Error.Validation("FinancialClearance.MissingAttachments", "At least one attachment is required before closing. Upload a file with this action or attach one beforehand.");

                    toStatusId = s.Completed;
                    break;

                case "reject":
                    // New or InProgress → Rejected
                    if (clearance.StatusId == s.Completed || clearance.StatusId == s.Rejected)
                        return Error.Validation("FinancialClearance.InvalidAction", "Cannot reject a completed or already-rejected clearance.");
                    toStatusId = s.Rejected;
                    break;

                case "missing_info":
                case "missinginfo":
                case "needs_update":
                    toStatusId = s.MissingInformation;
                    break;

                case "hold":
                case "on_hold":
                    // Any active clearance can be put On Hold; completed/rejected are final.
                    if (!s.Hold.HasValue)
                        return Error.Validation("FinancialClearance.HoldNotConfigured", "The 'On Hold' status is not configured.");
                    if (clearance.StatusId == s.Completed || clearance.StatusId == s.Rejected)
                        return Error.Validation("FinancialClearance.InvalidAction", "Cannot put a completed or rejected clearance on hold.");
                    if (clearance.StatusId == s.Hold.Value)
                        return Error.Validation("FinancialClearance.AlreadyOnHold", "This clearance is already on hold.");
                    toStatusId = s.Hold.Value;
                    break;

                case "resume":
                    // On Hold → In Progress
                    if (!s.Hold.HasValue || clearance.StatusId != s.Hold.Value)
                        return Error.Validation("FinancialClearance.InvalidAction", "Only on-hold clearances can be resumed.");
                    toStatusId = s.InProgress;
                    break;

                default:
                    return Error.Validation("FinancialClearance.UnknownAction", $"Unknown action: {dto.ActionType}. Valid values: Assign, Submit, Review, Approve, Close, Reject, MissingInfo, Hold, Resume");
            }

            var now = Contracting.Shared.Common.DateTimeHelper.Now;
            var userId = CurrentUser.Id;

            // Use ExecuteUpdateAsync to avoid EF change-tracking concurrency issues
            await _db.FinancialClearances
                .Where(c => c.Id == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.StatusId, toStatusId)
                    .SetProperty(c => c.AssignedToId, clearance.AssignedToId)
                    .SetProperty(c => c.ModifiedDate, now)
                    .SetProperty(c => c.ModifiedBy, userId));

            var activity = new FinancialClearanceActivity
            {
                FinancialClearanceId = clearance.Id,
                EngineerId = engineer?.Id,
                FromStatusId = fromStatusId,
                ToStatusId = toStatusId,
                ActionType = dto.ActionType,
                Comments = dto.Comments,
            };
            activity.MarkAsCreated(userId ?? Guid.Empty);
            _db.FinancialClearanceActivities.Add(activity);

            if (dto.Attachments != null)
            {
                var uploaded = await _storageService.UploadFiles(new List<Microsoft.AspNetCore.Http.IFormFile> { dto.Attachments });
                if (uploaded != null && uploaded.Count > 0)
                {
                    var f = uploaded[0];
                    _db.FinancialClearanceAttachments.Add(new FinancialClearanceAttachment
                    {
                        FinancialClearanceId = clearance.Id,
                        Key = f.Key, FileName = f.FileName, Extension = f.Extension,
                        FileSize = f.FileSize, Url = f.Url,
                        AttachmentType = dto.AttachmentType
                    });
                }
            }

            await _db.SaveChangesAsync();

            await NotifyOnTakeActionAsync(clearance, actionLower, newlyAssignedEngineer);

            // Read back WITHOUT the visibility filter. The action has already been committed, and
            // an approve moves the clearance to the next stage's department — which the person who
            // just approved it is usually not in. Filtering here made a successful action answer
            // "404 Financial clearance not found", so the client reported a failure for work that
            // had in fact been done. Whoever was allowed to act is allowed to see the result.
            return await GetByIdCoreAsync(clearance.Id, applyVisibility: false);
        }

        /// <summary>
        /// Approve / return / reject one stage of a configured workflow. The engine owns the rules
        /// and the authorization; this applies the transition and logs it in this type's own
        /// activity table.
        /// </summary>
        private async Task<ErrorOr<GetFinancialClearanceDto>> TakeWorkflowActionAsync(
            FinancialClearance clearance,
            Engineer? engineer,
            FinancialClearanceActionDto dto,
            string actionLower)
        {
            var prepared = await _workflow.PrepareTransitionAsync(
                clearance, actionLower, dto.ToStageId, dto.Comments);

            if (prepared.IsError) return prepared.Errors;

            var transition = prepared.Value;
            _workflow.Apply(clearance, transition);

            // The clearance moved department, so the previous stage's assignee is no longer the
            // right owner — it lands in the new department's queue unassigned.
            if (transition.ToDepartmentId != transition.FromDepartmentId)
            {
                clearance.AssignedToId = null;
            }
            else if (!clearance.AssignedToId.HasValue || clearance.AssignedToId.Value == Guid.Empty)
            {
                // A department with no team lead has nobody to distribute work, so its stage shows
                // to every member and whoever acts first takes it — the same claim-by-acting rule
                // the non-workflow path applies, so a lead-less department is not a dead end.
                var stageDepartmentId = transition.ToDepartmentId ?? transition.FromDepartmentId;
                if (stageDepartmentId.HasValue && engineer is not null
                    && !await DepartmentHasTeamLeadAsync(stageDepartmentId.Value))
                {
                    clearance.AssignedToId = engineer.Id;
                }
            }

            var activity = new FinancialClearanceActivity
            {
                FinancialClearanceId = clearance.Id,
                EngineerId   = engineer?.Id,
                FromStatusId = transition.FromStatusId,
                ToStatusId   = transition.ToStatusId,
                FromStageId  = transition.FromStageId,
                ToStageId    = transition.ToStageId,
                ActionType   = transition.ActivityType,
                Comments     = transition.Comments
            };
            activity.MarkAsCreated(CurrentUser.Id ?? Guid.Empty);
            _db.FinancialClearanceActivities.Add(activity);

            // One row per stage the clearance passed straight over, so the timeline accounts for
            // the jump instead of showing an unexplained gap.
            foreach (var skipped in transition.SkippedStages)
            {
                var skipRow = new FinancialClearanceActivity
                {
                    FinancialClearanceId = clearance.Id,
                    EngineerId   = engineer?.Id,
                    FromStatusId = transition.FromStatusId,
                    ToStatusId   = transition.ToStatusId,
                    FromStageId  = transition.FromStageId,
                    ToStageId    = skipped.StageId,
                    ActionType   = WorkflowActivityTypes.StageSkipped,
                    Comments     = $"{skipped.NameEn ?? $"Stage {skipped.Sequence}"}: {skipped.Reason}"
                };
                skipRow.MarkAsCreated(CurrentUser.Id ?? Guid.Empty);
                _db.FinancialClearanceActivities.Add(skipRow);
            }

            await _db.SaveChangesAsync();

            await NotifyOnTakeActionAsync(clearance, actionLower, null);

            // Read back WITHOUT the visibility filter. The action has already been committed, and
            // an approve moves the clearance to the next stage's department — which the person who
            // just approved it is usually not in. Filtering here made a successful action answer
            // "404 Financial clearance not found", so the client reported a failure for work that
            // had in fact been done. Whoever was allowed to act is allowed to see the result.
            return await GetByIdCoreAsync(clearance.Id, applyVisibility: false);
        }

        // Every action here changes something a specific person is waiting on - the assignee,
        // or the original requester - so each must notify that person. Wrapped defensively so a
        // notification failure never rolls back or blocks the action itself, and never disappears
        // without a trace the way the Transfer Request notify path once did.
        private async Task NotifyOnTakeActionAsync(FinancialClearance clearance, string actionLower, Engineer? newlyAssignedEngineer)
        {
            try
            {
                switch (actionLower)
                {
                    case "assign":
                        if (newlyAssignedEngineer is not null)
                            await _notificationService.SendNotificationToUserAsync(
                                newlyAssignedEngineer.ApplicationUserId,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceAssignedTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceAssignedBody, clearance.ClearanceNumber),
                                clearance.Id);
                        break;

                    case "submit":
                        // Resubmission after Missing Information goes back to whoever is already
                        // assigned; the very first submit (New -> InProgress) has no assignee yet.
                        if (clearance.AssignedTo is not null)
                            await _notificationService.SendNotificationToUserAsync(
                                clearance.AssignedTo.ApplicationUserId,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceResubmittedTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceResubmittedBody, clearance.ClearanceNumber),
                                clearance.Id);
                        break;

                    case "approve":
                        if (clearance.RequestedBy is not null)
                            await _notificationService.SendNotificationToUserAsync(
                                clearance.RequestedBy.ApplicationUserId,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceApprovedTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceApprovedBody, clearance.ClearanceNumber),
                                clearance.Id);

                        // Fan-out: notify all engineers in departments with NotifyAfterFinancialClearanceApprove in this branch.
                        // IgnoreQueryFilters on the branch lookups so a soft-deleted project/department
                        // doesn't silently block branch resolution.
                        Guid? fcBranchId = null;
                        if (clearance.ProjectId.HasValue)
                            fcBranchId = await _db.Projects
                                .IgnoreQueryFilters()
                                .Where(p => p.Id == clearance.ProjectId.Value)
                                .Select(p => (Guid?)p.BranchId)
                                .FirstOrDefaultAsync();
                        if (!fcBranchId.HasValue && clearance.DepartmentId.HasValue)
                            fcBranchId = await _db.Departmentes
                                .IgnoreQueryFilters()
                                .Where(d => d.Id == clearance.DepartmentId.Value)
                                .Select(d => (Guid?)d.BranchId)
                                .FirstOrDefaultAsync();

                        if (!fcBranchId.HasValue)
                        {
                            _logger.LogWarning(
                                "FinancialClearance {ClearanceId}: cannot resolve branch for fan-out (ProjectId={ProjectId}, DepartmentId={DeptId}). No department notifications will be sent.",
                                clearance.Id, clearance.ProjectId, clearance.DepartmentId);
                        }
                        else
                        {
                            var fcNotifyDeptIds = await _db.Departmentes
                                .Where(d => d.BranchId == fcBranchId.Value && d.NotifyAfterFinancialClearanceApprove && !d.IsDeleted)
                                .Select(d => d.Id)
                                .ToListAsync();

                            foreach (var deptId in fcNotifyDeptIds)
                            {
                                var fromJoin = await _db.EngineerDepartments
                                    .Where(ed => ed.DepartmentId == deptId && !ed.Engineer!.IsDeleted)
                                    .Select(ed => ed.Engineer!.ApplicationUserId).ToListAsync();
                                var fromLegacy = await _db.Engineers
                                    .Where(e => e.DepartmentId == deptId && !e.IsDeleted)
                                    .Select(e => e.ApplicationUserId).ToListAsync();
                                var recipients = fromJoin.Union(fromLegacy)
                                    .Where(uid => uid != Guid.Empty).Distinct();

                                foreach (var recipientUserId in recipients)
                                    await _notificationService.SendFanOutNotificationAsync(
                                        recipientUserId,
                                        _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceReadyTitle),
                                        _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceReadyBody, clearance.ClearanceNumber),
                                        clearance.Id, deptId, null, "FinancialClearance");
                            }
                        }
                        break;

                    case "close":
                        if (clearance.RequestedBy is not null)
                            await _notificationService.SendNotificationToUserAsync(
                                clearance.RequestedBy.ApplicationUserId,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceClosedTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceClosedBody, clearance.ClearanceNumber),
                                clearance.Id);
                        break;

                    case "reject":
                        if (clearance.RequestedBy is not null)
                            await _notificationService.SendNotificationToUserAsync(
                                clearance.RequestedBy.ApplicationUserId,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceRejectedTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceRejectedBody, clearance.ClearanceNumber),
                                clearance.Id);
                        break;

                    case "missing_info":
                    case "missinginfo":
                    case "needs_update":
                        if (clearance.RequestedBy is not null)
                            await _notificationService.SendNotificationToUserAsync(
                                clearance.RequestedBy.ApplicationUserId,
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceMissingInfoTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceMissingInfoBody, clearance.ClearanceNumber),
                                clearance.Id);
                        break;
                }
            }
            catch (Exception ex)
            {
                // Never let a notification failure surface as an error on the action itself -
                // the status change already succeeded and was saved above. But it must be
                // logged, not silently swallowed, or a broken notification path is undiagnosable.
                _logger.LogError(ex,
                    "FinancialClearance {ClearanceId} action {Action}: failed to send notification.",
                    clearance.Id, actionLower);
            }
        }

        public async Task<ErrorOr<GetFinancialClearanceDto>> ReassignAsync(Guid id, ReassignFinancialClearanceDto dto)
        {
            try
            {
                return await ReassignInternalAsync(id, dto);
            }
            catch (Exception ex)
            {
                return Error.Failure("FinancialClearance.Error", ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async Task<ErrorOr<GetFinancialClearanceDto>> ReassignInternalAsync(Guid id, ReassignFinancialClearanceDto dto)
        {
            var clearance = await _db.FinancialClearances
                .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);

            if (clearance is null)
                return Error.NotFound("FinancialClearance.NotFound", "Financial clearance not found.");

            if (string.IsNullOrEmpty(CurrentUser.UserId) || !Guid.TryParse(CurrentUser.UserId, out var currentUserId))
                return Error.Unauthorized("Auth.Unauthorized", "User is not authenticated.");

            if (dto.AssignedToId == Guid.Empty)
                return Error.Validation("FinancialClearance.AssignedToRequired", "AssignedToId is required.");

            var newAssignee = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == dto.AssignedToId);
            if (newAssignee is null)
                return Error.NotFound("FinancialClearance.EngineerNotFound", "Assigned engineer not found.");

            if (clearance.AssignedToId == dto.AssignedToId)
                return Error.Validation("FinancialClearance.AlreadyAssigned", "The request is already assigned to this engineer.");

            if (clearance.StatusId is null)
                return Error.Validation("FinancialClearance.InvalidState", "Cannot reassign a clearance with no status.");

            var actingEngineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == currentUserId);

            // A workflow stage advance deliberately clears the assignee, so a clearance arriving in
            // a department is unassigned and the receiving lead has to hand it to someone. This
            // therefore covers the first assignment as well as a later reassignment — refusing the
            // unassigned case left workflow-driven clearances with no way to be distributed.
            var isCurrentlyAssigned = clearance.AssignedToId.HasValue
                                   && clearance.AssignedToId.Value != Guid.Empty;

            if (clearance.DepartmentId.HasValue && actingEngineer != null)
            {
                var departmentId = clearance.DepartmentId.Value;
                var isManager = await IsEngineerTeamLeadOfDepartmentAsync(actingEngineer.Id, departmentId);
                var isCurrentAssignee = isCurrentlyAssigned
                                     && clearance.AssignedToId == actingEngineer.Id;

                if (await DepartmentHasTeamLeadAsync(departmentId))
                {
                    if (!isManager && !isCurrentAssignee)
                        return Error.Forbidden("FinancialClearance.TeamLeadOnly",
                            "Only the department team lead or the current assignee can reassign this clearance.");
                }
                else if (isCurrentlyAssigned)
                {
                    // No team lead: only the person holding it may hand it on.
                    if (!isCurrentAssignee)
                        return Error.Forbidden("FinancialClearance.AssigneeOnly",
                            "This clearance is assigned to another engineer, and the department has no team lead who could reassign it.");
                }
                else
                {
                    // No team lead and unassigned: any member of the department may take it on.
                    var isMember = await _db.EngineerDepartments
                            .AnyAsync(ed => ed.EngineerId == actingEngineer.Id && ed.DepartmentId == departmentId)
                        || await _db.Engineers
                            .AnyAsync(e => e.Id == actingEngineer.Id && e.DepartmentId == departmentId);

                    if (!isMember)
                        return Error.Forbidden("FinancialClearance.NotInDepartment",
                            "This clearance is with another department, so it cannot be assigned from here.");
                }

                // The assignee has to belong to the department that currently holds the clearance,
                // or it disappears into a department that does not own it and nobody there can act.
                var assigneeInDepartment = await _db.EngineerDepartments
                        .AnyAsync(ed => ed.EngineerId == dto.AssignedToId && ed.DepartmentId == departmentId)
                    || newAssignee.DepartmentId == departmentId;

                if (!assigneeInDepartment)
                    return Error.Validation("FinancialClearance.AssigneeNotInDepartment",
                        $"{newAssignee.nameEn} is not a member of the department that holds this clearance.");
            }

            var userId = CurrentUser.Id;
            var now = DateTimeHelper.Now;

            // Update the assignee directly to avoid EF tracking issues with unloaded collections.
            await _db.FinancialClearances
                .Where(c => c.Id == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.AssignedToId, dto.AssignedToId)
                    .SetProperty(c => c.ModifiedDate, now)
                    .SetProperty(c => c.ModifiedBy, userId));

            var activity = new FinancialClearanceActivity
            {
                FinancialClearanceId = clearance.Id,
                EngineerId = actingEngineer?.Id,
                FromStatusId = clearance.StatusId,
                ToStatusId = clearance.StatusId.Value,
                ActionType = "reassign",
                Comments = dto.Comments
            };
            activity.MarkAsCreated(userId ?? Guid.Empty);
            _db.FinancialClearanceActivities.Add(activity);
            await _db.SaveChangesAsync();

            try
            {
                // Not when the caller assigned it to themselves ("assign to me").
                if (newAssignee.ApplicationUserId != currentUserId)
                {
                    await _notificationService.SendNotificationToUserAsync(
                        newAssignee.ApplicationUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceReassignedTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationFinancialClearanceReassignedBody, clearance.ClearanceNumber),
                        id);
                }
            }
            catch (Exception ex)
            {
                // The reassignment itself already succeeded and was saved above - a notification
                // failure must not turn a successful reassign into an API error response.
                _logger.LogError(ex, "FinancialClearance {ClearanceId} reassign: failed to send notification.", id);
            }

            // Read back WITHOUT the visibility filter: the change is already committed, and it can
            // put the request out of the actor's own view (a stage advance moves it to the next
            // department; assigning it to someone else hides it from a member of a lead-less
            // department). Filtering here turned a successful action into "404 not found".
            return await GetByIdCoreAsync(clearance.Id, applyVisibility: false);
        }

        private async Task<string> GenerateClearanceNumberAsync()
        {
            var year = DateTime.UtcNow.Year;
            var count = await _db.FinancialClearances.CountAsync(c => c.CreatedDate.Year == year);
            return $"FIN-{year}-{(count + 1):D5}";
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

        /// <summary>How much of the submitted spend a review took off, by cutting or excluding lines.</summary>
        private static decimal ReviewedOff(FinancialClearance c) => c.Items.Sum(i => i.Value - i.EffectiveValue);

        private GetFinancialClearanceDto MapToDto(FinancialClearance c) => new()
        {
            Id = c.Id,
            ClearanceNumber = c.ClearanceNumber,
            EmployeeName = c.EmployeeName,
            DepartmentId = c.DepartmentId,
            Department = c.Department is null ? null : new GetDepartmentDto { Id = c.Department.Id, nameEn = c.Department.nameEn, nameAr = c.Department.nameAr },
            ProjectId = c.ProjectId,
            Project = c.Project is null ? null : new GetProjectDto { Id = c.Project.Id, nameEn = c.Project.nameEn, nameAr = c.Project.nameAr },
            RequestDate = c.RequestDate,
            FromDate = c.FromDate,
            ToDate = c.ToDate,
            AdvanceAmount = c.AdvanceAmount,
            Total = c.SpentAmount,
            RemainingAmount = c.RemainingAmount,
            EffectiveTotal = c.SpentAmount - ReviewedOff(c),
            EffectiveRemainingAmount = c.RemainingAmount + ReviewedOff(c),
            Notes = c.Notes,
            Items = c.Items.Select(i => new GetFinancialClearanceItemDto
            {
                Id = i.Id,
                Code = i.EffectiveCode,
                SubmittedCode = i.Code,
                IsCodeChanged = i.ApprovedCode is not null,
                ItemName = i.ItemName,
                Description = i.Description,
                Value = i.Value,
                ApprovedValue = i.ApprovedValue,
                EffectiveValue = i.EffectiveValue,
                IsValueChanged = i.EffectiveValue != i.Value,
                IsExcluded = i.IsExcluded,
                ExclusionReason = i.ExclusionReason
            }).ToList(),
            StatusId = c.StatusId,
            Status = MapStatus(c.Status),
            RequestedById = c.RequestedById,
            RequestedBy = c.RequestedBy is null ? null : new GetEngineerDto { Id = c.RequestedBy.Id, nameEn = c.RequestedBy.nameEn, nameAr = c.RequestedBy.nameAr },
            AssignedToId = c.AssignedToId,
            AssignedTo = c.AssignedTo is null ? null : new GetEngineerDto { Id = c.AssignedTo.Id, nameEn = c.AssignedTo.nameEn, nameAr = c.AssignedTo.nameAr },
            CreatedDate = c.CreatedDate,
            Attachments = c.Attachments.Select(a => new GetFinancialClearanceAttachmentDto
            {
                Id = a.Id, Key = a.Key, FileName = a.FileName,
                Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url,
                AttachmentType = a.AttachmentType
            }).ToList(),
            Activities = c.Activities.Select(a => new GetFinancialClearanceActivityDto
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
            EngineerRequestNotes = c.Activities == null ? new() : c.Activities
                .Where(a => !string.IsNullOrWhiteSpace(a.Comments)
                         || c.Attachments.Any(att => Math.Abs((att.CreatedDate - a.CreatedDate).TotalSeconds) <= 30))
                .OrderBy(a => a.CreatedDate)
                .Select(a => new GetEngineerRequestNotesDto
                {
                    Id          = a.Id,
                    note        = a.Comments,
                    EngineerId  = a.EngineerId,
                    Engineer    = a.Engineer is null ? null : new GetEngineerDto { Id = a.Engineer.Id, nameEn = a.Engineer.nameEn, nameAr = a.Engineer.nameAr },
                    CreatedDate = a.CreatedDate,
                    Attachments = c.Attachments
                        .Where(att => Math.Abs((att.CreatedDate - a.CreatedDate).TotalSeconds) <= 30)
                        .Select(f => new GetAttachmentDto
                        {
                            Id        = f.Id,
                            Key       = f.Key,
                            FileName  = f.FileName,
                            Extension = f.Extension,
                            FileSize  = f.FileSize,
                            Url       = _storageService.GetPreSignedUrl(f.Key) ?? f.Url
                        }).ToList()
                }).ToList()
        };
    }
}

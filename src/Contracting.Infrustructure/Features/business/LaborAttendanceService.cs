using Contracting.Domain.Entities.business;
using Contracting.Domain.Entities.business.enums;
using Contracting.Domain.Entities.master;
using Contracting.Shared.Constants;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Infrustructure.Inteface.Helper;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Shared.BusinessDtos.LaborAttendanceDto;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.Common;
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
    public class LaborAttendanceService : ILaborAttendanceService
    {
        private readonly ApplicationDbContext _db;
        private readonly Storage.AWS3.Services.IStorageService _storageService;
        private readonly INotificationService _notificationService;
        private readonly ILogger<LaborAttendanceService> _logger;
        private readonly IRequestWorkflowEngine _workflow;
        private readonly IStringLocalizer<SharedResources> _localizer;

        public LaborAttendanceService(ApplicationDbContext db, Storage.AWS3.Services.IStorageService storageService, INotificationService notificationService, ILogger<LaborAttendanceService> logger, IRequestWorkflowEngine workflow, IStringLocalizer<SharedResources> localizer)
        {
            _db = db;
            _localizer = localizer;
            _storageService = storageService;
            _notificationService = notificationService;
            _logger = logger;
            _workflow = workflow;
        }

        public async Task<ErrorOr<GetLaborAttendanceRequestDto>> CreateAsync(CreateLaborAttendanceRequestDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            if (string.IsNullOrEmpty(CurrentUser.UserId) || !Guid.TryParse(CurrentUser.UserId, out var currentUserId))
                return Error.Unauthorized("Auth.Unauthorized", "User is not authenticated.");

            var engineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == currentUserId);

            if (dto.Records == null || dto.Records.Count == 0)
                return Error.Validation("LaborAttendance.RecordsRequired", "At least one labor record must be added.");

            var request = new LaborAttendanceRequest
            {
                RequestNumber = await GenerateRequestNumberAsync(),
                ProjectId = dto.ProjectId == Guid.Empty ? null : dto.ProjectId,
                DepartmentId = dto.DepartmentId == Guid.Empty ? null : dto.DepartmentId,
                SiteName = dto.SiteName,
                AttendanceDate = dto.AttendanceDate,
                SupervisorId = engineer?.Id,
                Notes = dto.Notes,
                StatusId = s.New  // Pending → New
            };

            foreach (var rec in dto.Records)
            {
                if (!Enum.TryParse<WorkerAttendanceStatus>(rec.AttendanceStatus, true, out var attendanceStatus))
                    return Error.Validation("LaborAttendance.InvalidStatus", $"Invalid attendance status: {rec.AttendanceStatus}");

                if (rec.DailyRate < 0)
                    return Error.Validation("LaborAttendance.NegativeRate", "Daily rate cannot be negative.");

                if (rec.OvertimeHours < 0)
                    return Error.Validation("LaborAttendance.NegativeOvertime", "Overtime hours cannot be negative.");

                if (attendanceStatus == WorkerAttendanceStatus.Absent && rec.OvertimeHours > 0)
                    return Error.Validation("LaborAttendance.AbsentWithOvertime", $"Worker '{rec.Name}' is absent but has overtime hours.");

                // The column is nvarchar(100); refusing here gives a readable message instead of
                // a truncation error from SQL Server.
                if (rec.ItemCode is { Length: > 100 })
                    return Error.Validation("LaborAttendance.ItemCodeTooLong",
                        $"Item code for worker '{rec.Name}' cannot exceed 100 characters.");

                var totalAmount = CalculateTotalAmount(attendanceStatus, rec.DailyRate, rec.OvertimeHours);

                request.Records.Add(new LaborAttendanceRecord
                {
                    Name = rec.Name,
                    ItemCode = string.IsNullOrWhiteSpace(rec.ItemCode) ? null : rec.ItemCode.Trim(),
                    JobTitle = rec.JobTitle,
                    AttendanceStatus = attendanceStatus,
                    DailyRate = rec.DailyRate,
                    OvertimeHours = rec.OvertimeHours,
                    TotalAmount = totalAmount,
                    Notes = rec.Notes
                });
            }

            var names = request.Records.Where(r => !string.IsNullOrWhiteSpace(r.Name))
                .Select(r => r.Name!.Trim().ToLower()).ToList();
            if (names.Count != names.Distinct().Count())
                return Error.Validation("LaborAttendance.DuplicateRecord", "Duplicate labor records are not allowed on the same request.");

            if (dto.Attachments != null && dto.Attachments.Any())
            {
                var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
                if (uploaded != null)
                    foreach (var f in uploaded)
                        request.Attachments.Add(new LaborAttendanceAttachment
                        {
                            Key = f.Key, FileName = f.FileName, Extension = f.Extension,
                            FileSize = f.FileSize, Url = f.Url
                        });
            }

            request.Activities.Add(new LaborAttendanceActivity
            {
                EngineerId = engineer?.Id,
                ToStatusId = s.New,
                ActionType = "Created"
            });

            // Attach the branch's configured workflow, when there is one. With none configured
            // nothing changes and the sheet follows the original status ladder.
            var firstStage = await _workflow.AttachAsync(request, RequestTypeKeys.LaborAttendance);
            if (firstStage is not null)
            {
                request.Activities.Add(new LaborAttendanceActivity
                {
                    EngineerId   = engineer?.Id,
                    FromStatusId = s.New,
                    ToStatusId   = firstStage.StatusId,
                    ToStageId    = firstStage.Id,
                    ActionType   = WorkflowActivityTypes.WorkflowStarted
                });
            }

            await _db.LaborAttendanceRequests.AddAsync(request);
            await _db.SaveChangesAsync();

            // Notify the team lead of the selected department (or all department members if none).
            try
            {
                var deptId = request.DepartmentId;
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
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceNewTitle),
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceNewBody, request.RequestNumber),
                            request.Id,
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
                                _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceNewTitle),
                                _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceNewBody, request.RequestNumber),
                                request.Id,
                                deptId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "LaborAttendance {RequestId}: failed to send creation notification.", request.Id);
            }

            return await GetByIdAsync(request.Id);
        }

        public async Task<ErrorOr<GetLaborAttendanceRequestDto>> UpdateAsync(UpdateLaborAttendanceRequestDto dto)
        {
            try
            {
                return await UpdateInternalAsync(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "LaborAttendance {RequestId}: unhandled exception in UpdateAsync.", dto.Id);
                return Error.Failure("LaborAttendance.Error", ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async Task<ErrorOr<GetLaborAttendanceRequestDto>> UpdateInternalAsync(UpdateLaborAttendanceRequestDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);

            // Load without tracking — used only for validation; all writes go through
            // ExecuteUpdateAsync / direct DbSet.Add so SaveChangesAsync never needs to
            // UPDATE the request row (eliminates DbUpdateConcurrencyException on hosted SQL).
            var request = await _db.LaborAttendanceRequests
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == dto.Id && !r.IsDeleted);

            if (request is null) return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");
            // Allow editing in New (Draft) state, and in MissingInformation state so the
            // requester can fix/add the missing details before resubmitting.
            if (request.StatusId != s.New && request.StatusId != s.MissingInformation)
                return Error.Validation("LaborAttendance.CannotEdit", "Only new (draft) or missing-information requests can be edited.");

            bool wasInMissingInfo = request.StatusId == s.MissingInformation;

            // A sheet running a configured workflow resumes at the stage that asked for the
            // information, taking that stage's own status — not the generic "New" the non-workflow
            // path uses, which would throw away its place in the workflow. Returns null for
            // anything not inside a workflow, so the old path is untouched.
            var isWorkflowDriven = request.CurrentStageId.HasValue;
            Guid? resumedStatusId = null;
            if (wasInMissingInfo && isWorkflowDriven)
                resumedStatusId = await _workflow.ResumeAfterInfoProvidedAsync(request);

            // Compute final scalar values from the loaded (no-tracking) snapshot + DTO overrides.
            var finalProjectId    = dto.ProjectId.HasValue    ? (dto.ProjectId == Guid.Empty ? null : dto.ProjectId)       : request.ProjectId;
            // While a workflow holds the sheet, the department is the stage's and the edit must not
            // move it — otherwise answering a question drags it out of the reviewing department.
            var finalDepartmentId = isWorkflowDriven
                ? request.DepartmentId
                : dto.DepartmentId.HasValue ? (dto.DepartmentId == Guid.Empty ? null : dto.DepartmentId) : request.DepartmentId;
            var finalSiteName     = dto.SiteName     ?? request.SiteName;
            var finalDate         = dto.AttendanceDate ?? request.AttendanceDate;
            var finalNotes        = dto.Notes         ?? request.Notes;

            bool hasScalarChanges =
                finalProjectId != request.ProjectId || finalDepartmentId != request.DepartmentId ||
                finalSiteName != request.SiteName   || finalDate != request.AttendanceDate ||
                finalNotes != request.Notes;

            // When resubmitting from MissingInformation always run ExecuteUpdate (status must change
            // even if no other scalar field changed); otherwise only run if something actually changed.
            if (hasScalarChanges || wasInMissingInfo)
            {
                await _db.LaborAttendanceRequests
                    .Where(r => r.Id == dto.Id)
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(r => r.ProjectId,      finalProjectId)
                        .SetProperty(r => r.DepartmentId,   finalDepartmentId)
                        .SetProperty(r => r.SiteName,       finalSiteName)
                        .SetProperty(r => r.AttendanceDate, finalDate)
                        .SetProperty(r => r.Notes,          finalNotes)
                        .SetProperty(r => r.StatusId,
                            wasInMissingInfo ? (resumedStatusId ?? s.New) : request.StatusId));
            }

            if (dto.Records != null)
            {
                // Validate all incoming records before touching the database.
                foreach (var rec in dto.Records)
                {
                    if (!Enum.TryParse<WorkerAttendanceStatus>(rec.AttendanceStatus, true, out _))
                        return Error.Validation("LaborAttendance.InvalidStatus", $"Invalid attendance status: {rec.AttendanceStatus}");
                    if (rec.DailyRate < 0)
                        return Error.Validation("LaborAttendance.NegativeRate", "Daily rate cannot be negative.");
                    if (rec.OvertimeHours < 0)
                        return Error.Validation("LaborAttendance.NegativeOvertime", "Overtime hours cannot be negative.");
                    if (Enum.TryParse<WorkerAttendanceStatus>(rec.AttendanceStatus, true, out var ats)
                        && ats == WorkerAttendanceStatus.Absent && rec.OvertimeHours > 0)
                        return Error.Validation("LaborAttendance.AbsentWithOvertime", $"Worker '{rec.Name}' is absent but has overtime hours.");
                    if (rec.ItemCode is { Length: > 100 })
                        return Error.Validation("LaborAttendance.ItemCodeTooLong",
                            $"Item code for worker '{rec.Name}' cannot exceed 100 characters.");
                }

                var names = dto.Records.Where(r => !string.IsNullOrWhiteSpace(r.Name))
                    .Select(r => r.Name!.Trim().ToLower()).ToList();
                if (names.Count != names.Distinct().Count())
                    return Error.Validation("LaborAttendance.DuplicateRecord", "Duplicate labor records are not allowed.");

                // Hard-delete existing records directly — bypasses soft-delete tracking.
                await _db.LaborAttendanceRecords
                    .IgnoreQueryFilters()
                    .Where(r => r.LaborAttendanceRequestId == dto.Id)
                    .ExecuteDeleteAsync();

                foreach (var rec in dto.Records)
                {
                    Enum.TryParse<WorkerAttendanceStatus>(rec.AttendanceStatus, true, out var attendanceStatus);
                    _db.LaborAttendanceRecords.Add(new LaborAttendanceRecord
                    {
                        LaborAttendanceRequestId = dto.Id,
                        Name = rec.Name,
                        ItemCode = string.IsNullOrWhiteSpace(rec.ItemCode) ? null : rec.ItemCode.Trim(),
                        JobTitle = rec.JobTitle,
                        AttendanceStatus = attendanceStatus,
                        DailyRate = rec.DailyRate,
                        OvertimeHours = rec.OvertimeHours,
                        TotalAmount = CalculateTotalAmount(attendanceStatus, rec.DailyRate, rec.OvertimeHours),
                        Notes = rec.Notes
                    });
                }
            }

            if (dto.Attachments != null && dto.Attachments.Any())
            {
                var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
                if (uploaded != null)
                    foreach (var f in uploaded)
                        _db.LaborAttendanceAttachments.Add(new LaborAttendanceAttachment
                        {
                            LaborAttendanceRequestId = dto.Id,
                            Key = f.Key, FileName = f.FileName, Extension = f.Extension,
                            FileSize = f.FileSize, Url = f.Url
                        });
            }

            // When resubmitting from MissingInformation, add an activity record so the
            // audit trail shows the status transition back to New (Pending).
            if (wasInMissingInfo)
            {
                var engineer = await _db.Engineers.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ApplicationUserId == (CurrentUser.Id ?? Guid.Empty));

                if (resumedStatusId.HasValue)
                {
                    // Inside a workflow: log it as the answer to a stage's question, carrying the
                    // stage on both sides because the sheet resumes exactly where it paused.
                    _db.LaborAttendanceActivities.Add(new LaborAttendanceActivity
                    {
                        LaborAttendanceRequestId = dto.Id,
                        EngineerId               = engineer?.Id,
                        FromStatusId             = s.MissingInformation,
                        ToStatusId               = resumedStatusId.Value,
                        FromStageId              = request.CurrentStageId,
                        ToStageId                = request.CurrentStageId,
                        ActionType               = WorkflowActivityTypes.InfoProvided,
                        Comments                 = "The requester supplied the missing information."
                    });
                }
                else
                {
                    _db.LaborAttendanceActivities.Add(new LaborAttendanceActivity
                    {
                        LaborAttendanceRequestId = dto.Id,
                        EngineerId               = engineer?.Id,
                        FromStatusId             = s.MissingInformation,
                        ToStatusId               = s.New,
                        ActionType               = "Resubmit"
                    });
                }
            }

            // SaveChangesAsync persists: new records / attachments (Added) + resubmit activity (Added).
            // No tracked Modified request entity → no UPDATE row-count check → no concurrency exception.
            if (dto.Records != null || (dto.Attachments != null && dto.Attachments.Any()) || wasInMissingInfo)
                await _db.SaveChangesAsync();

            // Notify the team lead that the site engineer answered the missing-information
            // request, so it doesn't sit unnoticed back in the New/Pending queue.
            if (wasInMissingInfo)
                await NotifyTeamLeadOfResubmitAsync(dto.Id, request.RequestNumber, finalDepartmentId);

            return await GetByIdAsync(dto.Id);
        }

        private async Task NotifyTeamLeadOfResubmitAsync(Guid requestId, string? requestNumber, Guid? departmentId)
        {
            try
            {
                if (!departmentId.HasValue) return;

                var teamLeadUserId = await _db.EngineerDepartments
                    .Where(ed => ed.DepartmentId == departmentId.Value
                              && ed.Role != null
                              && ed.Role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer)
                    .Select(ed => ed.Engineer!.ApplicationUserId)
                    .FirstOrDefaultAsync();

                if (teamLeadUserId == Guid.Empty)
                {
                    teamLeadUserId = await (from eng in _db.Engineers
                                            join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                                            join role in _db.Roles on userRole.RoleId equals role.Id
                                            where eng.DepartmentId == departmentId.Value
                                                  && role.Name == Contracting.Shared.Constants.RoleNames.Teamleadengineer
                                            select eng.ApplicationUserId)
                                       .FirstOrDefaultAsync();
                }

                if (teamLeadUserId != Guid.Empty)
                {
                    await _notificationService.SendNotificationToUserAsync(
                        teamLeadUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceUpdatedTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceUpdatedBody, requestNumber),
                        requestId,
                        departmentId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "LaborAttendance {RequestId}: failed to send resubmit notification to team lead.", requestId);
            }
        }

        public async Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var request = await _db.LaborAttendanceRequests.FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);
            if (request is null) return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");
            // Only allow deleting when Pending (New)
            if (request.StatusId != s.New)
                return Error.Validation("LaborAttendance.CannotDelete", "Only Pending requests can be deleted.");

            request.MarkAsDeleted(CurrentUser.Id ?? Guid.Empty);
            await _db.SaveChangesAsync();
            return GenericResponse.SuccessResult("Deleted successfully.");
        }

        public Task<ErrorOr<GetLaborAttendanceRequestDto>> GetByIdAsync(Guid id)
            => GetByIdCoreAsync(id, applyVisibility: true);

        // Used by the anonymous printable-report endpoint: the visibility filter
        // reads CurrentUser and would return an empty set for anonymous callers.
        // Access control for this path is the unguessable request GUID.
        public Task<ErrorOr<GetLaborAttendanceRequestDto>> GetByIdForPublicReportAsync(Guid id)
            => GetByIdCoreAsync(id, applyVisibility: false);

        private async Task<ErrorOr<GetLaborAttendanceRequestDto>> GetByIdCoreAsync(Guid id, bool applyVisibility)
        {
            var query = _db.LaborAttendanceRequests
                .Include(r => r.Project)
                .Include(r => r.Department)
                .Include(r => r.Supervisor)
                .Include(r => r.AssignedTo)
                .Include(r => r.Status)
                .Include(r => r.Records)
                .Include(r => r.Attachments)
                .Include(r => r.Activities).ThenInclude(a => a.Engineer)
                .Include(r => r.Activities).ThenInclude(a => a.FromStatus)
                .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
                .Where(r => r.Id == id && !r.IsDeleted)
                .AsNoTracking();

            if (applyVisibility)
                query = await ApplyLaborAttendanceVisibilityAsync(query);
            var request = await query.FirstOrDefaultAsync();

            if (request is null) return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");
            return MapToDto(request);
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

        // When a department has no team lead, there is nobody to run the "assign" step, so a request can
        // sit in New/Pending forever. Lets any engineer belonging to that department claim + act on it
        // directly (validate/reject) in one step, instead of requiring assign first.
        private async Task<bool> CanAutoClaimNoTeamLeadRequestAsync(Guid? departmentId, Guid engineerId)
        {
            if (!departmentId.HasValue) return false;

            if (await DepartmentHasTeamLeadAsync(departmentId.Value)) return false;

            return await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == engineerId && ed.DepartmentId == departmentId.Value)
                || await _db.Engineers.AnyAsync(e => e.Id == engineerId && e.DepartmentId == departmentId.Value);
        }

        // Applies the "department without a team lead → visible to the whole department until claimed"
        // rule to a labor-attendance query. Admins and department team leads see everything in their
        // scope; other engineers only see unassigned requests in team-lead-less departments they belong
        // to, plus anything already assigned to or supervised by them. Mirrors
        // EngineerRequestService.ApplyEngineerRequestVisibilityAsync.
        /// <summary>
        /// Where this sheet sits in its workflow, and what the caller may do about it — the same
        /// contract as the engineer-request endpoint of the same name, so one client screen serves
        /// both. <c>hasWorkflow = false</c> means no workflow is configured for this request type,
        /// and the client keeps its existing status-based UI.
        /// </summary>
        public async Task<ErrorOr<RequestWorkflowStateDto>> GetWorkflowStateAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var query = _db.LaborAttendanceRequests
                .Include(r => r.Activities).ThenInclude(a => a.Engineer)
                .Where(r => r.Id == id && !r.IsDeleted)
                .AsSplitQuery();

            query = await ApplyLaborAttendanceVisibilityAsync(query);
            var request = await query.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

            if (request is null)
                return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");

            var history = (request.Activities ?? new List<LaborAttendanceActivity>())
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

        // ---------------- COST CONTROL / FINANCE LINE REVIEW ----------------

        /// <summary>
        /// What the review screen needs per worker row, and the current review state. Read-only,
        /// so it is scoped by the ordinary visibility rules rather than by who may adjust — the
        /// same way the engineer-request review context behaves.
        /// </summary>
        public async Task<ErrorOr<LineItemReviewSummaryDto>> GetLineItemReviewContextAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var query = _db.LaborAttendanceRequests
                .Include(r => r.Records).ThenInclude(i => i.AdjustedBy)
                .Where(r => r.Id == id && !r.IsDeleted)
                .AsSplitQuery();

            query = await ApplyLaborAttendanceVisibilityAsync(query);
            var request = await query.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

            if (request is null)
                return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");

            return BuildLineReviewSummary(request.Records);
        }

        /// <summary>
        /// Applies a reviewer's decisions: cut a claimed amount, or strike a worker row off with a
        /// reason. The claimed amount is never overwritten and no row is ever deleted, so the
        /// original sheet stays auditable and the supervisor can see what was cut and why.
        ///
        /// The item code a row is charged to can be corrected here too, by the reviewing stage and
        /// by the department holding the finished sheet. The submitted code is kept beside the new
        /// one, as with the amount. It is a classification, not a cut, so it neither locks the row
        /// to whoever changed it nor is blocked by somebody else having cut the amount.
        /// </summary>
        public async Task<ErrorOr<LineItemReviewSummaryDto>> ReviewLineItemsAsync(
            Guid id, ReviewLineItemsDto dto, CancellationToken cancellationToken = default)
        {
            var request = await _db.LaborAttendanceRequests
                .Include(r => r.Records)
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted, cancellationToken);

            if (request is null)
                return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");

            var permitResult = await _workflow.EnsureCanAdjustItemsAsync(request, cancellationToken);
            if (permitResult.IsError) return permitResult.Errors;
            var permit = permitResult.Value;

            if (dto.Items is null || dto.Items.Count == 0)
                return Error.Validation("Review.NoItems", "No item adjustments were supplied.");

            // "Whoever cut it, fixes it" — the holding department correcting a finished sheet may
            // only touch records it adjusted itself or that nobody touched. A record a review stage
            // cut needs a reopen, not a quiet overwrite. Correcting only the item code overwrites
            // no decision, so those rows are not held to it.
            if (permit.IsDepartmentCorrection)
            {
                var adjusters = (request.Records ?? new List<LaborAttendanceRecord>())
                    .Where(i => i.AdjustedById.HasValue
                             && dto.Items.Any(d => d.ItemId == i.Id && !IsItemCodeEditOnly(i, d, permit)))
                    .ToDictionary(i => i.Id, i => i.AdjustedById!.Value);

                var blocked = await _workflow.FindAdjustmentsOutsideDepartmentAsync(
                    adjusters, permit.DepartmentId, cancellationToken);

                if (blocked.Count > 0)
                    return Error.Validation("Review.AdjustedByAnotherDepartment",
                        $"{blocked.Count} of the record(s) sent were adjusted by a review stage, not by this department. "
                        + "Reopen the sheet to change those, or leave them out of this edit.");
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

                var record = request.Records?.FirstOrDefault(i => i.Id == decision.ItemId);
                if (record is null) { unresolved.Add(decision.ItemId); continue; }

                // Decided before the code is written below, because it compares against it.
                var itemCodeEditOnly = IsItemCodeEditOnly(record, decision, permit);

                if (ChangesItemCode(record, decision))
                {
                    var newCode = NormalizeItemCode(decision.ItemCode);
                    if (newCode is { Length: > 100 })
                        return Error.Validation("LaborAttendance.ItemCodeTooLong",
                            $"Item code for worker '{record.Name}' cannot exceed 100 characters.");

                    codeChanges.Add($"{record.Name}: {record.EffectiveItemCode ?? "—"} → {newCode ?? "—"}");

                    // Back to what was submitted means there is no correction left to record.
                    record.ApprovedItemCode = newCode == NormalizeItemCode(record.ItemCode)
                        ? null
                        : newCode ?? string.Empty;
                }

                // AdjustedBy says who decided the amount, and locks the row to them. Leaving it
                // alone is what keeps the row editable by both the stage and the department.
                if (itemCodeEditOnly) continue;

                if (decision.ApprovedAmount.HasValue)
                {
                    if (decision.ApprovedAmount.Value < 0)
                        return Error.Validation("Review.NegativeAmount",
                            "An approved amount cannot be negative.");

                    // A review exists to cut a claim down to what is approved, not to inflate it.
                    if (decision.ApprovedAmount.Value > record.TotalAmount)
                        return Error.Validation("Review.AboveRequested",
                            $"Approved amount ({decision.ApprovedAmount}) cannot exceed the claimed amount ({record.TotalAmount}).");

                    record.ApprovedAmount = decision.ApprovedAmount.Value;
                }

                record.IsExcluded = decision.IsExcluded;
                record.ExclusionReason = decision.IsExcluded ? decision.ExclusionReason : null;
                record.AdjustedById = engineerId;
                record.AdjustedAt = now;
                adjusted++;
                if (decision.IsExcluded) excludedCount++;
            }

            if (unresolved.Count > 0)
                return Error.NotFound("Review.ItemNotFound",
                    $"Item(s) {string.Join(", ", unresolved)} are not on this sheet.");

            // Every row came back exactly as it was: nothing to save, nothing worth a timeline entry.
            if (adjusted == 0 && codeChanges.Count == 0)
                return await GetLineItemReviewContextAsync(id, cancellationToken);

            var tally = $"{adjusted} item(s) reviewed, {excludedCount} excluded"
                      + (codeChanges.Count > 0
                            ? $", {codeChanges.Count} item code(s) changed: {string.Join("; ", codeChanges)}"
                            : string.Empty)
                      + ".";

            _db.LaborAttendanceActivities.Add(new LaborAttendanceActivity
            {
                LaborAttendanceRequestId = request.Id,
                EngineerId               = engineerId,
                FromStatusId             = request.StatusId,
                ToStatusId               = request.StatusId ?? Guid.Empty,
                FromStageId              = permit.Stage?.Id,
                ToStageId                = permit.Stage?.Id,
                ActionType               = permit.IsDepartmentCorrection
                    ? WorkflowActivityTypes.ItemsCorrectedByDepartment
                    : WorkflowActivityTypes.ItemsAdjusted,
                Comments                 = string.IsNullOrWhiteSpace(dto.Comments)
                    ? tally
                    : $"{dto.Comments} ({tally})"
            });

            await _db.SaveChangesAsync(cancellationToken);

            return await GetLineItemReviewContextAsync(id, cancellationToken);
        }

        private static string? NormalizeItemCode(string? code)
            => string.IsNullOrWhiteSpace(code) ? null : code.Trim();

        /// <summary>A null code means "not sent", so it never counts as a change; blank clears.</summary>
        private static bool ChangesItemCode(LaborAttendanceRecord record, ReviewLineItemDto decision)
            => decision.ItemCode is not null
            && NormalizeItemCode(decision.ItemCode) != NormalizeItemCode(record.EffectiveItemCode);

        /// <summary>
        /// Does this line leave the amount decision exactly as it stands and only concern the item
        /// code? For a stage the code must really change: a row sent back untouched is the reviewer
        /// confirming the amount, which is still recorded against them. For a department correction
        /// an unchanged code counts too, so a client that posts every row of the sheet is not
        /// refused over — and does not take ownership of — rows it did not edit.
        /// </summary>
        private static bool IsItemCodeEditOnly(
            LaborAttendanceRecord record, ReviewLineItemDto decision, ItemAdjustmentPermit permit)
        {
            if (decision.ItemCode is null) return false;

            var leavesAmountAlone =
                (decision.ApprovedAmount is null || decision.ApprovedAmount == record.ApprovedAmount)
                && decision.IsExcluded == record.IsExcluded
                && (!decision.IsExcluded || decision.ExclusionReason == record.ExclusionReason);

            return leavesAmountAlone
                && (permit.IsDepartmentCorrection || ChangesItemCode(record, decision));
        }

        private static LineItemReviewSummaryDto BuildLineReviewSummary(
            ICollection<LaborAttendanceRecord>? records)
        {
            var rows = (records ?? new List<LaborAttendanceRecord>())
                .Select(i => new LineItemReviewContextDto
                {
                    ItemId          = i.Id,
                    AmountKind      = "Amount",
                    Code            = i.EffectiveItemCode,
                    SubmittedCode   = i.ItemCode,
                    Name            = i.Name,
                    Unit            = i.JobTitle,
                    Notes           = i.Notes,
                    RequestedAmount = i.TotalAmount,
                    ApprovedAmount  = i.ApprovedAmount,
                    IsExcluded      = i.IsExcluded,
                    ExclusionReason = i.ExclusionReason,
                    AdjustedByName  = i.AdjustedBy == null
                        ? null : $"{i.AdjustedBy.nameEn} / {i.AdjustedBy.nameAr}",
                    AdjustedAt      = i.AdjustedAt,
                    EffectiveAmount = i.EffectiveAmount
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

        private async Task<IQueryable<LaborAttendanceRequest>> ApplyLaborAttendanceVisibilityAsync(
            IQueryable<LaborAttendanceRequest> query)
        {
            var roles = CurrentUser.Roles;
            var isAdmin = roles.Any(r => r.Equals(Contracting.Shared.Constants.RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                      || r.Equals(Contracting.Shared.Constants.RoleNames.Admin, StringComparison.OrdinalIgnoreCase));
            if (isAdmin) return query;

            if (!Guid.TryParse(CurrentUser.UserId, out var currentUserId))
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
                    || r.SupervisorId == engineer.Id);
            }

            var allEngineerDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id)
                .Select(ed => ed.DepartmentId)
                .ToListAsync();

            if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
                allEngineerDeptIds.Add(engineer.DepartmentId.Value);

            if (!allEngineerDeptIds.Any())
                return query.Where(r => r.SupervisorId == engineer.Id || r.AssignedToId == engineer.Id);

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
                || r.SupervisorId == engineer.Id);
        }

        public async Task<PaginatedList<GetLaborAttendanceRequestDto>> GetAllAsync(LaborAttendanceFilterDto filter)
        {
            try
            {
                var query = _db.LaborAttendanceRequests
                    .Include(r => r.Project)
                    .Include(r => r.Department)
                    .Include(r => r.Supervisor)
                    .Include(r => r.AssignedTo)
                    .Include(r => r.Status)
                    .Include(r => r.Records)
                    .Include(r => r.Attachments)
                    .Include(r => r.Activities).ThenInclude(a => a.Engineer)
                    .Include(r => r.Activities).ThenInclude(a => a.FromStatus)
                    .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
                    .Where(r => !r.IsDeleted)
                    .AsNoTracking();

                query = await ApplyLaborAttendanceVisibilityAsync(query);

                // Resolve the status filter. Callers may pass either an explicit
                // StatusId (Guid) or a status name/code via ?status=... (e.g. "Rejected").
                // The latter was previously unbound, so the filter was silently ignored
                // and records of every status (e.g. Completed) were returned.
                var statusId = filter.StatusId;
                if (!statusId.HasValue && !string.IsNullOrWhiteSpace(filter.Status))
                {
                    var normalized = filter.Status.Trim().ToUpper();
                    statusId = await _db.Statuses
                        .AsNoTracking()
                        .Where(st => (st.Code != null && st.Code.ToUpper() == normalized)
                                     || (st.nameEn != null && st.nameEn.ToUpper() == normalized)
                                     || (st.nameAr != null && st.nameAr.ToUpper() == normalized))
                        .Select(st => (Guid?)st.Id)
                        .FirstOrDefaultAsync();

                    // Unknown status value: return an empty page rather than silently
                    // ignoring the filter and leaking records of other statuses.
                    if (!statusId.HasValue)
                        return new PaginatedList<GetLaborAttendanceRequestDto>(
                            new List<GetLaborAttendanceRequestDto>(), 0, filter.PageIndex, filter.PageSize);
                }

                if (statusId.HasValue)
                    query = query.Where(r => r.StatusId == statusId);

                if (filter.ProjectId.HasValue) query = query.Where(r => r.ProjectId == filter.ProjectId);
                if (filter.SupervisorId.HasValue) query = query.Where(r => r.SupervisorId == filter.SupervisorId);
                if (filter.FromDate.HasValue) query = query.Where(r => r.AttendanceDate >= filter.FromDate);
                if (filter.ToDate.HasValue) query = query.Where(r => r.AttendanceDate <= filter.ToDate);
                if (!string.IsNullOrWhiteSpace(filter.Search))
                    query = query.Where(r => r.RequestNumber!.Contains(filter.Search) || r.SiteName!.Contains(filter.Search));

                var totalCount = await query.CountAsync();
                var items = await query
                    .OrderByDescending(r => r.CreatedDate)
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToListAsync();

                return new PaginatedList<GetLaborAttendanceRequestDto>(
                    items.Select(MapToDto).ToList(),
                    totalCount, filter.PageIndex, filter.PageSize);
            }
            catch (Exception)
            {
                return new PaginatedList<GetLaborAttendanceRequestDto>(
                    new List<GetLaborAttendanceRequestDto>(), 0, filter.PageIndex, filter.PageSize);
            }
        }

        public async Task<ErrorOr<GetLaborAttendanceRequestDto>> TakeActionAsync(Guid id, LaborAttendanceActionDto dto)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            var request = await _db.LaborAttendanceRequests
                .Include(r => r.Records)
                .Include(r => r.Supervisor)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

            if (request is null) return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");

            if (string.IsNullOrEmpty(CurrentUser.UserId) || !Guid.TryParse(CurrentUser.UserId, out var currentUserId))
                return Error.Unauthorized("Auth.Unauthorized", "User is not authenticated.");

            var engineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == currentUserId);

            Domain.Entities.master.Engineer? assignedEngineer = null;
            var fromStatusId = request.StatusId;
            Guid toStatusId;

            // Sheets running a configured stage workflow go through the engine instead of the
            // hard-coded ladder below: the stage decides the status and the owning department.
            //
            // Reopen is the exception to "must be at a stage": it is how a FINISHED request is put
            // back onto a review stage, so having no current stage is its precondition. The engine
            // rejects it when the request is still at one.
            if (WorkflowActions.IsWorkflowAction(dto.ActionType)
                && (request.CurrentStageId.HasValue
                    || (request.WorkflowId.HasValue && WorkflowActions.Is(dto.ActionType, WorkflowActions.Reopen))))
                return await TakeWorkflowActionAsync(id, engineer, dto);

            switch (dto.ActionType.ToLower())
            {
                case "assign":
                    // Pending (New) → Assigned (InProgress)
                    if (request.StatusId != s.New)
                        return Error.Validation("LaborAttendance.InvalidAction", "Only Pending requests can be assigned.");
                    if (!dto.AssignedToId.HasValue || dto.AssignedToId == Guid.Empty)
                        return Error.Validation("LaborAttendance.AssignedToRequired", "AssignedToId is required for assign action.");

                    if (request.DepartmentId.HasValue && engineer != null)
                    {
                        var departmentId = request.DepartmentId.Value;
                        var isManager = await IsEngineerTeamLeadOfDepartmentAsync(engineer.Id, departmentId);

                        if (!isManager)
                        {
                            var departmentHasTeamLead = await DepartmentHasTeamLeadAsync(departmentId);
                            if (departmentHasTeamLead)
                                return Error.Unauthorized("LaborAttendance.Unauthorized", "Only the department team lead can assign this request.");

                            var isEngineerInDepartment = await _db.EngineerDepartments
                                .AnyAsync(ed => ed.EngineerId == engineer.Id && ed.DepartmentId == departmentId)
                                || engineer.DepartmentId == departmentId;
                            if (!isEngineerInDepartment)
                                return Error.Unauthorized("LaborAttendance.Unauthorized", "You are not authorized to assign this request.");

                            // No team lead in this department: a normal engineer may only claim the request for themselves.
                            if (dto.AssignedToId.Value != engineer.Id)
                                return Error.Unauthorized("LaborAttendance.Unauthorized", "This department has no team lead — you can only assign this request to yourself.");
                        }
                    }

                    assignedEngineer = await _db.Engineers.AsNoTracking()
                        .FirstOrDefaultAsync(e => e.Id == dto.AssignedToId.Value);
                    if (assignedEngineer is null)
                        return Error.NotFound("LaborAttendance.EngineerNotFound", "Assigned engineer not found.");

                    toStatusId = s.InProgress;
                    break;
                case "validate":
                    // Assigned (InProgress) → Validated (Completed)
                    if (request.StatusId != s.InProgress)
                    {
                        // No team lead in the department: the request may still be sitting in
                        // New/Pending because there was never anyone to run the "assign" step.
                        // Let a department engineer claim + validate it in one action.
                        if (request.StatusId == s.New && engineer != null
                            && await CanAutoClaimNoTeamLeadRequestAsync(request.DepartmentId, engineer.Id))
                            assignedEngineer = engineer;
                        else
                            return Error.Validation("LaborAttendance.InvalidAction", "Only Assigned requests can be validated.");
                    }
                    toStatusId = s.Completed;
                    break;
                case "reject":
                    // Assigned (InProgress) → Rejected
                    if (request.StatusId != s.InProgress)
                    {
                        // Same no-team-lead direct-action allowance as "validate" above.
                        if (request.StatusId == s.New && engineer != null
                            && await CanAutoClaimNoTeamLeadRequestAsync(request.DepartmentId, engineer.Id))
                            assignedEngineer = engineer;
                        else
                            return Error.Validation("LaborAttendance.InvalidAction", "Only Assigned requests can be rejected.");
                    }
                    toStatusId = s.Rejected;
                    break;
                case "missing_info":
                case "missinginfo":
                    toStatusId = s.MissingInformation;
                    break;
                case "hold":
                case "on_hold":
                    if (!s.Hold.HasValue)
                        return Error.Validation("LaborAttendance.HoldNotConfigured", "The 'On Hold' status is not configured.");
                    if (request.StatusId == s.Completed || request.StatusId == s.Rejected)
                        return Error.Validation("LaborAttendance.InvalidAction", "Cannot put a completed or rejected request on hold.");
                    if (request.StatusId == s.Hold.Value)
                        return Error.Validation("LaborAttendance.AlreadyOnHold", "This request is already on hold.");
                    toStatusId = s.Hold.Value;
                    break;
                case "resume":
                    if (!s.Hold.HasValue || request.StatusId != s.Hold.Value)
                        return Error.Validation("LaborAttendance.InvalidAction", "Only on-hold requests can be resumed.");
                    toStatusId = s.InProgress;
                    break;
                default:
                    return Error.Validation("LaborAttendance.UnknownAction", $"Unknown action: {dto.ActionType}");
            }

            if (assignedEngineer is not null)
            {
                await _db.LaborAttendanceRequests
                    .Where(r => r.Id == id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.StatusId, toStatusId)
                        .SetProperty(r => r.AssignedToId, assignedEngineer.Id));
            }
            else
            {
                await _db.LaborAttendanceRequests
                    .Where(r => r.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.StatusId, toStatusId));
            }

            await _db.LaborAttendanceActivities.AddAsync(new LaborAttendanceActivity
            {
                LaborAttendanceRequestId = id,
                EngineerId = engineer?.Id,
                FromStatusId = fromStatusId,
                ToStatusId = toStatusId,
                ActionType = dto.ActionType,
                Comments = dto.Comments
            });
            await _db.SaveChangesAsync();

            var supervisorUserId = request.Supervisor?.ApplicationUserId;
            switch (dto.ActionType.ToLower())
            {
                case "assign":
                    await _notificationService.SendNotificationToUserAsync(
                        assignedEngineer!.ApplicationUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceAssignedTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceAssignedBody, request.RequestNumber),
                        id);
                    break;
                case "validate":
                    if (supervisorUserId.HasValue)
                        await _notificationService.SendNotificationToUserAsync(
                            supervisorUserId.Value,
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceValidatedTitle),
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceValidatedBody, request.RequestNumber),
                            id);

                    try
                    {
                        // Fan-out: notify all engineers in departments with NotifyAfterLaborApprove in this branch.
                        // IgnoreQueryFilters on the branch lookups so a soft-deleted project/department
                        // doesn't silently block branch resolution.
                        Guid? branchId = null;
                        if (request.ProjectId.HasValue)
                            branchId = await _db.Projects
                                .IgnoreQueryFilters()
                                .Where(p => p.Id == request.ProjectId.Value)
                                .Select(p => (Guid?)p.BranchId)
                                .FirstOrDefaultAsync();
                        if (!branchId.HasValue && request.DepartmentId.HasValue)
                            branchId = await _db.Departmentes
                                .IgnoreQueryFilters()
                                .Where(d => d.Id == request.DepartmentId.Value)
                                .Select(d => (Guid?)d.BranchId)
                                .FirstOrDefaultAsync();

                        if (!branchId.HasValue)
                        {
                            _logger.LogWarning(
                                "LaborAttendance {RequestId}: cannot resolve branch for fan-out (ProjectId={ProjectId}, DepartmentId={DeptId}). No department notifications will be sent.",
                                id, request.ProjectId, request.DepartmentId);
                        }
                        else
                        {
                            var notifyDeptIds = await _db.Departmentes
                                .Where(d => d.BranchId == branchId.Value && d.NotifyAfterLaborApprove && !d.IsDeleted)
                                .Select(d => d.Id)
                                .ToListAsync();

                            foreach (var deptId in notifyDeptIds)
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
                                        _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceReadyTitle),
                                        _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceReadyBody, request.RequestNumber),
                                        id, deptId, null, "LaborAttendance");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "LaborAttendance {RequestId}: fan-out notification failed after validate action.",
                            id);
                    }
                    break;
                case "reject":
                    if (supervisorUserId.HasValue)
                        await _notificationService.SendNotificationToUserAsync(
                            supervisorUserId.Value,
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceRejectedTitle),
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceRejectedBody, request.RequestNumber, dto.Comments),
                            id);
                    break;
                case "missing_info":
                case "missinginfo":
                    // Notify the site engineer who submitted the request (the supervisor).
                    if (supervisorUserId.HasValue)
                        await _notificationService.SendNotificationToUserAsync(
                            supervisorUserId.Value,
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceMissingInfoTitle),
                            _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceMissingInfoBody, request.RequestNumber, dto.Comments),
                            id);
                    break;
            }

            // Read back WITHOUT the visibility filter: the change is already committed, and it can
            // put the request out of the actor's own view (a stage advance moves it to the next
            // department; assigning it to someone else hides it from a member of a lead-less
            // department). Filtering here turned a successful action into "404 not found".
            return await GetByIdCoreAsync(id, applyVisibility: false);
        }

        public async Task<ErrorOr<GetLaborAttendanceRequestDto>> ReassignAsync(Guid id, ReassignLaborAttendanceDto dto)
        {
            var request = await _db.LaborAttendanceRequests
                .Include(r => r.Supervisor)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

            if (request is null)
                return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");

            if (string.IsNullOrEmpty(CurrentUser.UserId) || !Guid.TryParse(CurrentUser.UserId, out var currentUserId))
                return Error.Unauthorized("Auth.Unauthorized", "User is not authenticated.");

            if (dto.AssignedToId == Guid.Empty)
                return Error.Validation("LaborAttendance.AssignedToRequired", "AssignedToId is required.");

            var newAssignee = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == dto.AssignedToId);
            if (newAssignee is null)
                return Error.NotFound("LaborAttendance.EngineerNotFound", "Assigned engineer not found.");

            if (request.AssignedToId == dto.AssignedToId)
                return Error.Validation("LaborAttendance.AlreadyAssigned", "The request is already assigned to this engineer.");

            var actingEngineer = await _db.Engineers.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ApplicationUserId == currentUserId);

            // A workflow stage advance deliberately clears the assignee, so a sheet arriving in a
            // department is unassigned and the receiving lead has to hand it to someone. This
            // therefore covers the first assignment as well as a later reassignment — refusing the
            // unassigned case left workflow-driven sheets with no way to be distributed.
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
                        return Error.Forbidden("LaborAttendance.TeamLeadOnly",
                            "Only the department team lead or the current assignee can reassign this request.");
                }
                else if (isCurrentlyAssigned)
                {
                    // No team lead: only the person holding it may hand it on.
                    if (!isCurrentAssignee)
                        return Error.Forbidden("LaborAttendance.AssigneeOnly",
                            "This request is assigned to another engineer, and the department has no team lead who could reassign it.");
                }
                else
                {
                    // No team lead and unassigned: any member of the department may take it on.
                    var isMember = await _db.EngineerDepartments
                            .AnyAsync(ed => ed.EngineerId == actingEngineer.Id && ed.DepartmentId == departmentId)
                        || await _db.Engineers
                            .AnyAsync(e => e.Id == actingEngineer.Id && e.DepartmentId == departmentId);

                    if (!isMember)
                        return Error.Forbidden("LaborAttendance.NotInDepartment",
                            "This request is with another department, so it cannot be assigned from here.");
                }

                // The assignee has to belong to the department that currently holds the sheet, or
                // it disappears into a department that does not own it and nobody there can act.
                var assigneeInDepartment = await _db.EngineerDepartments
                        .AnyAsync(ed => ed.EngineerId == dto.AssignedToId && ed.DepartmentId == departmentId)
                    || newAssignee.DepartmentId == departmentId;

                if (!assigneeInDepartment)
                    return Error.Validation("LaborAttendance.AssigneeNotInDepartment",
                        $"{newAssignee.nameEn} is not a member of the department that holds this request.");
            }

            // Reassign only changes the assignee; the status is kept as-is.
            await _db.LaborAttendanceRequests
                .Where(r => r.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.AssignedToId, dto.AssignedToId));

            var currentStatusId = request.StatusId ?? Guid.Empty;
            await _db.LaborAttendanceActivities.AddAsync(new LaborAttendanceActivity
            {
                LaborAttendanceRequestId = id,
                EngineerId = actingEngineer?.Id,
                FromStatusId = currentStatusId,
                ToStatusId = currentStatusId,
                ActionType = "reassign",
                Comments = dto.Comments
            });
            await _db.SaveChangesAsync();

            await _notificationService.SendNotificationToUserAsync(
                newAssignee.ApplicationUserId,
                _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceReassignedTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationLaborAttendanceReassignedBody, request.RequestNumber),
                id);

            // Read back WITHOUT the visibility filter: the change is already committed, and it can
            // put the request out of the actor's own view (a stage advance moves it to the next
            // department; assigning it to someone else hides it from a member of a lead-less
            // department). Filtering here turned a successful action into "404 not found".
            return await GetByIdCoreAsync(id, applyVisibility: false);
        }

        private static decimal CalculateTotalAmount(WorkerAttendanceStatus status, decimal dailyRate, decimal overtimeHours)
        {
            return status switch
            {
                WorkerAttendanceStatus.Present => dailyRate,
                WorkerAttendanceStatus.HalfDay => dailyRate * 0.5m,
                WorkerAttendanceStatus.Overtime => dailyRate + (overtimeHours * (dailyRate / 8m)),
                WorkerAttendanceStatus.Absent => 0m,
                _ => 0m
            };
        }

        private async Task<string> GenerateRequestNumberAsync()
        {
            var year = DateTime.UtcNow.Year;
            var count = await _db.LaborAttendanceRequests.CountAsync(r => r.CreatedDate.Year == year);
            return $"LAB-{year}-{(count + 1):D5}";
        }

        /// <summary>
        /// Approve / return / reject one stage of a configured workflow. The engine owns the rules
        /// and the authorization; this applies the transition and logs it in this type's own
        /// activity table.
        /// </summary>
        private async Task<ErrorOr<GetLaborAttendanceRequestDto>> TakeWorkflowActionAsync(
            Guid id,
            Domain.Entities.master.Engineer? engineer,
            LaborAttendanceActionDto dto)
        {
            // The caller loaded the request AsNoTracking for the read path; the workflow path
            // mutates it, so re-load it tracked.
            var request = await _db.LaborAttendanceRequests
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

            if (request is null)
                return Error.NotFound("LaborAttendance.NotFound", "Labor attendance request not found.");

            var prepared = await _workflow.PrepareTransitionAsync(
                request, dto.ActionType, dto.ToStageId, dto.Comments);

            if (prepared.IsError) return prepared.Errors;

            var transition = prepared.Value;
            _workflow.Apply(request, transition);

            // The sheet moved department, so the previous stage's assignee is no longer the right
            // owner — it lands in the new department's queue unassigned.
            if (transition.ToDepartmentId != transition.FromDepartmentId)
            {
                request.AssignedToId = null;
            }
            else if (!request.AssignedToId.HasValue || request.AssignedToId.Value == Guid.Empty)
            {
                // A department with no team lead has nobody to distribute work, so its stage shows
                // to every member and whoever acts first takes it — the same claim-by-acting rule
                // the non-workflow path applies, so a lead-less department is not a dead end.
                var stageDepartmentId = transition.ToDepartmentId ?? transition.FromDepartmentId;
                if (stageDepartmentId.HasValue && engineer is not null
                    && !await DepartmentHasTeamLeadAsync(stageDepartmentId.Value))
                {
                    request.AssignedToId = engineer.Id;
                }
            }

            _db.LaborAttendanceActivities.Add(new LaborAttendanceActivity
            {
                LaborAttendanceRequestId = request.Id,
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
                _db.LaborAttendanceActivities.Add(new LaborAttendanceActivity
                {
                    LaborAttendanceRequestId = request.Id,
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

            // Read back WITHOUT the visibility filter: the change is already committed, and it can
            // put the request out of the actor's own view (a stage advance moves it to the next
            // department; assigning it to someone else hides it from a member of a lead-less
            // department). Filtering here turned a successful action into "404 not found".
            return await GetByIdCoreAsync(request.Id, applyVisibility: false);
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

        private GetLaborAttendanceRequestDto MapToDto(LaborAttendanceRequest r) => new()
        {
            Id = r.Id,
            RequestNumber = r.RequestNumber,
            ProjectId = r.ProjectId,
            Project = r.Project is null ? null : new GetProjectDto { Id = r.Project.Id, nameEn = r.Project.nameEn, nameAr = r.Project.nameAr },
            DepartmentId = r.DepartmentId,
            Department = r.Department is null ? null : new GetDepartmentDto { Id = r.Department.Id, nameEn = r.Department.nameEn, nameAr = r.Department.nameAr },
            SiteName = r.SiteName,
            AttendanceDate = r.AttendanceDate,
            SupervisorId = r.SupervisorId,
            Supervisor = r.Supervisor is null ? null : new GetEngineerDto { Id = r.Supervisor.Id, nameEn = r.Supervisor.nameEn, nameAr = r.Supervisor.nameAr },
            AssignedToId = r.AssignedToId,
            AssignedTo = r.AssignedTo is null ? null : new GetEngineerDto { Id = r.AssignedTo.Id, nameEn = r.AssignedTo.nameEn, nameAr = r.AssignedTo.nameAr },
            Notes = r.Notes,
            StatusId = r.StatusId,
            Status = MapStatus(r.Status),
            TotalAmount = r.Records.Sum(rec => rec.TotalAmount),
            EffectiveTotalAmount = r.Records.Sum(rec => rec.EffectiveAmount),
            CreatedDate = r.CreatedDate,
            Records = r.Records.Select(rec => new GetLaborAttendanceRecordDto
            {
                Id = rec.Id,
                Name = rec.Name,
                ItemCode = rec.EffectiveItemCode,
                SubmittedItemCode = rec.ItemCode,
                IsItemCodeChanged = rec.EffectiveItemCode != rec.ItemCode,
                JobTitle = rec.JobTitle,
                AttendanceStatus = rec.AttendanceStatus.ToString(),
                DailyRate = rec.DailyRate,
                OvertimeHours = rec.OvertimeHours,
                TotalAmount = rec.TotalAmount,
                ApprovedAmount = rec.ApprovedAmount,
                EffectiveAmount = rec.EffectiveAmount,
                IsAmountChanged = rec.EffectiveAmount != rec.TotalAmount,
                IsExcluded = rec.IsExcluded,
                ExclusionReason = rec.ExclusionReason,
                Notes = rec.Notes
            }).ToList(),
            Attachments = r.Attachments.Select(a => new GetAttachmentDto
            {
                Id = a.Id, Key = a.Key, FileName = a.FileName,
                Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url
            }).ToList(),
            Activities = r.Activities.Select(a => new GetLaborAttendanceActivityDto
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
                .ToList()
        };
    }
}

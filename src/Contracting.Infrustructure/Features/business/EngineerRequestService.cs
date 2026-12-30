using Contracting.Shared.Resources;
using Contracting.Domain.Entities.business;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Extensions;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Infrustructure.Inteface.Helper;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.BusinessDtos.EngineerRequestActiviteDto;
using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Domain.Entities.business.enums;
using Contracting.Shared.BusinessDtos.EngineerRequestDto;
using Contracting.Shared.BusinessDtos.PurchaseRequestDto;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.BusinessDtos.UnifiedRequestDto;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using Contracting.Shared.BusinessDtos.LaborAttendanceDto;
using Contracting.Shared.BusinessDtos.FinancialClearanceDto;
using Contracting.Shared.Common;
using Contracting.Shared.Constants;
using Contracting.Shared.CurrentUser;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.PriorityDto;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;
using Contracting.Shared.Dtos.MasterDtos.ConstructionItemDtos;
using ErrorOr;
using MapsterMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Storage.AWS3.Services;
using Storage.AWS3.Models;
using Microsoft.Extensions.Logging;
namespace Contracting.Infrustructure.Features.business;



public class EngineerRequestService : IEngineerRequestService
{
    private readonly ApplicationDbContext _db;
    private readonly IMapper _mapper;
    private readonly INotificationService _notificationService;
    private readonly IStringLocalizer<SharedResources> _localizer;
    private readonly IStorageService _storageService;
    private readonly ILogger<EngineerRequestService> _logger;
    private readonly IRequestWorkflowEngine _workflow;
    // What a status *means* comes from Status.Kind via StatusKindResolver, never from its name.
    // Behaviour used to be decided by substring-matching the name against keyword lists, which
    // meant an admin-created status called "Review Completed" would fire the goods-receipt flow
    // and one called "Rejected Items Review" would make the request look final. The resolver
    // still falls back to those keywords for rows whose Kind has not been set, so existing data
    // behaves exactly as before.


    public EngineerRequestService(ApplicationDbContext db, IMapper mapper, INotificationService notificationService, IStringLocalizer<SharedResources> localizer, IStorageService storageService, ILogger<EngineerRequestService> logger, IRequestWorkflowEngine workflow)
    {
        _db = db;
        _mapper = mapper;
        _notificationService = notificationService;
        _localizer = localizer;
        _storageService = storageService;
        _logger = logger;
        _workflow = workflow;
    }

    // ---------------- CREATE ----------------
    public async Task<ErrorOr<GetAllEngineerRequestDto>> CreateEngineerRequestAsync(CreateEngineerRequestDto dto)
    {
        var roles = CurrentUser.Roles;
        var isSiteEngineer = roles.Any(r => r.Equals(RoleNames.Siteengineer, StringComparison.OrdinalIgnoreCase));
        if (!isSiteEngineer)
            return Error.Forbidden("Auth.Forbidden", _localizer[SharedResourcesKeys.SiteEngineerOnlyCreateRequest]);

        var engineer = await _db.Engineers
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId));

        var request = _mapper.Map<EngineerRequest>(dto);
        request.EngineerId = engineer?.Id;

        var firstStatus = await _db.Statuses
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.orderNumber == 1);

        request.StatusId = firstStatus?.Id ?? Guid.Empty;

        // Handle empty GUIDs
        if (request.ProjectId == Guid.Empty) request.ProjectId = null;
        if (request.DepartmentId == Guid.Empty) request.DepartmentId = null;
        if (request.PriorityId == Guid.Empty) request.PriorityId = null;
        if (request.EngineerId == Guid.Empty) request.EngineerId = null;

        // Who to tell is decided *after* the workflow has been attached, further down: a workflow's
        // first stage moves the request out of the department the requester picked and into the
        // stage's own department, so resolving the team lead here would answer for the wrong one.

        // Handle notes (and their attachments)
        if (dto.EngineerRequestNotes != null && dto.EngineerRequestNotes.Any())
        {
            request.EngineerRequestNotes = new List<EngineerRequestNotes>();
            foreach (var noteDto in dto.EngineerRequestNotes)
            {
                var note = _mapper.Map<EngineerRequestNotes>(noteDto);
                note.EngineerId = engineer?.Id;
                note.EngineerRequest = request;

                // Handle note attachments
                if (noteDto.Attachments != null && noteDto.Attachments.Any())
                {
                    var uploaded = await _storageService.UploadFiles(noteDto.Attachments.ToList());
                    note.EngineerRequestAttachments = uploaded?.Select(f => new EngineerRequestAttachment
                    {
                        Key = f.Key,
                        FileName = f.FileName,
                        Extension = f.Extension,
                        FileSize = f.FileSize,
                        Url = f.Url
                    }).ToList();
                }

                request.EngineerRequestNotes.Add(note);
            }
        }

        // Handle request-level attachments
        if (dto.Attachments != null && dto.Attachments.Any())
        {
            var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
            request.EngineerRequestAttachments = uploaded?.Select(f => new EngineerRequestAttachment
            {
                Key = f.Key,
                FileName = f.FileName,
                Extension = f.Extension,
                FileSize = f.FileSize,
                Url = f.Url
            }).ToList();
        }

        // Validate ConstructionItem special fields before persisting
        var createValidationError = await ValidateConstructionItemFieldsAsync(dto.SpecialFieldValues);
        if (createValidationError.HasValue) return createValidationError.Value;

        // Validate all DepartmentSpecialFieldIds in SpecialFieldValues
        if (dto.SpecialFieldValues != null && dto.SpecialFieldValues.Any())
        {
            var sfvFieldIds = dto.SpecialFieldValues.Select(s => s.DepartmentSpecialFieldId).Distinct().ToList();
            var existingSfvFieldIds = await _db.DepartmentSpecialFields
                .Where(dsf => sfvFieldIds.Contains(dsf.Id))
                .Select(dsf => dsf.Id)
                .ToListAsync();
            var missingSfvFieldId = sfvFieldIds.Except(existingSfvFieldIds).FirstOrDefault();
            if (missingSfvFieldId != Guid.Empty)
                return Error.NotFound("DepartmentSpecialField.NotFound", _localizer[SharedResourcesKeys.NotFound]);
        }

        // Validate all DepartmentSpecialFieldIds in SpecialFieldItems
        if (dto.SpecialFieldItems != null && dto.SpecialFieldItems.Any())
        {
            var sfiFieldIds = dto.SpecialFieldItems.Select(i => i.DepartmentSpecialFieldId).Distinct().ToList();
            var existingSfiFieldIds = await _db.DepartmentSpecialFields
                .Where(dsf => sfiFieldIds.Contains(dsf.Id))
                .Select(dsf => dsf.Id)
                .ToListAsync();
            var missingSfiFieldId = sfiFieldIds.Except(existingSfiFieldIds).FirstOrDefault();
            if (missingSfiFieldId != Guid.Empty)
                return Error.NotFound("DepartmentSpecialField.NotFound", _localizer[SharedResourcesKeys.NotFound]);
        }

        // Validate all DepartmentSpecialFieldIds in SpecialFieldListItems
        if (dto.SpecialFieldListItems != null && dto.SpecialFieldListItems.Any())
        {
            var sfliFieldIds = dto.SpecialFieldListItems.Select(i => i.DepartmentSpecialFieldId).Distinct().ToList();
            var existingSfliFields = await _db.DepartmentSpecialFields
                .Where(dsf => sfliFieldIds.Contains(dsf.Id))
                .Select(dsf => new { dsf.Id, dsf.ListGroupKey })
                .ToListAsync();
            var missingSfliFieldId = sfliFieldIds.Except(existingSfliFields.Select(f => f.Id)).FirstOrDefault();
            if (missingSfliFieldId != Guid.Empty)
                return Error.NotFound("DepartmentSpecialField.NotFound", _localizer[SharedResourcesKeys.NotFound]);
            if (existingSfliFields.Any(f => string.IsNullOrWhiteSpace(f.ListGroupKey)))
                return Error.Validation("SpecialField.NotList", "This field is not configured as a repeatable list.");
        }

        await _db.EngineerRequests.AddAsync(request);
        
        // Save special field values
        if (dto.SpecialFieldValues != null && dto.SpecialFieldValues.Any())
        {
            foreach (var sfv in dto.SpecialFieldValues)
            {
                var specialFieldValue = new EngineerRequestSpecialFieldValue
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = sfv.DepartmentSpecialFieldId,
                    value = sfv.value
                };
                await _db.EngineerRequestSpecialFieldValues.AddAsync(specialFieldValue);
            }
        }

        // Save special field items (ConstructionItem + Quantity list for Procurement)
        if (dto.SpecialFieldItems != null && dto.SpecialFieldItems.Any())
        {
            // Validate all ConstructionItem IDs exist
            var itemIds = dto.SpecialFieldItems.Select(i => i.ConstructionItemId).Distinct().ToList();
            var existingItemIds = await _db.ConstructionItems
                .Where(ci => itemIds.Contains(ci.Id))
                .Select(ci => ci.Id)
                .ToListAsync();
            var missingItemId = itemIds.Except(existingItemIds).FirstOrDefault();
            if (missingItemId != Guid.Empty)
                return Error.NotFound("ConstructionItem.NotFound", _localizer[SharedResourcesKeys.ConstructionItemNotFound]);

            foreach (var item in dto.SpecialFieldItems)
            {
                await _db.EngineerRequestSpecialFieldItems.AddAsync(new EngineerRequestSpecialFieldItem
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = item.DepartmentSpecialFieldId,
                    ConstructionItemId = item.ConstructionItemId,
                    Quantity = item.Quantity
                });
            }
        }

        // Save special field list items (repeatable row values for list-flagged fields)
        if (dto.SpecialFieldListItems != null && dto.SpecialFieldListItems.Any())
        {
            foreach (var item in dto.SpecialFieldListItems)
            {
                await _db.EngineerRequestSpecialFieldListItems.AddAsync(new EngineerRequestSpecialFieldListItem
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = item.DepartmentSpecialFieldId,
                    RowIndex = item.RowIndex,
                    value = item.value
                });
            }
        }

        // Create initial activity for request creation
        var createActivity = new EngineerRequestActivite
        {
            EngineerRequestId = request.Id,
            EngineerId = engineer?.Id,
            StatusId = request.StatusId,
            ActionType = EngineerRequestActionType.Created.ToString()
        };
        await _db.EngineerRequestActivites.AddAsync(createActivity);

        // Attach the branch's configured workflow, if there is one. This sets the request's
        // first stage and moves it into that stage's department; with no workflow configured
        // nothing changes and the request behaves exactly as it always has.
        var firstStage = await _workflow.AttachAsync(request, request.RequestType);
        if (firstStage is not null)
        {
            await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
            {
                EngineerRequestId = request.Id,
                EngineerId        = engineer?.Id,
                FromStatusId      = createActivity.StatusId,
                StatusId          = request.StatusId,
                ToStageId         = firstStage.Id,
                ActionType        = WorkflowActivityTypes.WorkflowStarted
            });
        }

        await _db.SaveChangesAsync();

        // Reload with navigation properties (including attachments)
        var createdRequest = await _db.EngineerRequests
                            .Include(r => r.Project)
                            .Include(r => r.Department)
                            .Include(r => r.Priority)
                            .Include(r => r.Status)
                            .Include(r => r.Engineer)
                                .ThenInclude(e => e.Department)
                            .Include(r => r.EngineerRequestNotes)
                                .ThenInclude(n => n.EngineerRequestAttachments)
                            .Include(r => r.EngineerRequestNotes)
                                .ThenInclude(n => n.Engineer)
                            .Include(r => r.EngineerRequestAttachments)
                            .Include(r=>r.EngineerRequestActivites)
                            .Include(r => r.SpecialFieldValues)
                                .ThenInclude(v => v.DepartmentSpecialField)
                                    .ThenInclude(psf => psf.SpecialField)
                            .Include(r => r.SpecialFieldItems)
                                .ThenInclude(i => i.ConstructionItem)
                                    .ThenInclude(c => c.Units)
                            .Include(r => r.SpecialFieldListItems)
                                .ThenInclude(i => i.DepartmentSpecialField)
                                    .ThenInclude(psf => psf.SpecialField)
                            .AsSplitQuery()
                            .AsNoTracking()
                            .FirstOrDefaultAsync(r => r.Id == request.Id);


        // Tell whoever the request now waits on. request.DepartmentId is read here, after
        // AttachAsync has possibly moved the request into the first stage's department, so the
        // lead is looked up in the department that actually holds it.
        foreach (var userId in await ResolveDepartmentNotificationRecipientsAsync(request.DepartmentId))
        {
            await _notificationService.SendNotificationToUserAsync(
                userId,
                _localizer.Bilingual(SharedResourcesKeys.NotificationNewRequestTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationNewRequestBody),
                request.Id,
                request.DepartmentId);
        }

        var createdDto = _mapper.Map<GetAllEngineerRequestDto>(createdRequest);
        return createdDto;
    }

    // ---------------- CREATE INTERNAL REQUEST ----------------
    public async Task<ErrorOr<GetAllEngineerRequestDto>> CreateInternalRequestAsync(CreateInternalRequestDto dto)
    {
        var roles = CurrentUser.Roles;
        var isOfficeEngineer = roles.Any(r => r.Equals(RoleNames.Officeengineer, StringComparison.OrdinalIgnoreCase));
        var isTeamLead = roles.Any(r => r.Equals(RoleNames.Teamleadengineer, StringComparison.OrdinalIgnoreCase));
        var isSuperAdmin = roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase));
        if (!isOfficeEngineer && !isTeamLead && !isSuperAdmin)
            return Error.Forbidden("Auth.Forbidden", "Only Office Engineers or Team Leads can create Internal Requests.");

        var engineer = await _db.Engineers
            .Include(e => e.Department)
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId));

        if (engineer is null)
            return Error.NotFound("Engineer.NotFound", _localizer[SharedResourcesKeys.NotFound]);

        // Resolve the requester's branch (via their primary department)
        var requesterBranchId = engineer.Department?.BranchId;
        if (requesterBranchId is null)
            return Error.Validation("Engineer.NoBranch", "Your account is not assigned to a branch. Contact your administrator.");

        // Validate the selected department belongs to the same branch
        var targetDept = await _db.Departmentes
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == dto.DepartmentId && !d.IsDeleted);

        if (targetDept is null)
            return Error.NotFound("Department.NotFound", _localizer[SharedResourcesKeys.NotFound]);

        if (!isSuperAdmin && targetDept.BranchId != requesterBranchId)
            return Error.Validation("Department.WrongBranch", "The selected department does not belong to your branch.");

        // The assignee is optional. Omitted means "route this to the department": the request
        // arrives unassigned and the department's Team Leader picks it up or delegates it, exactly
        // as a request raised to a department has always behaved.
        var assignToEngineerId = dto.AssignToEngineerId == Guid.Empty ? null : dto.AssignToEngineerId;
        Engineer? assignedEngineer = null;

        if (assignToEngineerId.HasValue)
        {
            // Validate the target engineer belongs to that department (via EngineerDepartments or legacy DepartmentId)
            assignedEngineer = await _db.Engineers
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == assignToEngineerId.Value && !e.IsDeleted);

            if (assignedEngineer is null)
                return Error.NotFound("Engineer.NotFound", _localizer[SharedResourcesKeys.NotFound]);

            var engineerInDept = await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == assignToEngineerId.Value && ed.DepartmentId == dto.DepartmentId)
                || assignedEngineer.DepartmentId == dto.DepartmentId;

            if (!engineerInDept)
                return Error.Validation("Engineer.NotInDepartment", "The selected engineer does not belong to the chosen department.");
        }

        // Special fields belong to the department the request is raised to, so they are validated
        // against that department before anything is written.
        var specialFieldError = await ValidateInternalRequestSpecialFieldsAsync(dto);
        if (specialFieldError.HasValue) return specialFieldError.Value;

        var firstStatus = await _db.Statuses
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.orderNumber == 1);

        // Schedule. The validator guarantees both or neither; the end date is always ours.
        DateTime? startDate = dto.startDate.HasValue
            ? Contracting.Shared.Common.DateTimeHelper.ToCalendarDate(dto.startDate.Value)
            : null;
        var durationDays = dto.timeDuration ?? 0;

        var request = new EngineerRequest
        {
            RequestType    = "InternalRequest",
            startDate      = startDate,
            timeDuration   = durationDays,
            endDate        = startDate?.AddDays(durationDays),
            EngineerId     = engineer.Id,
            assignToId     = assignToEngineerId,
            DepartmentId   = dto.DepartmentId,
            PriorityId     = dto.PriorityId == Guid.Empty ? null : dto.PriorityId,
            RequestTitle   = dto.RequestTitle,
            Descreption    = dto.Descreption,
            StatusId       = firstStatus?.Id ?? Guid.Empty,
            EngineerRequestNotes      = new List<EngineerRequestNotes>(),
            EngineerRequestActivites  = new List<EngineerRequestActivite>(),
            EngineerRequestAttachments = new List<EngineerRequestAttachment>()
        };

        // Seed notes field with the Notes text if provided
        if (!string.IsNullOrWhiteSpace(dto.Notes))
        {
            request.EngineerRequestNotes.Add(new EngineerRequestNotes
            {
                EngineerId = engineer.Id,
                note       = dto.Notes
            });
        }

        // Upload attachments
        if (dto.Attachments != null && dto.Attachments.Any())
        {
            var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
            request.EngineerRequestAttachments = uploaded?.Select(f => new EngineerRequestAttachment
            {
                Key       = f.Key,
                FileName  = f.FileName,
                Extension = f.Extension,
                FileSize  = f.FileSize,
                Url       = f.Url
            }).ToList() ?? new List<EngineerRequestAttachment>();
        }

        // Seed activity: Created, plus Assigned only when a person was actually named
        request.EngineerRequestActivites.Add(new EngineerRequestActivite
        {
            EngineerId = engineer.Id,
            StatusId   = request.StatusId,
            ActionType = EngineerRequestActionType.Created.ToString()
        });
        if (assignedEngineer is not null)
        {
            request.EngineerRequestActivites.Add(new EngineerRequestActivite
            {
                EngineerId = engineer.Id,
                StatusId   = request.StatusId,
                ActionType = EngineerRequestActionType.Assigned.ToString()
            });
        }

        await _db.EngineerRequests.AddAsync(request);

        // Special-field answers. Written exactly as a site engineer's request writes them — same
        // tables, same columns — so every reader (request details, the printable report, the
        // review screen) already knows how to show them.
        if (dto.SpecialFieldValues is { Count: > 0 })
        {
            foreach (var sfv in dto.SpecialFieldValues)
            {
                await _db.EngineerRequestSpecialFieldValues.AddAsync(new EngineerRequestSpecialFieldValue
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = sfv.DepartmentSpecialFieldId,
                    value = sfv.value
                });
            }
        }

        if (dto.SpecialFieldItems is { Count: > 0 })
        {
            foreach (var item in dto.SpecialFieldItems)
            {
                await _db.EngineerRequestSpecialFieldItems.AddAsync(new EngineerRequestSpecialFieldItem
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = item.DepartmentSpecialFieldId,
                    ConstructionItemId = item.ConstructionItemId,
                    Quantity = item.Quantity
                });
            }
        }

        if (dto.SpecialFieldListItems is { Count: > 0 })
        {
            foreach (var item in dto.SpecialFieldListItems)
            {
                await _db.EngineerRequestSpecialFieldListItems.AddAsync(new EngineerRequestSpecialFieldListItem
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = item.DepartmentSpecialFieldId,
                    RowIndex = item.RowIndex,
                    value = item.value
                });
            }
        }

        await _db.SaveChangesAsync();

        if (assignedEngineer is not null)
        {
            // Named assignee: tell them directly.
            await _notificationService.SendNotificationToUserAsync(
                assignedEngineer.ApplicationUserId,
                _localizer.Bilingual(SharedResourcesKeys.NotificationAssignedTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationAssignedBody),
                request.Id,
                request.DepartmentId);
        }
        else
        {
            // Routed to the department: the Team Leader decides who takes it. With no team lead,
            // every member is told, matching how the system already handles a lead-less department.
            await NotifyDepartmentOfNewRequestAsync(dto.DepartmentId, request.Id);
        }

        // Reload with navigation properties
        var created = await _db.EngineerRequests
            .Include(r => r.Department)
            .Include(r => r.Priority)
            .Include(r => r.Status)
            .Include(r => r.Engineer)
            .Include(r => r.assignTo)
            .Include(r => r.EngineerRequestNotes).ThenInclude(n => n.EngineerRequestAttachments)
            .Include(r => r.EngineerRequestNotes).ThenInclude(n => n.Engineer)
            .Include(r => r.EngineerRequestAttachments)
            .Include(r => r.EngineerRequestActivites)
            .Include(r => r.SpecialFieldValues)
                .ThenInclude(v => v.DepartmentSpecialField)
                    .ThenInclude(psf => psf!.SpecialField)
            .Include(r => r.SpecialFieldItems)
                .ThenInclude(i => i.ConstructionItem)
                    .ThenInclude(c => c!.Units)
            .Include(r => r.SpecialFieldListItems)
                .ThenInclude(i => i.DepartmentSpecialField)
                    .ThenInclude(psf => psf!.SpecialField)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.Id);

        var dto2 = _mapper.Map<GetAllEngineerRequestDto>(created);
        dto2.RequestType = "InternalRequest";
        return dto2;
    }

    /// <summary>
    /// Checks every special-field answer on an internal request before any of it is written.
    ///
    /// The department check is the important one: a <c>DepartmentSpecialFieldId</c> identifies one
    /// field of one department, so a field belonging to another department would be stored against
    /// a request no screen would ever render it on — it would look saved and be invisible. The
    /// client picks the department first and reads its fields from
    /// <c>GET /api/Department/{departmentId}/special-fields</c>, so sending a foreign id is a bug,
    /// not a user action, and is better rejected loudly.
    /// </summary>
    private async Task<Error?> ValidateInternalRequestSpecialFieldsAsync(
        CreateInternalRequestDto dto, CancellationToken cancellationToken = default)
    {
        var valueFieldIds = dto.SpecialFieldValues?.Select(v => v.DepartmentSpecialFieldId) ?? Enumerable.Empty<Guid>();
        var itemFieldIds = dto.SpecialFieldItems?.Select(i => i.DepartmentSpecialFieldId) ?? Enumerable.Empty<Guid>();
        var listFieldIds = (dto.SpecialFieldListItems?.Select(i => i.DepartmentSpecialFieldId) ?? Enumerable.Empty<Guid>()).ToList();

        var allFieldIds = valueFieldIds.Concat(itemFieldIds).Concat(listFieldIds).Distinct().ToList();
        if (allFieldIds.Count == 0) return null;

        var fields = await _db.DepartmentSpecialFields
            .AsNoTracking()
            .Where(dsf => allFieldIds.Contains(dsf.Id))
            .Select(dsf => new { dsf.Id, dsf.DepartmentId, dsf.ListGroupKey })
            .ToListAsync(cancellationToken);

        var missingFieldId = allFieldIds.Except(fields.Select(f => f.Id)).FirstOrDefault();
        if (missingFieldId != Guid.Empty)
            return Error.NotFound("DepartmentSpecialField.NotFound", _localizer[SharedResourcesKeys.NotFound]);

        if (fields.Any(f => f.DepartmentId != dto.DepartmentId))
            return Error.Validation("DepartmentSpecialField.WrongDepartment",
                "One of the special fields does not belong to the department this request is raised to.");

        // A repeatable row can only be sent for a field configured as a list group.
        var nonListField = fields.FirstOrDefault(f =>
            listFieldIds.Contains(f.Id) && string.IsNullOrWhiteSpace(f.ListGroupKey));
        if (nonListField is not null)
            return Error.Validation("SpecialField.NotList",
                "This field is not configured as a repeatable list.");

        // Fields whose type is the catalogue picker carry an item id in `value`.
        var constructionItemError = await ValidateConstructionItemFieldsAsync(dto.SpecialFieldValues, cancellationToken);
        if (constructionItemError.HasValue) return constructionItemError.Value;

        if (dto.SpecialFieldItems is { Count: > 0 })
        {
            var itemIds = dto.SpecialFieldItems.Select(i => i.ConstructionItemId).Distinct().ToList();
            var existingItemIds = await _db.ConstructionItems
                .AsNoTracking()
                .Where(ci => itemIds.Contains(ci.Id))
                .Select(ci => ci.Id)
                .ToListAsync(cancellationToken);

            var missingItemId = itemIds.Except(existingItemIds).FirstOrDefault();
            if (missingItemId != Guid.Empty)
                return Error.NotFound("ConstructionItem.NotFound", _localizer[SharedResourcesKeys.ConstructionItemNotFound]);
        }

        return null;
    }

    // ---------------- UPDATE ----------------
    public async Task<ErrorOr<GetAllEngineerRequestDto>> UpdateEngineerRequestAsync(UpdateEngineerRequestDto dto)
    {
        var engineer = await _db.Engineers
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId));

        var request = await _db.EngineerRequests
            .Include(r => r.EngineerRequestNotes)
            .Include(r => r.SpecialFieldValues)
            .Include(r => r.SpecialFieldItems)
            .Include(r => r.SpecialFieldListItems)
            .Include(r => r.Status)
            .FirstOrDefaultAsync(r => r.Id == dto.Id);
        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.RequestNotFound]);

        // Rejected requests are final — cannot be edited
        if (request.Status.Is(StatusKinds.Rejected))
            return Error.Forbidden("Request.Rejected", _localizer[SharedResourcesKeys.RequestRejectedCannotEdit]);

        bool isPendingInfo = request.Status.Is(StatusKinds.PendingInfo);

        // Allow update only when: status is Missing Information, OR request not yet assigned
        if (!isPendingInfo && request.assignToId != null && request.assignToId != Guid.Empty)
            return Error.Forbidden("Request.AlreadyActioned", _localizer[SharedResourcesKeys.RequestAlreadyActioned]);

        // When in Missing Information status, at least one note is mandatory (attachment is optional)
        if (isPendingInfo)
        {
            bool hasNote = dto.EngineerRequestNotes != null && dto.EngineerRequestNotes.Any();
            if (!hasNote)
                return Error.Validation("Request.MissingNote", _localizer[SharedResourcesKeys.MissingInfoRequiresNoteAndAttachment]);
        }

        // Update fields
        // ProjectId is nullable and, when the multipart form omits it entirely, ASP.NET Core
        // model binding leaves it at its default (null) rather than leaving it "untouched".
        // That made "omitted" indistinguishable from "explicitly clear the project", so any
        // update that didn't resend ProjectId wiped it. Only overwrite when a real, non-empty
        // value was actually supplied; otherwise leave the existing value as-is.
        if (dto.ProjectId.HasValue && dto.ProjectId.Value != Guid.Empty)
        {
            request.ProjectId = dto.ProjectId;
        }
        // While a request is inside a workflow the stage owns its department, so an edit must not
        // move it. Otherwise a requester answering a missing-information question would drag the
        // request out of the department that is reviewing it — it would vanish from that queue
        // while still pointing at that stage. The department the request is *addressed* to is
        // OriginDepartmentId and does not change either.
        if (!request.CurrentStageId.HasValue)
            request.DepartmentId = dto.DepartmentId == Guid.Empty ? request.DepartmentId : dto.DepartmentId;

        request.PriorityId = dto.PriorityId == Guid.Empty ? request.PriorityId : dto.PriorityId;
        request.RequestTitle = dto.RequestTitle ?? request.RequestTitle;
        request.Descreption = dto.Descreption;

        // Handle notes
        if (dto.EngineerRequestNotes != null)
        {
            // Remove notes not in DTO
            var dtoNoteIds = dto.EngineerRequestNotes
                .Where(n => n.Id.HasValue)
                .Select(n => n.Id.Value)
                .ToList();

            var notesToRemove = request.EngineerRequestNotes
                .Where(n => !dtoNoteIds.Contains(n.Id))
                .ToList();

            _db.EngineerRequestNotes.RemoveRange(notesToRemove);

            // Update or add notes
            foreach (var noteDto in dto.EngineerRequestNotes)
            {
                if (noteDto.Id.HasValue)
                {
                    // Update existing note
                    var existingNote = request.EngineerRequestNotes.FirstOrDefault(n => n.Id == noteDto.Id);
                    if (existingNote != null)
                    {
                        existingNote.note = noteDto.note;
                        // If there are new attachments for existing note, upload and add
                        if (noteDto.Attachments != null && noteDto.Attachments.Any())
                        {
                            var uploaded = await _storageService.UploadFiles(noteDto.Attachments.ToList());
                            if (uploaded != null && uploaded.Any())
                            {
                                existingNote.EngineerRequestAttachments ??= new List<EngineerRequestAttachment>();
                                existingNote.EngineerRequestAttachments = existingNote.EngineerRequestAttachments.Concat(uploaded.Select(f => new EngineerRequestAttachment
                                {
                                    Key = f.Key,
                                    FileName = f.FileName,
                                    Extension = f.Extension,
                                    FileSize = f.FileSize,
                                    Url = f.Url
                                })).ToList();
                            }
                        }
                    }
                }
                else
                {
                    // Add new note
                    var newNote = _mapper.Map<EngineerRequestNotes>(noteDto);
                    newNote.EngineerRequestId = request.Id;
                    newNote.EngineerId = engineer?.Id;
                    // Handle attachments for new note
                    if (noteDto.Attachments != null && noteDto.Attachments.Any())
                    {
                        var uploaded = await _storageService.UploadFiles(noteDto.Attachments.ToList());
                        newNote.EngineerRequestAttachments = uploaded?.Select(f => new EngineerRequestAttachment
                        {
                            Key = f.Key,
                            FileName = f.FileName,
                            Extension = f.Extension,
                            FileSize = f.FileSize,
                            Url = f.Url
                        }).ToList();
                    }

                    await _db.EngineerRequestNotes.AddAsync(newNote);
                }
            }
        }

        // Handle request-level new attachments
        if (dto.Attachments != null && dto.Attachments.Any())
        {
            var uploaded = await _storageService.UploadFiles(dto.Attachments.ToList());
            if (uploaded != null && uploaded.Any())
            {
                request.EngineerRequestAttachments ??= new List<EngineerRequestAttachment>();
                request.EngineerRequestAttachments = request.EngineerRequestAttachments.Concat(uploaded.Select(f => new EngineerRequestAttachment
                {
                    Key = f.Key,
                    FileName = f.FileName,
                    Extension = f.Extension,
                    FileSize = f.FileSize,
                    Url = f.Url,
                    EngineerRequestId = request.Id
                })).ToList();
            }
        }

        // Handle special field values
        if (dto.SpecialFieldValues != null)
        {
            // Validate ConstructionItem special fields before persisting
            var updateValidationError = await ValidateConstructionItemFieldsAsync(dto.SpecialFieldValues);
            if (updateValidationError.HasValue) return updateValidationError.Value;

            // Remove existing special field values
            if (request.SpecialFieldValues != null && request.SpecialFieldValues.Any())
            {
                _db.EngineerRequestSpecialFieldValues.RemoveRange(request.SpecialFieldValues);
            }

            // Add new special field values
            foreach (var sfv in dto.SpecialFieldValues)
            {
                var specialFieldValue = new EngineerRequestSpecialFieldValue
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = sfv.DepartmentSpecialFieldId,
                    value = sfv.value
                };
                await _db.EngineerRequestSpecialFieldValues.AddAsync(specialFieldValue);
            }
        }

        // Handle special field items (ConstructionItem + Quantity list for Procurement)
        if (dto.SpecialFieldItems != null)
        {
            // Remove existing items
            if (request.SpecialFieldItems != null && request.SpecialFieldItems.Any())
            {
                _db.EngineerRequestSpecialFieldItems.RemoveRange(request.SpecialFieldItems);
            }

            if (dto.SpecialFieldItems.Any())
            {
                // Validate all ConstructionItem IDs exist
                var itemIds = dto.SpecialFieldItems.Select(i => i.ConstructionItemId).Distinct().ToList();
                var existingItemIds = await _db.ConstructionItems
                    .Where(ci => itemIds.Contains(ci.Id))
                    .Select(ci => ci.Id)
                    .ToListAsync();
                var missingId = itemIds.Except(existingItemIds).FirstOrDefault();
                if (missingId != Guid.Empty)
                    return Error.NotFound("ConstructionItem.NotFound", _localizer[SharedResourcesKeys.ConstructionItemNotFound]);

                foreach (var item in dto.SpecialFieldItems)
                {
                    await _db.EngineerRequestSpecialFieldItems.AddAsync(new EngineerRequestSpecialFieldItem
                    {
                        EngineerRequestId = request.Id,
                        DepartmentSpecialFieldId = item.DepartmentSpecialFieldId,
                        ConstructionItemId = item.ConstructionItemId,
                        Quantity = item.Quantity
                    });
                }
            }
        }

        // Handle special field list items (repeatable row values for list-flagged fields)
        if (dto.SpecialFieldListItems != null)
        {
            if (dto.SpecialFieldListItems.Any())
            {
                var sfliFieldIds = dto.SpecialFieldListItems.Select(i => i.DepartmentSpecialFieldId).Distinct().ToList();
                var existingSfliFields = await _db.DepartmentSpecialFields
                    .Where(dsf => sfliFieldIds.Contains(dsf.Id))
                    .Select(dsf => new { dsf.Id, dsf.ListGroupKey })
                    .ToListAsync();
                var missingSfliFieldId = sfliFieldIds.Except(existingSfliFields.Select(f => f.Id)).FirstOrDefault();
                if (missingSfliFieldId != Guid.Empty)
                    return Error.NotFound("DepartmentSpecialField.NotFound", _localizer[SharedResourcesKeys.NotFound]);
                if (existingSfliFields.Any(f => string.IsNullOrWhiteSpace(f.ListGroupKey)))
                    return Error.Validation("SpecialField.NotList", "This field is not configured as a repeatable list.");
            }

            // Remove existing list items
            if (request.SpecialFieldListItems != null && request.SpecialFieldListItems.Any())
            {
                _db.EngineerRequestSpecialFieldListItems.RemoveRange(request.SpecialFieldListItems);
            }

            // Add new list items
            foreach (var item in dto.SpecialFieldListItems)
            {
                await _db.EngineerRequestSpecialFieldListItems.AddAsync(new EngineerRequestSpecialFieldListItem
                {
                    EngineerRequestId = request.Id,
                    DepartmentSpecialFieldId = item.DepartmentSpecialFieldId,
                    RowIndex = item.RowIndex,
                    value = item.value
                });
            }
        }

        await _db.SaveChangesAsync();

        // If request was in Missing Information, auto-reset status back to New.
        //
        // Skipped for workflow-driven requests: "back to New" is meaningless there — the request
        // belongs to a stage, and the way back is the workflow's own return action, which puts it
        // at a real earlier stage with that stage's status.
        if (isPendingInfo && !request.CurrentStageId.HasValue)
        {
            var allStatuses = await _db.Statuses
                .AsNoTracking()
                .OrderBy(s => s.orderNumber)
                .ToListAsync();

            var targetStatus = allStatuses.FirstOrDefault(s => s.Is(StatusKinds.New))
                            ?? allStatuses.OrderBy(s => s.orderNumber).FirstOrDefault();

            if (targetStatus != null && targetStatus.Id != request.StatusId)
            {
                request.StatusId = targetStatus.Id;
                var resetActivity = new EngineerRequestActivite
                {
                    EngineerRequestId = request.Id,
                    EngineerId = engineer?.Id,
                    StatusId = targetStatus.Id,
                    ActionType = EngineerRequestActionType.StatusChangedAuto.ToString()
                };
                await _db.EngineerRequestActivites.AddAsync(resetActivity);
                await _db.SaveChangesAsync();
            }
        }
        else if (isPendingInfo && request.CurrentStageId.HasValue)
        {
            // A workflow-driven request that was sent back for missing information resumes at the
            // stage that asked, not at the beginning — the reviewer who raised the question is the
            // one who needs to see it again.
            var previousStatusId = request.StatusId;
            var resumedStatusId = await _workflow.ResumeAfterInfoProvidedAsync(request);

            if (resumedStatusId.HasValue)
            {
                await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
                {
                    EngineerRequestId = request.Id,
                    EngineerId        = engineer?.Id,
                    FromStatusId      = previousStatusId,
                    StatusId          = resumedStatusId.Value,
                    FromStageId       = request.CurrentStageId,
                    ToStageId         = request.CurrentStageId,
                    ActionType        = WorkflowActivityTypes.InfoProvided,
                    Comments          = "The requester supplied the missing information."
                });
                await _db.SaveChangesAsync();

                await NotifyStageOfResumedRequestAsync(request);
            }
        }

        // Reload with navigation properties (including attachments)
        var updatedRequest = await _db.EngineerRequests
            .Include(r => r.Project)
            .Include(r => r.Department)
            .Include(r => r.Priority)
            .Include(r => r.Engineer)
                .ThenInclude(e => e.Department)
            .Include(r => r.EngineerRequestNotes)
                .ThenInclude(n => n.EngineerRequestAttachments)
            .Include(r => r.EngineerRequestNotes)
                .ThenInclude(n => n.Engineer)
            .Include(r => r.EngineerRequestAttachments)
            .Include(r => r.SpecialFieldValues)
                .ThenInclude(v => v.DepartmentSpecialField)
                    .ThenInclude(psf => psf.SpecialField)
            .Include(r => r.SpecialFieldItems)
                .ThenInclude(i => i.ConstructionItem)
                    .ThenInclude(c => c.Units)
            .Include(r => r.SpecialFieldListItems)
                .ThenInclude(i => i.DepartmentSpecialField)
                    .ThenInclude(psf => psf.SpecialField)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.Id);

        var updatedDto = _mapper.Map<GetAllEngineerRequestDto>(updatedRequest);
        return updatedDto;
    }

    // ---------------- DELETE ----------------
    public async Task<GenericResponse> DeleteEngineerRequestAsync(Guid requestId)
    {
        var request = await _db.EngineerRequests.FindAsync(requestId);
        if (request is null)
            return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.RequestNotFound]);

        // Check if action has been taken
        if (request.assignToId != Guid.Empty)
        {
            // Request has been actioned, cannot delete
            return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.RequestAlreadyActioned]);
        }

        _db.EngineerRequests.Remove(request);
        await _db.SaveChangesAsync();
        return GenericResponse.SuccessResult(_localizer[SharedResourcesKeys.RequestDeleteSuccess]);
    }

    // Applies the "department without a team lead → visible to the whole department until claimed"
    // rule to a request query. Admins and department team leads see everything in their scope;
    // other engineers only see unassigned requests in team-lead-less departments, plus anything
    // already assigned to or created by them. Mirrors GetEngineerRequestsWithOriginalLogicAsync.
    /// <summary>
    /// Every engineer who belongs to one of <paramref name="teamLeadDeptIds"/> — i.e. the team a
    /// Team Leader is responsible for.
    ///
    /// This exists because a request's <c>DepartmentId</c> is the department it was raised **to**,
    /// not the one it came **from**. For most team leads the two coincide, so their department's
    /// work lands in their queue naturally. For a Site team lead it never does: their site
    /// engineers raise requests to Procurement, Finance and so on, so without this the lead could
    /// not see any of their own team's work. Matching on the raiser closes that gap.
    /// </summary>
    private async Task<List<Guid>> GetTeamMemberEngineerIdsAsync(
        List<Guid> teamLeadDeptIds,
        Guid selfEngineerId,
        CancellationToken cancellationToken)
    {
        if (teamLeadDeptIds.Count == 0) return new List<Guid>();

        var viaJoinTable = await _db.EngineerDepartments
            .AsNoTracking()
            .Where(ed => teamLeadDeptIds.Contains(ed.DepartmentId))
            .Select(ed => ed.EngineerId)
            .Distinct()
            .ToListAsync(cancellationToken);

        // Engineers that predate EngineerDepartments carry a single department column instead.
        var viaLegacy = await _db.Engineers
            .AsNoTracking()
            .Where(e => e.DepartmentId.HasValue
                     && teamLeadDeptIds.Contains(e.DepartmentId.Value)
                     && !e.IsDeleted)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        return viaJoinTable
            .Union(viaLegacy)
            .Where(id => id != selfEngineerId)   // the lead's own requests are already covered
            .Distinct()
            .ToList();
    }

    private async Task<IQueryable<EngineerRequest>> ApplyEngineerRequestVisibilityAsync(
        IQueryable<EngineerRequest> query,
        CancellationToken cancellationToken)
    {
        var roles = CurrentUser.Roles;
        var isAdmin = roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                  || r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));
        if (isAdmin) return query;

        var engineer = await _db.Engineers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ApplicationUserId == Guid.Parse(CurrentUser.UserId), cancellationToken);

        if (engineer == null)
            return query.Where(r => false);

        var teamLeadDeptIds = await (from ed in _db.EngineerDepartments
                                     join role in _db.Roles on ed.RoleId equals role.Id
                                     where ed.EngineerId == engineer.Id && role.Name == RoleNames.Teamleadengineer
                                     select ed.DepartmentId)
                                    .ToListAsync(cancellationToken);

        if (!teamLeadDeptIds.Any() && engineer.DepartmentId.HasValue)
        {
            var isTeamLeadViaRoles = await (from userRole in _db.UserRoles
                                            join role in _db.Roles on userRole.RoleId equals role.Id
                                            where userRole.UserId == engineer.ApplicationUserId
                                                  && role.Name == RoleNames.Teamleadengineer
                                            select role.Id).AnyAsync(cancellationToken);
            if (isTeamLeadViaRoles)
                teamLeadDeptIds.Add(engineer.DepartmentId.Value);
        }

        if (teamLeadDeptIds.Any())
        {
            // Plus anything raised by their own team, wherever it was raised to — see
            // GetTeamMemberEngineerIdsAsync for why that is not already covered.
            var teamMemberIds = await GetTeamMemberEngineerIdsAsync(teamLeadDeptIds, engineer.Id, cancellationToken);

            return query.Where(r =>
                (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                || r.assignToId == engineer.Id
                || r.EngineerId == engineer.Id
                || (r.EngineerId.HasValue && teamMemberIds.Contains(r.EngineerId.Value)));
        }

        var allEngineerDeptIds = await _db.EngineerDepartments
            .Where(ed => ed.EngineerId == engineer.Id)
            .Select(ed => ed.DepartmentId)
            .ToListAsync(cancellationToken);

        if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
            allEngineerDeptIds.Add(engineer.DepartmentId.Value);

        if (!allEngineerDeptIds.Any())
            return query.Where(r => r.assignToId == engineer.Id || r.EngineerId == engineer.Id);

        var deptIdsWithTeamLead = await GetDepartmentsWithTeamLeadAsync(allEngineerDeptIds, cancellationToken);

        var deptsWithoutTeamLead = allEngineerDeptIds.Where(d => !deptIdsWithTeamLead.Contains(d)).ToList();
        var deptsWithTeamLead = deptIdsWithTeamLead.Where(d => allEngineerDeptIds.Contains(d)).ToList();

        return query.Where(r =>
            (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                && (r.assignToId == null || r.assignToId == Guid.Empty || r.assignToId == engineer.Id))
            || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.assignToId == engineer.Id)
            || r.assignToId == engineer.Id
            || r.EngineerId == engineer.Id);
    }

    // ---------------- GET ALL BY DEPARTMENT (FOR MANAGERS) ----------------
    public async Task<PaginatedList<GetAllEngineerRequestDto>> GetAllEngineerRequestsByDepartmentAsync(
        Guid departmentId,
        BaseFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var query = _db.EngineerRequests
                .Include(r => r.Project)
                .Include(r => r.Department)
                .Include(r => r.Priority)
                .Include(r=>r.Status)
                .Include(r => r.Engineer)
                    .ThenInclude(e => e.Department)
                .Include(r => r.EngineerRequestNotes)
                    .ThenInclude(n => n.EngineerRequestAttachments)
                .Include(r => r.EngineerRequestNotes)
                    .ThenInclude(n => n.Engineer)
                .Include(r => r.EngineerRequestAttachments)
                .Include(r => r.EngineerRequestActivites)
                    .ThenInclude(a => a.Engineer)
                .Include(r => r.EngineerRequestActivites)
                    .ThenInclude(a => a.Status)
                .Include(r => r.SpecialFieldValues)
                    .ThenInclude(v => v.DepartmentSpecialField)
                        .ThenInclude(psf => psf.SpecialField)
                .Include(r => r.SpecialFieldItems)
                    .ThenInclude(i => i.ConstructionItem)
                        .ThenInclude(c => c.Units)
                .Include(r => r.SpecialFieldListItems)
                    .ThenInclude(i => i.DepartmentSpecialField)
                        .ThenInclude(psf => psf.SpecialField)
                .Where(r => r.DepartmentId == departmentId)
                .AsSplitQuery()
                .AsNoTracking();

            query = await ApplyEngineerRequestVisibilityAsync(query, cancellationToken);

            if (string.IsNullOrWhiteSpace(filter.Sort))
            {
                query = query.OrderByDescending(r => r.CreatedDate);
            }
            else
            {
                query = query.OrderByDynamic(filter.Sort, filter.Descending);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            if (totalCount == 0)
            {
                return new PaginatedList<GetAllEngineerRequestDto>(
                    new List<GetAllEngineerRequestDto>(),
                    0,
                    filter.PageIndex,
                    filter.PageSize);
            }

            var requests = await query
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync(cancellationToken);

            var requestDtos = _mapper.Map<List<GetAllEngineerRequestDto>>(requests);

            return new PaginatedList<GetAllEngineerRequestDto>(
                requestDtos,
                totalCount,
                filter.PageIndex,
                filter.PageSize);
        }
        catch (Exception)
        {
            return new PaginatedList<GetAllEngineerRequestDto>(
                new List<GetAllEngineerRequestDto>(),
                0,
                filter.PageIndex,
                filter.PageSize);
        }
    }

    // ---------------- FILTER ENGINEER REQUESTS ----------------
    public async Task<PaginatedList<GetAllEngineerRequestDto>> FilterEngineerRequestsAsync(
        EngineerRequestFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var query = _db.EngineerRequests
                .Include(r => r.Project)
                .Include(r => r.Department)
                .Include(r => r.Priority)
                .Include(r => r.Status)
                .Include(r => r.EngineerRequestAttachments)
                .Include(r => r.Engineer)
                    .ThenInclude(e => e.Department)
                .Include(r => r.Engineer)
                    .ThenInclude(e => e.ApplicationUser)
                .Include(r => r.assignTo)
                    .ThenInclude(e => e.Department)
                .Include(r => r.assignTo)
                    .ThenInclude(e => e.ApplicationUser)
                .Include(r => r.EngineerRequestNotes)
                    .ThenInclude(n => n.EngineerRequestAttachments)
                .Include(r => r.EngineerRequestNotes)
                    .ThenInclude(n => n.Engineer)
                .Include(r => r.EngineerRequestActivites)
                    .ThenInclude(a => a.Engineer)
                .Include(r => r.EngineerRequestActivites)
                    .ThenInclude(a => a.Status)
                .Include(r => r.SpecialFieldValues)
                    .ThenInclude(v => v.DepartmentSpecialField)
                        .ThenInclude(psf => psf.SpecialField)
                .Include(r => r.SpecialFieldItems)
                    .ThenInclude(i => i.ConstructionItem)
                        .ThenInclude(c => c.Units)
                .Include(r => r.SpecialFieldListItems)
                    .ThenInclude(i => i.DepartmentSpecialField)
                        .ThenInclude(psf => psf.SpecialField)
                .AsSplitQuery()
                .AsNoTracking();

            query = await ApplyEngineerRequestVisibilityAsync(query, cancellationToken);

            if (filter.DepartmentId.HasValue && filter.DepartmentId.Value != Guid.Empty)
            {
                query = query.Where(r => r.DepartmentId == filter.DepartmentId.Value);
            }

            if (filter.StatusId.HasValue && filter.StatusId.Value != Guid.Empty)
            {
                query = query.Where(r => r.StatusId == filter.StatusId.Value);
            }

            if (filter.EngineerId.HasValue && filter.EngineerId.Value != Guid.Empty)
            {
                query = query.Where(r => r.assignToId == filter.EngineerId.Value);
            }

            if (filter.FromDate.HasValue)
            {
                query = query.Where(r => r.startDate.HasValue && r.startDate.Value >= filter.FromDate.Value);
            }

            if (filter.ToDate.HasValue)
            {
                query = query.Where(r => r.endDate.HasValue && r.endDate.Value <= filter.ToDate.Value);
            }

            if (string.IsNullOrWhiteSpace(filter.Sort))
            {
                query = query.OrderByDescending(r => r.CreatedDate);
            }
            else
            {
                query = query.OrderByDynamic(filter.Sort, filter.Descending);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            if (totalCount == 0)
            {
                return new PaginatedList<GetAllEngineerRequestDto>(
                    new List<GetAllEngineerRequestDto>(),
                    0,
                    filter.PageIndex,
                    filter.PageSize);
            }

            var requests = await query
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync(cancellationToken);

            var requestDtos = _mapper.Map<List<GetAllEngineerRequestDto>>(requests);

            return new PaginatedList<GetAllEngineerRequestDto>(
                requestDtos,
                totalCount,
                filter.PageIndex,
                filter.PageSize);
        }
        catch (Exception)
        {
            return new PaginatedList<GetAllEngineerRequestDto>(
                new List<GetAllEngineerRequestDto>(),
                0,
                filter.PageIndex,
                filter.PageSize);
        }
    }

    // ---------------- GET ALL INTERNAL REQUESTS ----------------
    public async Task<PaginatedList<GetAllEngineerRequestDto>> GetAllInternalRequestsAsync(
        InternalRequestFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // ── Role resolution ──────────────────────────────────────────────────
            var roles   = CurrentUser.Roles;
            var isAdmin = roles.Any(r =>
                r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase) ||
                r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

            Engineer? currentEngineer = null;
            List<Guid> teamLeadDeptIds = new();

            if (!isAdmin)
            {
                currentEngineer = await _db.Engineers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId!), cancellationToken);

                if (currentEngineer is null)
                    return new PaginatedList<GetAllEngineerRequestDto>(
                        new List<GetAllEngineerRequestDto>(), 0, filter.PageIndex, filter.PageSize);

                // Departments where the current engineer is team lead (via EngineerDepartments)
                teamLeadDeptIds = await (from ed in _db.EngineerDepartments
                                         join role in _db.Roles on ed.RoleId equals role.Id
                                         where ed.EngineerId == currentEngineer.Id
                                               && role.Name == RoleNames.Teamleadengineer
                                         select ed.DepartmentId)
                                        .ToListAsync(cancellationToken);

                // Fallback: legacy DepartmentId + global role assignment
                if (!teamLeadDeptIds.Any() && currentEngineer.DepartmentId.HasValue)
                {
                    var isTeamLeadViaRoles = await (from ur in _db.UserRoles
                                                    join role in _db.Roles on ur.RoleId equals role.Id
                                                    where ur.UserId == currentEngineer.ApplicationUserId
                                                          && role.Name == RoleNames.Teamleadengineer
                                                    select role.Id).AnyAsync(cancellationToken);
                    if (isTeamLeadViaRoles)
                        teamLeadDeptIds.Add(currentEngineer.DepartmentId.Value);
                }
            }

            // ── Base query ───────────────────────────────────────────────────────
            var query = _db.EngineerRequests
                .Include(r => r.Department)
                .Include(r => r.Priority)
                .Include(r => r.Status)
                .Include(r => r.Engineer)
                    .ThenInclude(e => e.Department)
                .Include(r => r.assignTo)
                    .ThenInclude(e => e.Department)
                .Include(r => r.EngineerRequestNotes)
                    .ThenInclude(n => n.EngineerRequestAttachments)
                .Include(r => r.EngineerRequestNotes)
                    .ThenInclude(n => n.Engineer)
                .Include(r => r.EngineerRequestActivites)
                    .ThenInclude(a => a.Engineer)
                .Include(r => r.EngineerRequestActivites)
                    .ThenInclude(a => a.Status)
                .Include(r => r.EngineerRequestAttachments)
                // The answers to the receiving department's special fields. Without these the
                // list returned empty arrays for requests that do carry them, and the client had
                // to re-fetch every row by id just to see the data it had just submitted.
                .Include(r => r.SpecialFieldValues)
                    .ThenInclude(v => v.DepartmentSpecialField)
                        .ThenInclude(psf => psf!.SpecialField)
                .Include(r => r.SpecialFieldItems)
                    .ThenInclude(i => i.ConstructionItem)
                        .ThenInclude(c => c!.Units)
                .Include(r => r.SpecialFieldListItems)
                    .ThenInclude(i => i.DepartmentSpecialField)
                        .ThenInclude(psf => psf!.SpecialField)
                .AsSplitQuery()
                .AsNoTracking()
                .Where(r => !r.IsDeleted && r.RequestType == "InternalRequest");

            // ── Role-based visibility ────────────────────────────────────────────
            if (!isAdmin)
            {
                var engineerId = currentEngineer!.Id;

                if (teamLeadDeptIds.Any())
                {
                    // Team lead: all requests in their departments
                    query = query.Where(r =>
                        r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value));
                }
                else
                {
                    // Office engineer (or any non-admin non-lead): own requests + assigned to them
                    query = query.Where(r =>
                        r.EngineerId == engineerId || r.assignToId == engineerId);
                }
            }

            // ── Explicit filters (applied on top of visibility) ─────────────────
            if (filter.DepartmentId.HasValue && filter.DepartmentId.Value != Guid.Empty)
                query = query.Where(r => r.DepartmentId == filter.DepartmentId.Value);

            if (filter.BranchId.HasValue && filter.BranchId.Value != Guid.Empty)
                query = query.Where(r => r.Department != null && r.Department.BranchId == filter.BranchId.Value);

            if (filter.StatusId.HasValue && filter.StatusId.Value != Guid.Empty)
                query = query.Where(r => r.StatusId == filter.StatusId.Value);

            if (filter.PriorityId.HasValue && filter.PriorityId.Value != Guid.Empty)
                query = query.Where(r => r.PriorityId == filter.PriorityId.Value);

            if (filter.RequestedById.HasValue && filter.RequestedById.Value != Guid.Empty)
                query = query.Where(r => r.EngineerId == filter.RequestedById.Value);

            if (filter.AssignedToId.HasValue && filter.AssignedToId.Value != Guid.Empty)
                query = query.Where(r => r.assignToId == filter.AssignedToId.Value);

            if (filter.FromDate.HasValue)
                query = query.Where(r => r.CreatedDate >= filter.FromDate.Value);

            if (filter.ToDate.HasValue)
                query = query.Where(r => r.CreatedDate <= filter.ToDate.Value);

            if (!string.IsNullOrWhiteSpace(filter.Search))
                query = query.Where(r =>
                    (r.RequestTitle != null && r.RequestTitle.Contains(filter.Search)) ||
                    (r.Descreption  != null && r.Descreption.Contains(filter.Search)));

            query = string.IsNullOrWhiteSpace(filter.Sort)
                ? query.OrderByDescending(r => r.CreatedDate)
                : query.OrderByDynamic(filter.Sort, filter.Descending);

            var totalCount = await query.CountAsync(cancellationToken);

            if (totalCount == 0)
                return new PaginatedList<GetAllEngineerRequestDto>(
                    new List<GetAllEngineerRequestDto>(), 0, filter.PageIndex, filter.PageSize);

            var requests = await query
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync(cancellationToken);

            var dtos = _mapper.Map<List<GetAllEngineerRequestDto>>(requests);
            dtos.ForEach(d => d.RequestType = "InternalRequest");

            return new PaginatedList<GetAllEngineerRequestDto>(
                dtos, totalCount, filter.PageIndex, filter.PageSize);
        }
        catch (Exception)
        {
            return new PaginatedList<GetAllEngineerRequestDto>(
                new List<GetAllEngineerRequestDto>(), 0, filter.PageIndex, filter.PageSize);
        }
    }

    // ---------------- GET BY ID ----------------
    public async Task<GetAllEngineerRequestDto> GetEngineerRequestByIdAsync(Guid requestId)
    {
        var query = _db.EngineerRequests
            .Include(r => r.Project)
            .Include(r => r.Department)
            .Include(r => r.Priority)
            .Include(r => r.Status)
            .Include(r => r.Engineer)
                .ThenInclude(e => e.Department)
            .Include(r => r.assignTo)
                .ThenInclude(e => e.Department)
            .Include(r => r.EngineerRequestNotes)
                .ThenInclude(n => n.EngineerRequestAttachments)
            .Include(r => r.EngineerRequestNotes)
                .ThenInclude(n => n.Engineer)
            .Include(r => r.EngineerRequestAttachments)
            .Include(r => r.EngineerRequestActivites)
                .ThenInclude(a => a.Engineer)
            .Include(r => r.EngineerRequestActivites)
                .ThenInclude(a => a.Status)
            .Include(r => r.SpecialFieldValues)
                .ThenInclude(v => v.DepartmentSpecialField)
                    .ThenInclude(psf => psf.SpecialField)
            .Include(r => r.SpecialFieldItems)
                .ThenInclude(i => i.ConstructionItem)
                    .ThenInclude(c => c.Units)
            .Include(r => r.SpecialFieldListItems)
                .ThenInclude(i => i.DepartmentSpecialField)
                    .ThenInclude(psf => psf.SpecialField)
            .Include(r => r.PurchaseReceipts)
                .ThenInclude(rc => rc.ReceivedBy)
            .Where(r => r.Id == requestId)
            .AsSplitQuery();

        var scopedQuery = await ApplyEngineerRequestVisibilityAsync(query, default);
        var request = await scopedQuery.FirstOrDefaultAsync();

        if (request is null) return null!;

        var dto = _mapper.Map<GetAllEngineerRequestDto>(request);

        // Manually populate goods receipt fields (not covered by Mapster auto-map)
        dto.Receipts = request.PurchaseReceipts?
            .OrderByDescending(rc => rc.ReceiptDate)
            .Select(MapReceiptToDto)
            .ToList() ?? new();

        return dto;
    }

    // ---------------- CHECK IF ENGINEER IS MANAGER ----------------
    public async Task<bool> IsEngineerManagerOfDepartmentAsync(Guid engineerId, Guid departmentId)
    {
        var teamleadRoleName = RoleNames.Teamleadengineer;

        // Check via EngineerDepartments (multi-department role assignment)
        var isTeamLeadViaDeptRole = await _db.EngineerDepartments
            .AnyAsync(ed => ed.EngineerId == engineerId
                         && ed.DepartmentId == departmentId
                         && ed.Role != null && ed.Role.Name == teamleadRoleName);

        if (isTeamLeadViaDeptRole) return true;

        // Fallback: check via legacy DepartmentId + global UserRoles
        var isTeamLead = await (from eng in _db.Engineers
                                join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                                join role in _db.Roles on userRole.RoleId equals role.Id
                                where eng.Id == engineerId && eng.DepartmentId == departmentId && role.Name == teamleadRoleName
                                select eng.Id)
                    .AnyAsync();

        return isTeamLead;
    }

    // ---------------- TAKE ACTION ON REQUEST ----------------
    public async Task<GenericResponse> TakeActionOnRequestAsync(Guid requestId, Guid currentUserId, TakeActionRequestDto actionDto)
    {

        var request = await _db.EngineerRequests
            .Include(r => r.EngineerRequestNotes)
            .Include(x=>x.Engineer).ThenInclude(x=>x.ApplicationUser)
            .Include(r => r.assignTo)
            .Include(r => r.Status)
            .Include(r => r.Department)
            .FirstOrDefaultAsync(r => r.Id == requestId);


        var currentEngineerId = await _db.Engineers
            .Where(e => e.ApplicationUserId == currentUserId)
            .Select(e => e.Id)
            .FirstOrDefaultAsync();

        if (request is null)
            return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.RequestNotFound]);

        // Rejected requests are final — no further actions allowed
        if (request.Status.Is(StatusKinds.Rejected))
            return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.RequestRejectedCannotAction]);

        // ── Requests still inside a workflow ─────────────────────────────────
        // While a request is sitting at a stage, that stage decides the status, so the caller
        // sends approve/return/reject instead of a target statusId.
        //
        // This only applies while the workflow is actually running. Completing the final stage
        // clears CurrentStageId, so from that point the request falls through to the ordinary
        // behaviour below and the department it was handed to can assign it, set a timeline and
        // move it through its own statuses — which is the whole point of routing it there.
        // Reopen is the one workflow action for a request that has LEFT its stages: it is how the
        // department holding a finished request sends it back for another review. Routed before the
        // CurrentStageId gate below, because having no current stage is its precondition.
        if (WorkflowActions.Is(actionDto.actionType, WorkflowActions.Reopen))
        {
            if (!request.WorkflowId.HasValue)
                return GenericResponse.FailureResult("This request does not follow a workflow, so there is nothing to reopen.");

            // A receipt the site engineer already confirmed closed this request's delivery. Putting
            // it back under review would re-open quantities that have been signed for as received,
            // so the goods-receipt dispute path has to be used instead.
            var hasConfirmedReceipt = await _db.PurchaseRequestReceipts
                .AnyAsync(x => x.EngineerRequestId == request.Id && x.IsConfirmed);
            if (hasConfirmedReceipt)
                return GenericResponse.FailureResult("This request's delivery has already been confirmed received, so it cannot be reopened.");

            return await TakeWorkflowActionAsync(request, currentEngineerId, actionDto);
        }

        if (request.CurrentStageId.HasValue)
        {
            if (WorkflowActions.IsWorkflowAction(actionDto.actionType))
                return await TakeWorkflowActionAsync(request, currentEngineerId, actionDto);

            // Letting a raw statusId through here would let someone skip stages, which is exactly
            // what "requests must pass through the stages sequentially" forbids.
            if (actionDto.statusId.HasValue && actionDto.statusId.Value != request.StatusId)
                return GenericResponse.FailureResult(
                    "This request follows a configured workflow. Send actionType 'approve', 'return' or 'reject' instead of a status.");
        }

        // Get department manager
        var departmentId = request.DepartmentId;
        if (!departmentId.HasValue)
            return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.RequestNoDepartment]);

        // Check if department has a team lead
        bool departmentHasTeamLead = await DepartmentHasTeamLeadAsync(departmentId.Value);

        // Check if current user is a team lead for this request's department (via EngineerDepartments or legacy)
        var isManager = await _db.EngineerDepartments
            .AnyAsync(ed => ed.EngineerId == currentEngineerId
                         && ed.DepartmentId == departmentId.Value
                         && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer);
        if (!isManager)
        {
            isManager = await (from eng in _db.Engineers
                               join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                               join role in _db.Roles on userRole.RoleId equals role.Id
                               where eng.DepartmentId == departmentId.Value && role.Name == RoleNames.Teamleadengineer && eng.ApplicationUserId == currentUserId
                               select eng.Id)
                       .AnyAsync();
        }

        var isAssigned = request.assignToId.HasValue && request.assignToId.Value == currentEngineerId;

        // If assignToId is set
        if (request.assignToId.HasValue && request.assignToId.Value != Guid.Empty)
        {
            if (departmentHasTeamLead)
            {
                // If department has a team lead, only assigned user or team lead can take action
                if (!isManager && !isAssigned)
                    return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.Unauthorized]);
            }
            else
            {
                // No team lead: only assigned user can take action
                if (!isAssigned)
                    return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.Unauthorized]);
            }
        }
        else if (departmentHasTeamLead)
        {
            // If department has a team lead, only team lead can take action
            if (!isManager)
                return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.Unauthorized]);
        }
        else
        {
            // If no team lead and no assignment, allow any engineer in the department to take action
            var isEngineerInDepartment = await _db.EngineerDepartments.AnyAsync(ed => ed.EngineerId == currentEngineerId && ed.DepartmentId == departmentId.Value)
                || await _db.Engineers.AnyAsync(e => e.ApplicationUserId == currentUserId && e.DepartmentId == departmentId.Value);
            if (!isEngineerInDepartment)
                return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.Unauthorized]);
        }

        // Track previous status and assignment for activity
        var previousStatusId = request.StatusId;
        var previousAssignedId = request.assignToId;
        bool assignmentChanged = false;

        // If manager, allow assignment
        if (isManager && actionDto.assignToId.HasValue)
        {
            request.assignToId = actionDto.assignToId.Value;
            
            // Create activity for assignment
            if (previousAssignedId != actionDto.assignToId.Value)
            {
                assignmentChanged = true;
                var assignActivity = new EngineerRequestActivite
                {
                    EngineerRequestId = request.Id,
                    EngineerId = currentEngineerId,
                    StatusId = request.StatusId,
                    ActionType = EngineerRequestActionType.Assigned.ToString()
                };
                await _db.EngineerRequestActivites.AddAsync(assignActivity);
            }
        }
        // If assigned engineer, do not allow assignment change
        else if (isAssigned && actionDto.assignToId.HasValue && actionDto.assignToId.Value != currentEngineerId)
        {
            // Assigned engineer cannot reassign
            return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.CannotReassign]);
        }
        // Department without team lead: auto-assign the request to the engineer taking action
        else if (!departmentHasTeamLead && !isAssigned
            && (!request.assignToId.HasValue || request.assignToId.Value == Guid.Empty))
        {
            request.assignToId = currentEngineerId;
            assignmentChanged = true;
            var assignActivity = new EngineerRequestActivite
            {
                EngineerRequestId = request.Id,
                EngineerId = currentEngineerId,
                StatusId = request.StatusId,
                ActionType = EngineerRequestActionType.Assigned.ToString()
            };
            await _db.EngineerRequestActivites.AddAsync(assignActivity);
        }

        // Update status, note, and note date
        if (actionDto.statusId.HasValue && actionDto.statusId.Value != previousStatusId)
        {
            request.StatusId = actionDto.statusId.Value;
            
            // Create activity for status change
            var statusActivity = new EngineerRequestActivite
            {
                EngineerRequestId = request.Id,
                EngineerId = currentEngineerId,
                StatusId = actionDto.statusId.Value,
                ActionType = EngineerRequestActionType.StatusChanged.ToString()
            };
            await _db.EngineerRequestActivites.AddAsync(statusActivity);
        }

        //if (isAssigned && request.timeDuration != actionDto.timeDuration.Value)
        //{
        //    return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.TimeDurationMismatch]);
        //}

        bool timelineSet = actionDto.timeDuration.HasValue && actionDto.timeDuration != 0;
        if (timelineSet)
        {
            request.timeDuration = actionDto.timeDuration!.Value;

            if (actionDto.startDate.HasValue)
                request.startDate = actionDto.startDate.Value;

            // Block endDate change if delivery date has already been confirmed
            if (request.IsDeliveryDateConfirmed && actionDto.endDate != request.endDate)
                return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.DeliveryDateAlreadyConfirmed]);

            request.endDate = actionDto.endDate;
        }

        // Auto-advance to InProgress when engineer is assigned OR timeline is set,
        // but only if the request is still in New status (don't downgrade from a later state).
        //
        // Skipped for workflow-driven requests: their status is owned by the current stage, so
        // flipping it here would leave the request showing a status its stage does not map to.
        // Assigning someone within a stage is fine — it just must not move the status.
        if ((assignmentChanged || timelineSet) && !request.CurrentStageId.HasValue)
        {
            var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);
            if (request.StatusId == s.New)
            {
                request.StatusId = s.InProgress;
                var autoActivity = new EngineerRequestActivite
                {
                    EngineerRequestId = request.Id,
                    EngineerId        = currentEngineerId,
                    StatusId          = s.InProgress,
                    ActionType        = EngineerRequestActionType.StatusChangedAuto.ToString()
                };
                await _db.EngineerRequestActivites.AddAsync(autoActivity);
            }
        }

        if (actionDto.EngineerRequestNotes != null && actionDto.EngineerRequestNotes.Any())
        {
            foreach (var noteDto in actionDto.EngineerRequestNotes)
            {
                var newNote = _mapper.Map<EngineerRequestNotes>(noteDto);
                newNote.EngineerRequestId = request.Id;
                newNote.EngineerId = currentEngineerId;

                // Handle attachments for the new note
                if (noteDto.Attachments != null && noteDto.Attachments.Any())
                {
                    var uploaded = await _storageService.UploadFiles(noteDto.Attachments.ToList());
                    newNote.EngineerRequestAttachments = uploaded?.Select(f => new EngineerRequestAttachment
                    {
                        Key = f.Key,
                        FileName = f.FileName,
                        Extension = f.Extension,
                        FileSize = f.FileSize,
                        Url = f.Url
                    }).ToList();
                }

                await _db.EngineerRequestNotes.AddAsync(newNote);
            }
        }

        // Save received quantities — only when the request is awaiting site engineer receipt confirmation
        if (request.NeedsReceiptConfirmation && actionDto.SpecialFieldItems != null && actionDto.SpecialFieldItems.Any())
        {
            // Load all of the request's special field item rows (not just the ones filtered by submitted
            // ids) so we can match by row Id or, when unambiguous, by ConstructionItemId — see
            // ApplySpecialFieldItemReceivedQuantities for the matching rules.
            var dbItems = await _db.EngineerRequestSpecialFieldItems
                .Where(i => i.EngineerRequestId == requestId)
                .ToListAsync();

            var unresolved = ApplySpecialFieldItemReceivedQuantities(dbItems, actionDto.SpecialFieldItems);
            if (unresolved.Count > 0)
            {
                return GenericResponse.FailureResult(
                    $"Item(s) {string.Join(", ", unresolved)} were not found on this request.");
            }
        }

        await _db.SaveChangesAsync();

        // Send notifications
        if (isManager && request.EngineerId.HasValue && request.Engineer?.ApplicationUserId != Guid.Empty)
        {
            // Notify the request creator that team lead took action
            await _notificationService.SendNotificationToUserAsync(
                request.Engineer.ApplicationUserId,
                _localizer.Bilingual(SharedResourcesKeys.NotificationRequestUpdatedTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationRequestUpdatedBody),
                request.Id);
        }

        // Only notify when assignment actually changed (new assignment or reassignment), and not
        // when the actor assigned it to themselves — a lead taking the work, or a member of a
        // lead-less department picking it up by acting on it.
        if (assignmentChanged && request.assignToId.HasValue && request.assignToId.Value != currentEngineerId)
        {
            var assignEngineer = await _db.Engineers
            .FirstOrDefaultAsync(r => r.Id == request.assignToId);
            // Notify the engineer who was assigned
            await _notificationService.SendNotificationToUserAsync(
                assignEngineer.ApplicationUserId,
                _localizer.Bilingual(SharedResourcesKeys.NotificationAssignedTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationAssignedBody),
                request.Id);
        }

        // If the current user is the assigned engineer and not the team lead. The !isManager check
        // matters now that a lead can assign a request to themselves: without it the creator got
        // two pushes for one action — "team lead updated" above and "assignee updated" here.
        if (isAssigned && !isManager && request.EngineerId.HasValue)
        {
            var creator = await _db.Engineers
                .Where(e => e.Id == request.EngineerId.Value)
                .Select(e => e.ApplicationUserId)
                .FirstOrDefaultAsync();

            // Notify the request creator that assigned engineer took action
            await _notificationService.SendNotificationToUserAsync(
                creator,
                _localizer.Bilingual(SharedResourcesKeys.NotificationAssignedUpdateTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationAssignedUpdateBody),
                request.Id);
        }

        // Notify request creator if status was changed to Missing Information
        if (actionDto.statusId.HasValue)
        {
            var newStatus = await _db.Statuses.FindAsync(request.StatusId);
            if (newStatus.Is(StatusKinds.PendingInfo)
                && request.EngineerId.HasValue)
            {
                var creatorAppUserId = request.Engineer?.ApplicationUserId ?? Guid.Empty;
                if (creatorAppUserId != Guid.Empty)
                {
                    await _notificationService.SendNotificationToUserAsync(
                        creatorAppUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationMissingInfoTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationMissingInfoBody),
                        request.Id);
                }
            }

            // When office engineer sets status to completed/confirmed → require site engineer receipt confirmation
            // Only applies to departments that have RequiresGoodsReceipt enabled (e.g. Procurement)
            if (newStatus.Is(StatusKinds.Completed)
                && request.EngineerId.HasValue
                && request.Department != null && request.Department.RequiresGoodsReceipt)
            {
                request.NeedsReceiptConfirmation = true;
                await _db.SaveChangesAsync();

                var creatorAppUserId = request.Engineer?.ApplicationUserId ?? Guid.Empty;
                if (creatorAppUserId != Guid.Empty)
                {
                    await _notificationService.SendNotificationToUserAsync(
                        creatorAppUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationReceiptRequiredTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationReceiptRequiredBody),
                        request.Id);
                }
            }
        }

        return GenericResponse.SuccessResult(_localizer[SharedResourcesKeys.ActionTakenSuccess]);
    }

    // ---------------- WORKFLOW ACTIONS ----------------

    /// <summary>
    /// Approve / return / reject a stage. The engine owns the rules and the authorization; this
    /// applies the resulting transition, logs it, and notifies whoever the request now waits on.
    /// </summary>
    private async Task<GenericResponse> TakeWorkflowActionAsync(
        EngineerRequest request,
        Guid currentEngineerId,
        TakeActionRequestDto actionDto)
    {
        var comments = actionDto.comments
            ?? actionDto.EngineerRequestNotes?.FirstOrDefault()?.note;

        var prepared = await _workflow.PrepareTransitionAsync(
            request, actionDto.actionType!, actionDto.toStageId, comments);

        if (prepared.IsError)
            return GenericResponse.FailureResult(prepared.FirstError.Description);

        var transition = prepared.Value;
        _workflow.Apply(request, transition);

        await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
        {
            EngineerRequestId = request.Id,
            EngineerId        = currentEngineerId,
            FromStatusId      = transition.FromStatusId,
            StatusId          = transition.ToStatusId,
            FromStageId       = transition.FromStageId,
            ToStageId         = transition.ToStageId,
            ActionType        = transition.ActivityType,
            Comments          = transition.Comments
        });

        // One row per stage the request passed straight over, so the timeline accounts for the
        // jump instead of showing an unexplained gap between stage 1 and stage 3.
        foreach (var skipped in transition.SkippedStages)
        {
            await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
            {
                EngineerRequestId = request.Id,
                EngineerId        = currentEngineerId,
                FromStatusId      = transition.FromStatusId,
                StatusId          = transition.ToStatusId,
                FromStageId       = transition.FromStageId,
                ToStageId         = skipped.StageId,
                ActionType        = WorkflowActivityTypes.StageSkipped,
                Comments          = $"{skipped.NameEn ?? $"Stage {skipped.Sequence}"}: {skipped.Reason}"
            });
        }

        // Completion in a goods-receipt department hands over to the site engineer exactly as the
        // old "office engineer marks complete" path did.
        if (transition.TriggersGoodsReceipt && request.EngineerId.HasValue)
            request.NeedsReceiptConfirmation = true;

        // Reopening undoes completion, so it has to undo the handoff completion set up. The site
        // engineer is being asked to receive quantities that are the very thing going back under
        // review, so leaving the flag on would keep the request on their receipt list while a
        // reviewer changes the numbers underneath them. Earlier receipt rows stay as history —
        // they are the evidence of what was actually delivered and why this is being reopened.
        if (transition.IsReopen)
            request.NeedsReceiptConfirmation = false;

        // The request moved department, so whoever it was assigned to in the previous stage is no
        // longer the right owner. Clearing it puts it in the new department's queue unassigned.
        if (transition.ToDepartmentId != transition.FromDepartmentId)
        {
            request.assignToId = null;
        }
        else if (!request.assignToId.HasValue || request.assignToId.Value == Guid.Empty)
        {
            // A department with no team lead has nobody to distribute work, so its stage shows to
            // every member. Whoever acts first takes it — the same claim-by-acting rule the
            // non-workflow path has always applied, so a lead-less department is not a dead end.
            // Only when the request stays in this department: if it has just moved on, the next
            // department's queue must stay unassigned.
            var stageDepartmentId = transition.ToDepartmentId ?? transition.FromDepartmentId;
            if (stageDepartmentId.HasValue
                && !await DepartmentHasTeamLeadAsync(stageDepartmentId.Value))
            {
                request.assignToId = currentEngineerId;

                await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
                {
                    EngineerRequestId = request.Id,
                    EngineerId        = currentEngineerId,
                    StatusId          = request.StatusId,
                    ActionType        = EngineerRequestActionType.Assigned.ToString()
                });
            }
        }

        // Any item adjustments made in a review stage are now settled — record who they belong to.
        await _db.SaveChangesAsync();

        await NotifyWorkflowTransitionAsync(request, transition);

        return GenericResponse.SuccessResult(
            transition.IsCompletion ? "Request completed."
            : transition.IsReopen ? "Request reopened — it is back under review."
            : transition.IsRejection ? "Request rejected."
            : transition.IsInfoRequest ? "Sent back to the requester for the missing information."
            : transition.ActivityType == WorkflowActivityTypes.StageReturned
                ? "Request returned to an earlier stage."
                : "Stage approved — the request has moved to the next stage.");
    }

    /// <summary>
    /// Tells the people a transition actually affects: the request's creator always, plus the
    /// department the request has just landed in (so the next stage knows it has work).
    /// </summary>
    private async Task NotifyWorkflowTransitionAsync(EngineerRequest request, WorkflowTransition transition)
    {
        try
        {
            var creatorUserId = request.Engineer?.ApplicationUserId ?? Guid.Empty;
            if (creatorUserId != Guid.Empty)
            {
                // An information request is aimed squarely at the requester and has to say what is
                // missing, so it gets the missing-info wording and carries the reviewer's comment.
                if (transition.IsInfoRequest)
                {
                    await _notificationService.SendNotificationToUserAsync(
                        creatorUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationMissingInfoTitle),
                        transition.Comments ?? _localizer.Bilingual(SharedResourcesKeys.NotificationMissingInfoBody),
                        request.Id);
                }
                else
                {
                    await _notificationService.SendNotificationToUserAsync(
                        creatorUserId,
                        _localizer.Bilingual(SharedResourcesKeys.NotificationRequestUpdatedTitle),
                        _localizer.Bilingual(SharedResourcesKeys.NotificationRequestUpdatedBody), request.Id);
                }
            }

            // Nothing else to tell: the request is finished, dead, or parked with the requester.
            if (transition.IsCompletion || transition.IsRejection || transition.IsInfoRequest) return;
            if (transition.ToDepartmentId is null || transition.ToDepartmentId == transition.FromDepartmentId) return;

            // Prefer the next department's team lead; with no lead, tell everyone in it.
            var leadUserIds = await ResolveDepartmentNotificationRecipientsAsync(transition.ToDepartmentId);

            foreach (var userId in leadUserIds)
            {
                await _notificationService.SendNotificationToUserAsync(
                    userId,
                    _localizer.Bilingual(SharedResourcesKeys.NotificationNewRequestTitle),
                    _localizer.Bilingual(SharedResourcesKeys.NotificationNewRequestBody),
                    request.Id);
            }
        }
        catch (Exception ex)
        {
            // A failed push must never undo an approval that is already committed.
            _logger.LogError(ex, "Workflow transition notification failed for request {RequestId}", request.Id);
        }
    }

    public async Task<ErrorOr<RequestWorkflowStateDto>> GetRequestWorkflowStateAsync(
        Guid requestId, CancellationToken cancellationToken = default)
    {
        var query = _db.EngineerRequests
            .Include(r => r.EngineerRequestActivites).ThenInclude(a => a.Engineer)
            .Where(r => r.Id == requestId)
            .AsSplitQuery();

        var scoped = await ApplyEngineerRequestVisibilityAsync(query, cancellationToken);
        var request = await scoped.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.RequestNotFound]);

        var history = (request.EngineerRequestActivites ?? new List<EngineerRequestActivite>())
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

    // ---------------- COST CONTROL / FINANCE ITEM REVIEW ----------------

    /// <summary>
    /// What the review screen needs per line: what was asked for, what this project has already
    /// received, and the current review state. BOQ figures are null until a BOQ module exists.
    /// </summary>
    public async Task<ErrorOr<RequestItemReviewSummaryDto>> GetItemReviewContextAsync(
        Guid requestId, CancellationToken cancellationToken = default)
    {
        var query = _db.EngineerRequests
            .Include(r => r.SpecialFieldItems).ThenInclude(i => i.ConstructionItem).ThenInclude(c => c!.Units)
            .Include(r => r.SpecialFieldItems).ThenInclude(i => i.ApprovedConstructionItem).ThenInclude(c => c!.Units)
            .Include(r => r.SpecialFieldItems).ThenInclude(i => i.AdjustedBy)
            .Include(r => r.SpecialFieldListItems).ThenInclude(i => i.DepartmentSpecialField).ThenInclude(d => d!.SpecialField)
            .Include(r => r.SpecialFieldListItems).ThenInclude(i => i.AdjustedBy)
            .Where(r => r.Id == requestId)
            .AsSplitQuery();

        var scoped = await ApplyEngineerRequestVisibilityAsync(query, cancellationToken);
        var request = await scoped.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.RequestNotFound]);

        var items = new List<RequestItemReviewContextDto>();

        // Picker-based items carry a ConstructionItemId, so "previously purchased" can be summed
        // per item across the project's earlier requests.
        // Keyed by the item that would actually be ordered, so a substituted line is totalled
        // against the substitute rather than the material the review rejected.
        var constructionItemIds = (request.SpecialFieldItems ?? new List<EngineerRequestSpecialFieldItem>())
            .Select(i => i.EffectiveConstructionItemId).Distinct().ToList();

        var previouslyPurchased = await GetPreviouslyPurchasedAsync(
            request.ProjectId, request.Id, constructionItemIds, cancellationToken);

        foreach (var i in request.SpecialFieldItems ?? new List<EngineerRequestSpecialFieldItem>())
        {
            items.Add(new RequestItemReviewContextDto
            {
                ItemId = i.Id,
                ItemSource = "SpecialFieldItem",
                ConstructionItemId = i.ConstructionItemId,
                ItemCode = i.ConstructionItem?.ItemCode,
                NameEn = i.ConstructionItem?.nameEn,
                NameAr = i.ConstructionItem?.nameAr,
                Unit = i.ConstructionItem?.Units?.FirstOrDefault()?.nameEn,
                RequestedQuantity = i.Quantity,
                PreviouslyPurchasedQuantity = previouslyPurchased.TryGetValue(i.EffectiveConstructionItemId, out var qty) ? qty : 0,
                BoqQuantity = null,            // no BOQ module yet — see RequestItemReviewContextDto
                BoqRemainingQuantity = null,
                ApprovedQuantity = i.ApprovedQuantity,
                IsExcluded = i.IsExcluded,
                ExclusionReason = i.ExclusionReason,
                AdjustedByName = i.AdjustedBy == null ? null : $"{i.AdjustedBy.nameEn} / {i.AdjustedBy.nameAr}",
                AdjustedAt = i.AdjustedAt,
                EffectiveQuantity = i.EffectiveQuantity,

                ApprovedConstructionItemId = i.ApprovedConstructionItemId,
                ApprovedItemCode = i.ApprovedConstructionItem?.ItemCode,
                ApprovedNameEn = i.ApprovedConstructionItem?.nameEn,
                ApprovedNameAr = i.ApprovedConstructionItem?.nameAr,
                ApprovedUnit = i.ApprovedConstructionItem?.Units?.FirstOrDefault()?.nameEn,
                SubstitutionReason = i.SubstitutionReason,
                IsSubstituted = i.ApprovedConstructionItemId.HasValue,

                EffectiveConstructionItemId = i.EffectiveConstructionItemId,
                EffectiveItemCode = (i.ApprovedConstructionItem ?? i.ConstructionItem)?.ItemCode,
                EffectiveNameEn = (i.ApprovedConstructionItem ?? i.ConstructionItem)?.nameEn,
                EffectiveNameAr = (i.ApprovedConstructionItem ?? i.ConstructionItem)?.nameAr,
                EffectiveUnit = (i.ApprovedConstructionItem ?? i.ConstructionItem)?.Units?.FirstOrDefault()?.nameEn
            });
        }

        // A list-group field stores ONE ROW PER CELL — a 4-column materials list with 2 materials
        // is 8 rows, grouped by (ListGroupKey, RowIndex). One review line is one material, so the
        // cells of a row have to be folded together: the quantity cell gives the quantity, the
        // others give the code, description and unit.
        var listRows = (request.SpecialFieldListItems ?? new List<EngineerRequestSpecialFieldListItem>())
            .GroupBy(i => new { Key = i.DepartmentSpecialField?.ListGroupKey ?? string.Empty, i.RowIndex });

        foreach (var row in listRows)
        {
            var cells = row.OrderBy(c => c.DepartmentSpecialField?.Order ?? 0).ToList();

            // The quantity cell is the one the review writes against, and the one goods receipt
            // already tracks ReceivedQuantity on, so it owns the line's identity and state.
            var quantityCell = PickListCell(cells, ListCellRole.Quantity) ?? cells[0];
            var requested = int.TryParse(quantityCell.value, out var parsed) ? parsed : 0;

            items.Add(new RequestItemReviewContextDto
            {
                ItemId = quantityCell.Id,
                ItemSource = "SpecialFieldListItem",
                ListGroupKey = row.Key.Key,
                RowIndex = row.Key.RowIndex,

                ItemCode = PickListCell(cells, ListCellRole.Code)?.value,
                NameEn = PickListCell(cells, ListCellRole.Description)?.value,
                NameAr = PickListCell(cells, ListCellRole.Description)?.value,
                Unit = PickListCell(cells, ListCellRole.Unit)?.value,

                // What the review substituted, read off the same cells.
                ApprovedItemCode = PickListCell(cells, ListCellRole.Code)?.ApprovedValue,
                ApprovedNameEn = PickListCell(cells, ListCellRole.Description)?.ApprovedValue,
                ApprovedNameAr = PickListCell(cells, ListCellRole.Description)?.ApprovedValue,
                ApprovedUnit = PickListCell(cells, ListCellRole.Unit)?.ApprovedValue,
                SubstitutionReason = cells.Select(c => c.SubstitutionReason).FirstOrDefault(r => r is not null),
                IsSubstituted = cells.Any(c => c.ApprovedValue is not null),

                EffectiveItemCode = PickListCell(cells, ListCellRole.Code)?.EffectiveValue,
                EffectiveNameEn = PickListCell(cells, ListCellRole.Description)?.EffectiveValue,
                EffectiveNameAr = PickListCell(cells, ListCellRole.Description)?.EffectiveValue,
                EffectiveUnit = PickListCell(cells, ListCellRole.Unit)?.EffectiveValue,

                RequestedQuantity = requested,
                // No catalogue item to total a purchase history against.
                PreviouslyPurchasedQuantity = 0,
                BoqQuantity = null,
                BoqRemainingQuantity = null,

                ApprovedQuantity = quantityCell.ApprovedQuantity,
                IsExcluded = quantityCell.IsExcluded,
                ExclusionReason = quantityCell.ExclusionReason,
                AdjustedByName = quantityCell.AdjustedBy == null
                    ? null
                    : $"{quantityCell.AdjustedBy.nameEn} / {quantityCell.AdjustedBy.nameAr}",
                AdjustedAt = quantityCell.AdjustedAt,
                EffectiveQuantity = quantityCell.IsExcluded ? 0 : quantityCell.ApprovedQuantity ?? requested,

                // Every cell verbatim. The role guesses above are a convenience for the standard
                // code/description/unit/quantity layout; a department can configure any columns it
                // likes, so this is the only complete answer and the client can render from it.
                Cells = cells.Select(c => new RequestItemCellDto
                {
                    CellId = c.Id,
                    FieldName = c.DepartmentSpecialField?.SpecialField?.name,
                    FieldType = c.DepartmentSpecialField?.SpecialField?.fieldType,
                    Order = c.DepartmentSpecialField?.Order ?? 0,
                    Value = c.value,
                    IsQuantity = c.Id == quantityCell.Id,
                    ApprovedValue = c.ApprovedValue,
                    EffectiveValue = c.EffectiveValue
                }).ToList()
            });
        }

        return new RequestItemReviewSummaryDto
        {
            ItemCount = items.Count,
            AdjustedCount = items.Count(x => x.ApprovedQuantity.HasValue),
            ExcludedCount = items.Count(x => x.IsExcluded),
            SubstitutedCount = items.Count(x => x.IsSubstituted),
            Items = items.OrderBy(x => x.ItemSource).ThenBy(x => x.RowIndex ?? 0).ThenBy(x => x.NameEn).ToList()
        };
    }

    private enum ListCellRole { Quantity, Code, Description, Unit }

    /// <summary>
    /// Picks the cell of a list row that plays a given role, by field type first and then by name.
    /// Names are matched in English and Arabic because departments configure their own columns.
    /// Returns null when nothing matches — the caller falls back, and <c>Cells</c> always carries
    /// the raw truth regardless.
    /// </summary>
    private static EngineerRequestSpecialFieldListItem? PickListCell(
        List<EngineerRequestSpecialFieldListItem> cells, ListCellRole role)
    {
        static bool NameHas(EngineerRequestSpecialFieldListItem c, params string[] words)
        {
            var name = c.DepartmentSpecialField?.SpecialField?.name;
            if (string.IsNullOrWhiteSpace(name)) return false;
            var lower = name.Trim().ToLowerInvariant();
            return words.Any(w => lower.Contains(w));
        }

        static bool IsNumberField(EngineerRequestSpecialFieldListItem c)
            => string.Equals(c.DepartmentSpecialField?.SpecialField?.fieldType, "number",
                   StringComparison.OrdinalIgnoreCase);

        switch (role)
        {
            case ListCellRole.Quantity:
                // A numeric column is the strongest signal; fall back to the name.
                return cells.FirstOrDefault(c => IsNumberField(c) && NameHas(c, "qty", "quantity", "كمية"))
                    ?? cells.FirstOrDefault(IsNumberField)
                    ?? cells.FirstOrDefault(c => NameHas(c, "qty", "quantity", "كمية"));

            case ListCellRole.Code:
                return cells.FirstOrDefault(c => NameHas(c, "code", "كود", "رقم الصنف"));

            case ListCellRole.Unit:
                return cells.FirstOrDefault(c => NameHas(c, "unit", "measure", "uom", "وحدة"));

            case ListCellRole.Description:
                var described = cells.FirstOrDefault(c =>
                    NameHas(c, "description", "desc", "item name", "material", "وصف", "بيان", "اسم", "الصنف"));
                if (described is not null) return described;

                // Nothing named like a description: take the first text cell that is not already
                // doing another job, so the line at least has something readable on it.
                var code = PickListCell(cells, ListCellRole.Code);
                var unit = PickListCell(cells, ListCellRole.Unit);
                var qty = PickListCell(cells, ListCellRole.Quantity);
                return cells.FirstOrDefault(c => !IsNumberField(c)
                                              && c.Id != code?.Id
                                              && c.Id != unit?.Id
                                              && c.Id != qty?.Id);

            default:
                return null;
        }
    }

    /// <summary>
    /// Cost Control cutting quantities down and striking off undocumented lines. The requested
    /// quantity is never overwritten and no row is deleted, so the site engineer can still see
    /// what they asked for and what was cut.
    /// </summary>
    public async Task<ErrorOr<RequestItemReviewSummaryDto>> ReviewRequestItemsAsync(
        Guid requestId, ReviewRequestItemsDto dto, CancellationToken cancellationToken = default)
    {
        var request = await _db.EngineerRequests
            .Include(r => r.SpecialFieldItems)
            // ListGroupKey and the field type are needed to fold a row's cells together and to
            // find its quantity cell.
            .Include(r => r.SpecialFieldListItems)
                .ThenInclude(i => i.DepartmentSpecialField)
                    .ThenInclude(d => d!.SpecialField)
            .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.RequestNotFound]);

        var permitResult = await _workflow.EnsureCanAdjustItemsAsync(request, cancellationToken);
        if (permitResult.IsError) return permitResult.Errors;
        var permit = permitResult.Value;

        if (dto.Items is null || dto.Items.Count == 0)
            return Error.Validation("Review.NoItems", "No item adjustments were supplied.");

        var engineerId = await _db.Engineers
            .Where(e => e.ApplicationUserId == (CurrentUser.Id ?? Guid.Empty))
            .Select(e => (Guid?)e.Id)
            .FirstOrDefaultAsync(cancellationToken);

        // "Whoever cut it, fixes it." The holding department is editing a finished request, so it
        // may only touch rows it adjusted itself or that nobody has touched. A row a review stage
        // cut carries that stage's decision, and overwriting it here would let the department
        // quietly undo an approval — reopening is the way to change those.
        if (permit.IsDepartmentCorrection)
        {
            var blocked = await FindRowsAdjustedOutsideDepartmentAsync(
                request, dto.Items.Select(i => i.ItemId).ToList(), permit.DepartmentId, cancellationToken);

            if (blocked.Count > 0)
                return Error.Validation("Review.AdjustedByAnotherDepartment",
                    $"{blocked.Count} of the item(s) sent were adjusted by a review stage, not by this department. "
                    + "Reopen the request to change those, or leave them out of this edit.");
        }

        // Every catalogue item a review wants to substitute in, checked once rather than per line.
        var replacementIds = dto.Items
            .Where(i => i.ReplacementConstructionItemId.HasValue && i.ReplacementConstructionItemId != Guid.Empty)
            .Select(i => i.ReplacementConstructionItemId!.Value)
            .Distinct()
            .ToList();

        var knownReplacements = replacementIds.Count == 0
            ? new List<Guid>()
            : await _db.ConstructionItems
                .Where(c => replacementIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToListAsync(cancellationToken);

        var missingReplacements = replacementIds.Except(knownReplacements).ToList();
        if (missingReplacements.Count > 0)
            return Error.NotFound("Review.ReplacementItemNotFound",
                $"Replacement construction item(s) {string.Join(", ", missingReplacements)} do not exist.");

        var now = DateTimeHelper.Now;
        var unresolved = new List<Guid>();
        var adjusted = 0;
        var substituted = 0;

        foreach (var decision in dto.Items)
        {
            if (decision.IsExcluded && string.IsNullOrWhiteSpace(decision.ExclusionReason))
                return Error.Validation("Review.ReasonRequired",
                    "A reason is required for every item being excluded.");

            // Striking a line off and replacing its material are contradictory instructions, and
            // silently honouring one of them would hide the other from the requester.
            var wantsSubstitution = decision.ReplacementConstructionItemId.HasValue
                                 || (decision.Cells is { Count: > 0 });
            if (decision.IsExcluded && wantsSubstitution)
                return Error.Validation("Review.ExcludedAndSubstituted",
                    "An item cannot be excluded and replaced in the same review — choose one.");

            var item = request.SpecialFieldItems?.FirstOrDefault(i => i.Id == decision.ItemId);
            if (item is not null)
            {
                if (decision.Cells is { Count: > 0 })
                    return Error.Validation("Review.CellsNotApplicable",
                        "Cells may only be sent for a list-group line; a catalogue line is replaced with ReplacementConstructionItemId.");

                if (decision.ReplacementConstructionItemId.HasValue)
                {
                    var replacement = decision.ReplacementConstructionItemId.Value;

                    // Naming the item already on the line means "undo the substitution".
                    var newApproved = replacement == Guid.Empty || replacement == item.ConstructionItemId
                        ? (Guid?)null
                        : replacement;

                    if (newApproved != item.ApprovedConstructionItemId)
                    {
                        if (newApproved.HasValue && string.IsNullOrWhiteSpace(decision.SubstitutionReason))
                            return Error.Validation("Review.SubstitutionReasonRequired",
                                "A reason is required when replacing an item with another one.");

                        item.ApprovedConstructionItemId = newApproved;
                        item.SubstitutionReason = newApproved.HasValue ? decision.SubstitutionReason : null;
                        substituted++;
                    }
                }

                if (decision.ApprovedQuantity.HasValue)
                {
                    if (decision.ApprovedQuantity.Value < 0)
                        return Error.Validation("Review.NegativeQuantity",
                            "An approved quantity cannot be negative.");

                    // A review exists to cut a request down to what is approved, not to inflate it.
                    if (decision.ApprovedQuantity.Value > item.Quantity)
                        return Error.Validation("Review.AboveRequested",
                            $"Approved quantity ({decision.ApprovedQuantity}) cannot exceed the requested quantity ({item.Quantity}).");

                    item.ApprovedQuantity = decision.ApprovedQuantity.Value;
                }

                item.IsExcluded = decision.IsExcluded;
                item.ExclusionReason = decision.IsExcluded ? decision.ExclusionReason : null;
                item.AdjustedById = engineerId;
                item.AdjustedAt = now;
                adjusted++;
                continue;
            }

            var listItem = request.SpecialFieldListItems?.FirstOrDefault(i => i.Id == decision.ItemId);
            if (listItem is not null)
            {
                // The client sends the quantity cell's id (that is the ItemId review-context
                // hands out), but a decision is about the whole material, so it is applied to
                // every cell of the row. Excluding one cell and not its siblings would leave the
                // row half struck-off, and reading it back would depend on which cell you looked
                // at. Tolerant of any cell id, for the same reason.
                var rowGroupKey = listItem.DepartmentSpecialField?.ListGroupKey;
                var rowCells = (request.SpecialFieldListItems ?? new List<EngineerRequestSpecialFieldListItem>())
                    .Where(c => c.RowIndex == listItem.RowIndex
                             && c.DepartmentSpecialField?.ListGroupKey == rowGroupKey)
                    .ToList();

                if (rowCells.Count == 0) rowCells.Add(listItem);

                if (decision.ApprovedQuantity.HasValue)
                {
                    if (decision.ApprovedQuantity.Value < 0)
                        return Error.Validation("Review.NegativeQuantity",
                            "An approved quantity cannot be negative.");

                    // Compare against the quantity actually requested on this row, which lives on
                    // the numeric cell — not necessarily the cell whose id was sent.
                    var quantityCell = PickListCell(rowCells, ListCellRole.Quantity) ?? listItem;
                    var requested = int.TryParse(quantityCell.value, out var parsed) ? parsed : (int?)null;
                    if (requested.HasValue && decision.ApprovedQuantity.Value > requested.Value)
                        return Error.Validation("Review.AboveRequested",
                            $"Approved quantity ({decision.ApprovedQuantity}) cannot exceed the requested quantity ({requested}).");

                    // Only the quantity cell carries a quantity; the text cells stay as typed.
                    quantityCell.ApprovedQuantity = decision.ApprovedQuantity.Value;
                }

                // Replacing the material: the reviewer rewrites individual cells of the row — the
                // item code, the description, the unit. Each cell keeps what was submitted and
                // carries the substitute beside it.
                if (decision.Cells is { Count: > 0 })
                {
                    var strangers = decision.Cells
                        .Where(c => rowCells.All(rc => rc.Id != c.CellId))
                        .Select(c => c.CellId)
                        .ToList();

                    if (strangers.Count > 0)
                        return Error.Validation("Review.CellNotOnRow",
                            $"Cell(s) {string.Join(", ", strangers)} do not belong to the item being reviewed.");

                    var rowChanged = false;
                    foreach (var cellDecision in decision.Cells)
                    {
                        var cell = rowCells.First(rc => rc.Id == cellDecision.CellId);

                        // Blank, or the value already submitted, means "leave it as it was".
                        var newValue = string.IsNullOrWhiteSpace(cellDecision.Value)
                                    || cellDecision.Value.Trim() == (cell.value ?? string.Empty).Trim()
                            ? null
                            : cellDecision.Value.Trim();

                        if (newValue == cell.ApprovedValue) continue;

                        cell.ApprovedValue = newValue;
                        rowChanged = true;
                    }

                    if (rowChanged)
                    {
                        if (rowCells.Any(c => c.ApprovedValue is not null)
                            && string.IsNullOrWhiteSpace(decision.SubstitutionReason))
                            return Error.Validation("Review.SubstitutionReasonRequired",
                                "A reason is required when replacing an item with another one.");

                        substituted++;
                    }
                }

                // The reason belongs to the row, so it goes on every cell — like ExclusionReason.
                var rowSubstituted = rowCells.Any(c => c.ApprovedValue is not null);

                foreach (var cell in rowCells)
                {
                    cell.IsExcluded = decision.IsExcluded;
                    cell.ExclusionReason = decision.IsExcluded ? decision.ExclusionReason : null;
                    cell.SubstitutionReason = rowSubstituted ? decision.SubstitutionReason : null;
                    cell.AdjustedById = engineerId;
                    cell.AdjustedAt = now;
                }

                adjusted++;
                continue;
            }

            unresolved.Add(decision.ItemId);
        }

        if (unresolved.Count > 0)
            return Error.NotFound("Review.ItemNotFound",
                $"Item(s) {string.Join(", ", unresolved)} are not on this request.");

        var excludedCount = dto.Items.Count(i => i.IsExcluded);
        var tally = $"{adjusted} item(s) reviewed, {excludedCount} excluded"
                  + (substituted > 0 ? $", {substituted} replaced" : string.Empty)
                  + ".";

        await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
        {
            EngineerRequestId = request.Id,
            EngineerId        = engineerId,
            FromStatusId      = request.StatusId,
            StatusId          = request.StatusId,
            // Null on a department correction: the request is not at a stage.
            FromStageId       = permit.Stage?.Id,
            ToStageId         = permit.Stage?.Id,
            ActionType        = permit.IsDepartmentCorrection
                ? WorkflowActivityTypes.ItemsCorrectedByDepartment
                : WorkflowActivityTypes.ItemsAdjusted,
            Comments          = string.IsNullOrWhiteSpace(dto.Comments)
                ? tally
                : $"{dto.Comments} ({tally})"
        }, cancellationToken);

        // The department just changed what the site is owed, so the site has to be asked to receive
        // against the new figures. Only for a department that works on goods receipt, and only
        // while the delivery is still open — a receipt the site already confirmed closed this
        // request and is not reopened by an edit.
        if (permit.IsDepartmentCorrection && request.EngineerId.HasValue)
        {
            var requiresReceipt = await _db.Departmentes.AsNoTracking()
                .AnyAsync(d => d.Id == permit.DepartmentId && d.RequiresGoodsReceipt, cancellationToken);

            var closedByReceipt = await _db.PurchaseRequestReceipts.AsNoTracking()
                .AnyAsync(r => r.EngineerRequestId == request.Id && r.IsConfirmed, cancellationToken);

            if (requiresReceipt && !closedByReceipt)
                request.NeedsReceiptConfirmation = true;
        }

        await _db.SaveChangesAsync(cancellationToken);

        return await GetItemReviewContextAsync(requestId, cancellationToken);
    }

    /// <summary>
    /// Of the rows a department correction is trying to change, which were adjusted by somebody
    /// outside that department — i.e. by a review stage, whose decision is not the department's to
    /// overwrite.
    ///
    /// A row nobody has adjusted (<c>AdjustedById</c> null) is fair game: the department is making
    /// the first cut on it, which is the ordinary case this whole path exists for.
    ///
    /// A cell id is tolerated as well as a row id, matching what the review endpoint accepts; the
    /// membership question itself is answered by the engine, which owns that rule.
    /// </summary>
    private async Task<List<Guid>> FindRowsAdjustedOutsideDepartmentAsync(
        EngineerRequest request,
        List<Guid> targetedIds,
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        var adjusters = new Dictionary<Guid, Guid>();   // targeted id -> engineer who adjusted it

        foreach (var id in targetedIds.Distinct())
        {
            var item = request.SpecialFieldItems?.FirstOrDefault(i => i.Id == id);
            if (item is not null)
            {
                if (item.AdjustedById.HasValue) adjusters[id] = item.AdjustedById.Value;
                continue;
            }

            var cell = request.SpecialFieldListItems?.FirstOrDefault(i => i.Id == id);
            if (cell is null) continue;

            // The decision applies to the whole row, so any cell of it carrying an adjuster counts.
            var rowGroupKey = cell.DepartmentSpecialField?.ListGroupKey;
            var adjuster = (request.SpecialFieldListItems ?? new List<EngineerRequestSpecialFieldListItem>())
                .Where(c => c.RowIndex == cell.RowIndex
                         && c.DepartmentSpecialField?.ListGroupKey == rowGroupKey)
                .Select(c => c.AdjustedById)
                .FirstOrDefault(a => a.HasValue);

            if (adjuster.HasValue) adjusters[id] = adjuster.Value;
        }

        return await _workflow.FindAdjustmentsOutsideDepartmentAsync(
            adjusters, departmentId, cancellationToken);
    }

    /// <summary>
    /// How much of each construction item this project has already received on earlier requests.
    /// Counts confirmed receipts only, and skips the request being reviewed.
    ///
    /// Counted against the item that was actually received — where an earlier review substituted
    /// one material for another, the project received the substitute, so that is what the history
    /// has to be keyed by. EffectiveConstructionItemId cannot be translated to SQL, so the
    /// coalesce is written out here.
    /// </summary>
    private async Task<Dictionary<Guid, int>> GetPreviouslyPurchasedAsync(
        Guid? projectId,
        Guid excludeRequestId,
        List<Guid> constructionItemIds,
        CancellationToken cancellationToken)
    {
        if (projectId is null || constructionItemIds.Count == 0)
            return new Dictionary<Guid, int>();

        var rows = await _db.EngineerRequestSpecialFieldItems.AsNoTracking()
            .Where(i => constructionItemIds.Contains(i.ApprovedConstructionItemId ?? i.ConstructionItemId)
                     && i.EngineerRequest != null
                     && i.EngineerRequest.ProjectId == projectId
                     && i.EngineerRequest.Id != excludeRequestId
                     && !i.EngineerRequest.IsDeleted
                     && !i.IsExcluded
                     && i.ReceivedQuantity != null)
            .GroupBy(i => i.ApprovedConstructionItemId ?? i.ConstructionItemId)
            .Select(g => new { ConstructionItemId = g.Key, Total = g.Sum(i => i.ReceivedQuantity ?? 0) })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ConstructionItemId, r => r.Total);
    }

    // ---------------- REASSIGN REQUEST ----------------
    public async Task<ErrorOr<GenericResponse>> ReassignEngineerRequestAsync(Guid requestId, Guid currentUserId, ReassignEngineerRequestDto dto)
    {
        if (dto == null || dto.assignToId == Guid.Empty)
            return Error.Validation("Request.AssigneeRequired",
                "Choose the engineer to assign this request to.");

        var request = await _db.EngineerRequests
            .Include(r => r.Engineer)
            .Include(r => r.assignTo)
            .Include(r => r.Department)
            .FirstOrDefaultAsync(r => r.Id == requestId);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.RequestNotFound]);

        var departmentId = request.DepartmentId;
        if (!departmentId.HasValue)
            return Error.Validation("Request.NoDepartment", _localizer[SharedResourcesKeys.RequestNoDepartment]);

        var departmentHasTeamLead = await DepartmentHasTeamLeadAsync(departmentId.Value);

        var currentEngineerId = await _db.Engineers
            .Where(e => e.ApplicationUserId == currentUserId)
            .Select(e => e.Id)
            .FirstOrDefaultAsync();

        // Check if current user is a team lead for this request's department (via EngineerDepartments or legacy)
        var isManager = await _db.EngineerDepartments
            .AnyAsync(ed => ed.EngineerId == currentEngineerId
                         && ed.DepartmentId == departmentId.Value
                         && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer);
        if (!isManager)
        {
            isManager = await (from eng in _db.Engineers
                               join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                               join role in _db.Roles on userRole.RoleId equals role.Id
                               where eng.DepartmentId == departmentId.Value && role.Name == RoleNames.Teamleadengineer && eng.ApplicationUserId == currentUserId
                               select eng.Id)
                       .AnyAsync();
        }

        var isCurrentlyAssigned = request.assignToId.HasValue && request.assignToId.Value != Guid.Empty;
        var isAssignedToMe = isCurrentlyAssigned && request.assignToId!.Value == currentEngineerId;

        // A workflow stage advance deliberately clears the assignee, so a request arriving in a
        // department is unassigned and the receiving lead has to hand it to someone. This endpoint
        // therefore covers both the first assignment and a later reassignment — refusing the
        // unassigned case left workflow requests with no way to be distributed at all.
        if (departmentHasTeamLead)
        {
            if (!isManager)
                return Error.Forbidden("Request.TeamLeadOnly",
                    $"Only the team lead of {request.Department?.nameEn ?? "this request's department"} can assign it.");
        }
        else if (isCurrentlyAssigned)
        {
            // No team lead: only the person holding it may hand it on.
            if (!isAssignedToMe)
                return Error.Forbidden("Request.AssigneeOnly",
                    "This request is assigned to another engineer, and the department has no team lead who could reassign it.");
        }
        else
        {
            // No team lead and unassigned: any member of the department may take it on.
            var isMember = await _db.EngineerDepartments
                    .AnyAsync(ed => ed.EngineerId == currentEngineerId && ed.DepartmentId == departmentId.Value)
                || await _db.Engineers
                    .AnyAsync(e => e.Id == currentEngineerId && e.DepartmentId == departmentId.Value);

            if (!isMember)
                return Error.Forbidden("Request.NotInDepartment",
                    $"This request is with {request.Department?.nameEn ?? "another department"}, so it cannot be assigned from here.");
        }

        if (isCurrentlyAssigned && request.assignToId!.Value == dto.assignToId)
            return Error.Validation("Request.AlreadyAssigned",
                "This request is already assigned to that engineer.");

        // The assignee has to belong to the department that currently holds the request —
        // otherwise it disappears into a department that does not own it and nobody there can act.
        var assignee = await _db.Engineers.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == dto.assignToId && !e.IsDeleted);

        if (assignee is null)
            return Error.NotFound("Engineer.NotFound", "The selected engineer was not found.");

        var assigneeInDepartment = await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == dto.assignToId && ed.DepartmentId == departmentId.Value)
            || assignee.DepartmentId == departmentId.Value;

        if (!assigneeInDepartment)
            return Error.Validation("Engineer.NotInDepartment",
                $"{assignee.nameEn} is not a member of {request.Department?.nameEn ?? "this request's department"}.");

        request.assignToId = dto.assignToId;

        var reassignActivity = new EngineerRequestActivite
        {
            EngineerRequestId = request.Id,
            EngineerId = currentEngineerId,
            StatusId = request.StatusId,
            ActionType = EngineerRequestActionType.Reassigned.ToString()
        };
        await _db.EngineerRequestActivites.AddAsync(reassignActivity);

        await _db.SaveChangesAsync();

        var assignEngineer = await _db.Engineers
            .FirstOrDefaultAsync(r => r.Id == request.assignToId);

        // Not when the caller assigned it to themselves ("assign to me") — they know already.
        if (assignEngineer?.ApplicationUserId != null && assignEngineer.ApplicationUserId != Guid.Empty
            && assignEngineer.ApplicationUserId != currentUserId)
        {
            await _notificationService.SendNotificationToUserAsync(
                assignEngineer.ApplicationUserId,
                _localizer.Bilingual(SharedResourcesKeys.NotificationReassignedTitle),
                _localizer.Bilingual(SharedResourcesKeys.NotificationReassignedBody),
                request.Id);
        }

        return GenericResponse.SuccessResult(_localizer[SharedResourcesKeys.ActionTakenSuccess]);
    }

    /// <summary>
    /// Tells the stage that was waiting on information that the requester has answered, so the
    /// reviewer who asked knows it is actionable again.
    /// </summary>
    private async Task NotifyStageOfResumedRequestAsync(EngineerRequest request)
    {
        if (!request.DepartmentId.HasValue) return;
        await NotifyDepartmentOfNewRequestAsync(request.DepartmentId.Value, request.Id);
    }

    /// <summary>
    /// Tells a department it has unassigned work waiting. The Team Leader is the one who decides
    /// who takes it, so they are notified alone; a department with no lead has nobody to route it,
    /// so every member is told instead — the same fallback the rest of the system uses.
    /// </summary>
    private async Task NotifyDepartmentOfNewRequestAsync(Guid departmentId, Guid requestId)
    {
        try
        {
            var recipients = await ResolveDepartmentNotificationRecipientsAsync(departmentId);

            foreach (var userId in recipients)
            {
                await _notificationService.SendNotificationToUserAsync(
                    userId,
                    _localizer.Bilingual(SharedResourcesKeys.NotificationNewRequestTitle),
                    _localizer.Bilingual(SharedResourcesKeys.NotificationNewRequestBody),
                    requestId,
                    departmentId);
            }
        }
        catch (Exception ex)
        {
            // A failed push must never undo a request that is already saved.
            _logger.LogError(ex, "Department notification failed for request {RequestId}", requestId);
        }
    }

    // ---------------- CURRENT-USER DEPARTMENT CONTEXT ----------------
    // A user can belong to several departments and — per the "one role everywhere" rule —
    // holds the same role in each of them. This snapshot is resolved from the database, not
    // from the departmentId claim on the token, so switching the active department never
    // changes which requests the user can see: every department they belong to is always in
    // scope and each row carries the department it came from.

    private sealed class DepartmentInfo
    {
        public Guid Id { get; init; }
        public string? NameEn { get; init; }
        public string? NameAr { get; init; }
        public Guid? BranchId { get; init; }
        public string? BranchNameEn { get; init; }
        public string? BranchNameAr { get; init; }
    }

    private sealed class CurrentUserDepartmentContext
    {
        public bool IsAdmin { get; init; }
        public Guid? EngineerId { get; init; }
        /// <summary>Every department the user belongs to.</summary>
        public List<Guid> DepartmentIds { get; init; } = new();
        /// <summary>Departments where the user is the Team Leader.</summary>
        public List<Guid> TeamLeadDepartmentIds { get; init; } = new();
        /// <summary>DepartmentId → role name the user holds there.</summary>
        public Dictionary<Guid, string> RoleByDepartment { get; init; } = new();
        /// <summary>The single role held across all departments, when one can be determined.</summary>
        public string? UniformRole { get; init; }

        /// <summary>
        /// Engineers in the departments this user leads — the team they are responsible for.
        /// Empty for anyone who leads no department.
        /// </summary>
        public List<Guid> TeamMemberIds { get; init; } = new();

        public bool IsTeamLead => TeamLeadDepartmentIds.Count > 0;
    }

    private async Task<CurrentUserDepartmentContext> GetCurrentUserDepartmentContextAsync(CancellationToken cancellationToken)
    {
        var roles = CurrentUser.Roles;
        var isAdmin = roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                  || r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

        var engineer = Guid.TryParse(CurrentUser.UserId, out var userId)
            ? await _db.Engineers
                .AsNoTracking()
                .Where(e => e.ApplicationUserId == userId && !e.IsDeleted)
                .Select(e => new { e.Id, e.DepartmentId })
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        if (engineer is null)
            return new CurrentUserDepartmentContext { IsAdmin = isAdmin };

        var links = await _db.EngineerDepartments
            .AsNoTracking()
            .Where(ed => ed.EngineerId == engineer.Id)
            .Select(ed => new { ed.DepartmentId, RoleName = ed.Role != null ? ed.Role.Name : null })
            .ToListAsync(cancellationToken);

        var roleByDepartment = new Dictionary<Guid, string>();
        foreach (var link in links.Where(l => !string.IsNullOrEmpty(l.RoleName)))
            roleByDepartment[link.DepartmentId] = link.RoleName!;

        var departmentIds = links.Select(l => l.DepartmentId).Distinct().ToList();

        // Legacy fallback: engineers predating EngineerDepartments carry a single active
        // department plus a global identity role.
        if (engineer.DepartmentId.HasValue && !departmentIds.Contains(engineer.DepartmentId.Value))
        {
            departmentIds.Add(engineer.DepartmentId.Value);
            var legacyRole = roles.FirstOrDefault(RoleNames.IsDepartmentRole);
            if (legacyRole is not null)
                roleByDepartment[engineer.DepartmentId.Value] = legacyRole;
        }

        var teamLeadDepartmentIds = roleByDepartment
            .Where(kv => kv.Value.Equals(RoleNames.Teamleadengineer, StringComparison.OrdinalIgnoreCase))
            .Select(kv => kv.Key)
            .ToList();

        // With the uniform-role rule in place every department maps to the same role, so a
        // single distinct value is the norm; mixed legacy data simply yields null here.
        var distinctRoles = roleByDepartment.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var uniformRole = distinctRoles.Count == 1
            ? distinctRoles[0]
            : roles.FirstOrDefault(RoleNames.IsDepartmentRole);

        return new CurrentUserDepartmentContext
        {
            IsAdmin = isAdmin,
            EngineerId = engineer.Id,
            DepartmentIds = departmentIds,
            TeamLeadDepartmentIds = teamLeadDepartmentIds,
            RoleByDepartment = roleByDepartment,
            UniformRole = uniformRole,
            TeamMemberIds = await GetTeamMemberEngineerIdsAsync(teamLeadDepartmentIds, engineer.Id, cancellationToken)
        };
    }

    /// <summary>
    /// Stamps each row with the department/branch it belongs to and why the caller sees it,
    /// so a feed that mixes several departments stays readable without a department switch.
    /// </summary>
    private async Task EnrichWithUserContextAsync(
        List<GetUnifiedRequestDto> requests,
        CurrentUserDepartmentContext context,
        CancellationToken cancellationToken)
    {
        if (requests.Count == 0) return;

        var departmentIds = requests
            .Where(r => r.DepartmentId.HasValue && r.DepartmentId.Value != Guid.Empty)
            .Select(r => r.DepartmentId!.Value)
            .Distinct()
            .ToList();

        var departments = await LoadDepartmentInfoAsync(departmentIds, cancellationToken);

        // "Assign to me" in a department with no Team Leader is open to any member, so whether a
        // member's department has a lead matters. Only resolved for departments the caller belongs
        // to without leading them — the only ones where the answer changes anything.
        var leaderlessDepartmentIds = new HashSet<Guid>();
        if (context.EngineerId.HasValue)
        {
            foreach (var departmentId in departmentIds.Where(d =>
                         context.DepartmentIds.Contains(d) && !context.TeamLeadDepartmentIds.Contains(d)))
            {
                if (!await DepartmentHasTeamLeadAsync(departmentId))
                    leaderlessDepartmentIds.Add(departmentId);
            }
        }

        foreach (var request in requests)
        {
            if (request.DepartmentId.HasValue && departments.TryGetValue(request.DepartmentId.Value, out var info))
            {
                request.DepartmentNameEn = info.NameEn;
                request.DepartmentNameAr = info.NameAr;
                request.BranchId = info.BranchId;
                request.BranchNameEn = info.BranchNameEn;
                request.BranchNameAr = info.BranchNameAr;

                // Several mappers leave the nested Department thin (no branch); fill the gap
                // so clients can rely on either shape.
                if (request.Department is not null && request.Department.BranchId is null)
                {
                    request.Department.BranchId = info.BranchId;
                    request.Department.Branch ??= info.BranchId is null
                        ? null
                        : new Contracting.Shared.Dtos.MasterDtos.BranchDto.BranchDropDownDto
                        {
                            Id = info.BranchId.Value,
                            nameEn = info.BranchNameEn,
                            nameAr = info.BranchNameAr
                        };
                }
            }

            request.IsAssignedToMe = context.EngineerId.HasValue
                && (request.AssignedToId == context.EngineerId
                    || request.SupervisorId == context.EngineerId);
            request.IsCreatedByMe = context.EngineerId.HasValue
                && request.RequestedById == context.EngineerId;

            if (request.DepartmentId.HasValue
                && context.RoleByDepartment.TryGetValue(request.DepartmentId.Value, out var myRole))
            {
                request.IsMyDepartment = true;
                request.MyRoleInDepartment = myRole;
            }

            request.IsRaisedByMyTeam = request.RequestedById.HasValue
                && context.TeamMemberIds.Contains(request.RequestedById.Value);
            if (request.IsRaisedByMyTeam)
                request.RaisedByTeamMemberName = request.RequestedBy is null
                    ? null
                    : $"{request.RequestedBy.nameEn} / {request.RequestedBy.nameAr}";

            request.VisibilityReason =
                  request.IsAssignedToMe ? "AssignedToMe"
                : request.IsCreatedByMe ? "CreatedByMe"
                : request.DepartmentId.HasValue && context.TeamLeadDepartmentIds.Contains(request.DepartmentId.Value) ? "TeamLeadOfDepartment"
                // Checked after the lead's own department so a request that is both still reads as
                // "my department"; this reason is what explains a row sitting in another department.
                : request.IsRaisedByMyTeam ? "RaisedByMyTeam"
                : request.IsMyDepartment ? "DepartmentMember"
                : context.IsAdmin ? "Administrator"
                : "DepartmentMember";

            request.CanAssignToMe = ComputeCanAssignToMe(request, context, leaderlessDepartmentIds);
        }
    }

    /// <summary>
    /// Mirrors the reassign rules that <c>assign-to-me</c> runs through, so the button only shows
    /// where the call will succeed. Uses <see cref="GetUnifiedRequestDto.AssignedToId"/> alone —
    /// for labor attendance the supervisor is not the assignee, so a lead who supervises a sheet
    /// can still take it.
    /// </summary>
    private static bool ComputeCanAssignToMe(
        GetUnifiedRequestDto request,
        CurrentUserDepartmentContext context,
        HashSet<Guid> leaderlessDepartmentIds)
    {
        if (!context.EngineerId.HasValue || !request.DepartmentId.HasValue)
            return false;

        if (request.AssignedToId == context.EngineerId)
            return false;

        var status = request.Status;
        if (status is not null
            && (StatusKindResolver.Is(StatusKinds.Rejected,  status.Kind, status.Code, status.nameEn, status.nameAr)
             || StatusKindResolver.Is(StatusKinds.Cancelled, status.Kind, status.Code, status.nameEn, status.nameAr)
             || StatusKindResolver.Is(StatusKinds.Completed, status.Kind, status.Code, status.nameEn, status.nameAr)))
            return false;

        var departmentId = request.DepartmentId.Value;

        if (context.TeamLeadDepartmentIds.Contains(departmentId))
            return true;

        var isUnassigned = !request.AssignedToId.HasValue || request.AssignedToId.Value == Guid.Empty;
        return isUnassigned && leaderlessDepartmentIds.Contains(departmentId);
    }

    private async Task<Dictionary<Guid, DepartmentInfo>> LoadDepartmentInfoAsync(
        List<Guid> departmentIds,
        CancellationToken cancellationToken)
    {
        if (departmentIds.Count == 0) return new Dictionary<Guid, DepartmentInfo>();

        return await _db.Departmentes
            .AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .Select(d => new DepartmentInfo
            {
                Id = d.Id,
                NameEn = d.nameEn,
                NameAr = d.nameAr,
                BranchId = d.BranchId,
                BranchNameEn = d.Branch != null ? d.Branch.nameEn : null,
                BranchNameAr = d.Branch != null ? d.Branch.nameAr : null
            })
            .ToDictionaryAsync(d => d.Id, cancellationToken);
    }

    /// <summary>
    /// Trims an already-visible feed to the caller's own participation. Applied after the
    /// visibility rules so it can never widen access.
    /// </summary>
    private static List<GetUnifiedRequestDto> ApplyParticipationScope(List<GetUnifiedRequestDto> requests, string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope) || scope.Equals(RequestParticipationScope.All, StringComparison.OrdinalIgnoreCase))
            return requests;

        if (scope.Equals(RequestParticipationScope.AssignedToMe, StringComparison.OrdinalIgnoreCase))
            return requests.Where(r => r.IsAssignedToMe).ToList();

        if (scope.Equals(RequestParticipationScope.CreatedByMe, StringComparison.OrdinalIgnoreCase))
            return requests.Where(r => r.IsCreatedByMe).ToList();

        if (scope.Equals(RequestParticipationScope.AssignedToOrCreatedByMe, StringComparison.OrdinalIgnoreCase))
            return requests.Where(r => r.IsAssignedToMe || r.IsCreatedByMe).ToList();

        if (scope.Equals(RequestParticipationScope.MyTeam, StringComparison.OrdinalIgnoreCase))
            return requests.Where(r => r.IsRaisedByMyTeam).ToList();

        return requests;
    }

    /// <summary>
    /// Narrows a feed to an explicit set of departments. Empty means "every department the
    /// caller belongs to" — the whole point of the multi-department feed.
    /// </summary>
    private static List<GetUnifiedRequestDto> ApplyDepartmentIdsFilter(List<GetUnifiedRequestDto> requests, List<Guid>? departmentIds)
    {
        var wanted = (departmentIds ?? new List<Guid>()).Where(id => id != Guid.Empty).ToList();
        if (wanted.Count == 0) return requests;

        return requests
            .Where(r => r.DepartmentId.HasValue && wanted.Contains(r.DepartmentId.Value))
            .ToList();
    }

    /// <summary>Per-department breakdown of a feed, for department chips/filters on the client.</summary>
    private List<RequestDepartmentSummaryDto> BuildDepartmentSummaries(
        List<GetUnifiedRequestDto> requests,
        CurrentUserDepartmentContext context)
    {
        return requests
            .GroupBy(r => r.DepartmentId)
            .Select(g =>
            {
                var sample = g.First();
                return new RequestDepartmentSummaryDto
                {
                    DepartmentId      = g.Key,
                    DepartmentNameEn  = sample.DepartmentNameEn ?? sample.Department?.nameEn,
                    DepartmentNameAr  = sample.DepartmentNameAr ?? sample.Department?.nameAr,
                    BranchId          = sample.BranchId,
                    BranchNameEn      = sample.BranchNameEn,
                    BranchNameAr      = sample.BranchNameAr,
                    MyRoleInDepartment = g.Key.HasValue && context.RoleByDepartment.ContainsKey(g.Key.Value)
                        ? context.RoleByDepartment[g.Key.Value]
                        : null,
                    IsMyDepartment    = g.Key.HasValue && context.DepartmentIds.Contains(g.Key.Value),
                    Count             = g.Count(),
                    AssignedToMeCount = g.Count(r => r.IsAssignedToMe),
                    CreatedByMeCount  = g.Count(r => r.IsCreatedByMe)
                };
            })
            .OrderByDescending(s => s.Count)
            .ThenBy(s => s.DepartmentNameEn)
            .ToList();
    }

    // ---------------- MY DEPARTMENTS ----------------
    public async Task<List<MyDepartmentDto>> GetMyDepartmentsAsync(CancellationToken cancellationToken = default)
    {
        var context = await GetCurrentUserDepartmentContextAsync(cancellationToken);
        if (context.DepartmentIds.Count == 0)
            return new List<MyDepartmentDto>();

        var departments = await LoadDepartmentInfoAsync(context.DepartmentIds, cancellationToken);

        var result = new List<MyDepartmentDto>();
        foreach (var departmentId in context.DepartmentIds)
        {
            departments.TryGetValue(departmentId, out var info);
            result.Add(new MyDepartmentDto
            {
                DepartmentId   = departmentId,
                NameEn         = info?.NameEn,
                NameAr         = info?.NameAr,
                BranchId       = info?.BranchId,
                BranchNameEn   = info?.BranchNameEn,
                BranchNameAr   = info?.BranchNameAr,
                MyRole         = context.RoleByDepartment.TryGetValue(departmentId, out var role) ? role : null,
                IsTeamLead     = context.TeamLeadDepartmentIds.Contains(departmentId),
                HasTeamLead    = await DepartmentHasTeamLeadAsync(departmentId)
            });
        }

        return result.OrderBy(d => d.NameEn).ToList();
    }

    public async Task<PaginatedList<GetUnifiedRequestDto>> GetCreatedRequestOrapplaied(EngineerRequestParticipationFilterDto filter, CancellationToken cancellationToken = default)
    {
        try
        {
            // Step 1: Get Engineer Requests using ORIGINAL LOGIC with admin/team lead/department filtering
            var engineerRequestsUnified = await GetEngineerRequestsWithOriginalLogicAsync(filter, cancellationToken);

            // Step 2: Get current engineer for other request types
            var engineer = await _db.Engineers
                .Include(x => x.ApplicationUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ApplicationUserId == Guid.Parse(CurrentUser.UserId), cancellationToken);

            if (engineer == null)
            {
                // Admins have no Engineer record — return engineer requests only, still labelled
                // with their department/branch so the list reads the same for every caller.
                var adminItems = engineerRequestsUnified.Items.ToList();
                var adminContext = await GetCurrentUserDepartmentContextAsync(cancellationToken);
                await EnrichWithUserContextAsync(adminItems, adminContext, cancellationToken);
                adminItems = ApplyDepartmentIdsFilter(adminItems, filter.DepartmentIds);
                adminItems = ApplyParticipationScope(adminItems, filter.Scope);

                var adminSorted = adminItems.OrderByDescending(r => r.CreatedDate).ToList();
                return new PaginatedList<GetUnifiedRequestDto>(
                    adminSorted.Skip((filter.PageIndex - 1) * filter.PageSize).Take(filter.PageSize).ToList(),
                    adminSorted.Count,
                    filter.PageIndex,
                    filter.PageSize);
            }

            var allUnifiedRequests = engineerRequestsUnified.Items.ToList();

            // Step 3: Get Transfer Requests (created by engineer)
            var transferRequests = await GetTransferRequestsForUnifiedAsync(engineer, filter, cancellationToken);
            allUnifiedRequests.AddRange(transferRequests);

            // Step 4: Get Labor Attendance Requests (supervised by engineer)
            var laborAttendanceRequests = await GetLaborAttendanceRequestsForUnifiedAsync(engineer, filter, cancellationToken);
            allUnifiedRequests.AddRange(laborAttendanceRequests);

            // Step 5: Get Financial Clearances (created by engineer)
            var financialClearances = await GetFinancialClearancesForUnifiedAsync(engineer, filter, cancellationToken);
            allUnifiedRequests.AddRange(financialClearances);

            // Apply RequestType filter if provided
            if (!string.IsNullOrWhiteSpace(filter.RequestType))
            {
                // InternalRequest is stored as RequestType "InternalRequest" but is also an EngineerRequest
                allUnifiedRequests = allUnifiedRequests
                    .Where(r => string.Equals(r.RequestType, filter.RequestType, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            // Label every row with its department/branch and why the caller sees it — the feed
            // spans all of the caller's departments, so each row has to say where it came from.
            var context = await GetCurrentUserDepartmentContextAsync(cancellationToken);
            await EnrichWithUserContextAsync(allUnifiedRequests, context, cancellationToken);

            allUnifiedRequests = ApplyDepartmentIdsFilter(allUnifiedRequests, filter.DepartmentIds);
            allUnifiedRequests = ApplyParticipationScope(allUnifiedRequests, filter.Scope);

            // Sort by CreatedDate descending
            var sortedRequests = allUnifiedRequests.OrderByDescending(r => r.CreatedDate).ToList();

            var totalCount = sortedRequests.Count;

            // Apply pagination
            var paginatedRequests = sortedRequests
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToList();

            return new PaginatedList<GetUnifiedRequestDto>(
                paginatedRequests,
                totalCount,
                filter.PageIndex,
                filter.PageSize);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCreatedRequestOrapplaied failed for user {UserId}", CurrentUser.UserId);
            return new PaginatedList<GetUnifiedRequestDto>(
                new List<GetUnifiedRequestDto>(),
                0,
                filter.PageIndex,
                filter.PageSize);
        }
    }

    // Get EngineerRequests with role-aware filtering for the CreatedOrApplied unified endpoint
    private async Task<PaginatedList<GetUnifiedRequestDto>> GetEngineerRequestsWithOriginalLogicAsync(
        EngineerRequestParticipationFilterDto filter,
        CancellationToken cancellationToken)
    {
        var roles = CurrentUser.Roles;
        var isAdmin = roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                  || r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

        Engineer? engineer = null;
        List<Guid> teamLeadDeptIds = new();
        List<Guid> allEngineerDeptIds = new();

        if (!isAdmin)
        {
            engineer = await _db.Engineers
                .Include(x => x.ApplicationUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ApplicationUserId == Guid.Parse(CurrentUser.UserId), cancellationToken);

            if (engineer == null)
            {
                return new PaginatedList<GetUnifiedRequestDto>(
                    new List<GetUnifiedRequestDto>(),
                    0,
                    filter.PageIndex,
                    filter.PageSize);
            }

            // Get all departments where engineer is a TeamLead (via EngineerDepartments) � single bulk query
            teamLeadDeptIds = await (from ed in _db.EngineerDepartments
                                     join role in _db.Roles on ed.RoleId equals role.Id
                                     where ed.EngineerId == engineer.Id && role.Name == RoleNames.Teamleadengineer
                                     select ed.DepartmentId)
                                    .ToListAsync(cancellationToken);

            // Fallback: check via legacy DepartmentId + global UserRoles
            if (!teamLeadDeptIds.Any() && engineer.DepartmentId.HasValue)
            {
                var isTeamLeadViaRoles = await (from userRole in _db.UserRoles
                                                join role in _db.Roles on userRole.RoleId equals role.Id
                                                where userRole.UserId == engineer.ApplicationUserId
                                                      && role.Name == RoleNames.Teamleadengineer
                                                select role.Id).AnyAsync(cancellationToken);
                if (isTeamLeadViaRoles)
                    teamLeadDeptIds.Add(engineer.DepartmentId.Value);
            }

            // Get all departments this engineer belongs to � single query
            allEngineerDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id)
                .Select(ed => ed.DepartmentId)
                .ToListAsync(cancellationToken);

            // Include the active department if set
            if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
                allEngineerDeptIds.Add(engineer.DepartmentId.Value);

            // Apply DepartmentId filter to role-based dept lists
            if (filter.DepartmentId.HasValue && filter.DepartmentId.Value != Guid.Empty)
            {
                var filterDeptId = filter.DepartmentId.Value;
                teamLeadDeptIds = teamLeadDeptIds.Where(d => d == filterDeptId).ToList();
                allEngineerDeptIds = allEngineerDeptIds.Where(d => d == filterDeptId).ToList();
            }
        }

        // Build base query � AsSplitQuery prevents Cartesian explosion from multiple collection includes
        var query = _db.EngineerRequests
            .Include(r => r.Project)
            .Include(r => r.Department)
            .Include(r => r.Engineer)
            .Include(r => r.assignTo)
            .Include(r => r.Status)
            .Include(r => r.Priority)
            .Include(r => r.EngineerRequestNotes)
                .ThenInclude(n => n.Engineer)
            .Include(r => r.EngineerRequestNotes)
                .ThenInclude(n => n.EngineerRequestAttachments)
            .Include(r => r.EngineerRequestActivites)
                .ThenInclude(a => a.Engineer)
            .Include(r => r.EngineerRequestActivites)
                .ThenInclude(a => a.Status)
            .Include(r => r.SpecialFieldValues)
                .ThenInclude(v => v.DepartmentSpecialField)
                    .ThenInclude(dsf => dsf.SpecialField)
            .Include(r => r.SpecialFieldItems)
                .ThenInclude(i => i.ConstructionItem)
                    .ThenInclude(c => c.Units)
            .Include(r => r.SpecialFieldListItems)
                .ThenInclude(i => i.DepartmentSpecialField)
                    .ThenInclude(dsf => dsf.SpecialField)
            .Include(r => r.EngineerRequestAttachments)
            .Where(r => !r.IsDeleted)
            .AsSplitQuery()
            .AsNoTracking();

        // Optional data filters
        if (filter.ProjectId.HasValue && filter.ProjectId.Value != Guid.Empty)
            query = query.Where(r => r.ProjectId == filter.ProjectId.Value);

        if (filter.StatusId.HasValue && filter.StatusId.Value != Guid.Empty)
            query = query.Where(r => r.StatusId == filter.StatusId.Value);

        if (isAdmin)
        {
            // Admin sees all — role-based visibility is unrestricted
        }
        else if (engineer != null)
        {
            if (allEngineerDeptIds.Any())
            {
                // Visibility is decided per department, not from one "active" department, so a
                // user who belongs to several departments sees every department's work in one
                // feed. Departments they lead and departments they are a member of are both in
                // scope at the same time (the uniform-role rule normally makes them the same
                // kind, but legacy accounts can still be mixed).
                var memberDeptIds = allEngineerDeptIds.Where(d => !teamLeadDeptIds.Contains(d)).ToList();

                // Anything raised by the team they lead, wherever it was raised to. Without this a
                // Site team lead sees none of their own engineers' requests, because those requests
                // belong to the department they were sent to.
                var teamMemberIds = await GetTeamMemberEngineerIdsAsync(teamLeadDeptIds, engineer.Id, cancellationToken);

                // Bulk fetch teamlead status for the member-departments at once
                var deptIdsWithTeamLead = await GetDepartmentsWithTeamLeadAsync(memberDeptIds, cancellationToken);

                var deptsWithoutTeamLead = memberDeptIds.Where(d => !deptIdsWithTeamLead.Contains(d)).ToList();
                var deptsWithTeamLead = deptIdsWithTeamLead.Where(d => memberDeptIds.Contains(d)).ToList();

                query = query.Where(r =>
                    // Depts they lead: see everything in the department
                    (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                    // Raised by their own team, wherever it went
                    || (r.EngineerId.HasValue && teamMemberIds.Contains(r.EngineerId.Value))
                    // Member depts without teamlead: see unassigned + assigned to them
                    || (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                        && (r.assignToId == null || r.assignToId == Guid.Empty || r.assignToId == engineer.Id))
                    // Member depts with teamlead: only see assigned to them
                    || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.assignToId == engineer.Id)
                    // Always: assigned to them or created by them, whatever the department
                    || r.assignToId == engineer.Id
                    || r.EngineerId == engineer.Id);
            }
            else
            {
                // Engineer with no department: assigned to them OR created by them
                query = query.Where(r => r.assignToId == engineer.Id || r.EngineerId == engineer.Id);
            }
        }
        // Admin/SuperAdmin: no role filter � sees all requests

        // Apply optional narrowing filters regardless of role (applied after visibility scope is set above)
        if (filter.AssignToId.HasValue && filter.AssignToId.Value != Guid.Empty)
            query = query.Where(r => r.assignToId == filter.AssignToId.Value);

        if (filter.DepartmentId.HasValue && filter.DepartmentId.Value != Guid.Empty)
            query = query.Where(r => r.DepartmentId == filter.DepartmentId.Value);

        if (filter.BranchId.HasValue && filter.BranchId.Value != Guid.Empty)
            query = query.Where(r => r.Department != null && r.Department.BranchId == filter.BranchId.Value);

        // Return all without pagination at this stage - pagination happens after combining with other request types
        var requests = await query.ToListAsync(cancellationToken);

        var unifiedRequests = requests.Select(r => new GetUnifiedRequestDto
        {
            Id = r.Id,
            RequestNumber = $"ER-{r.Id}",
            RequestType = string.IsNullOrEmpty(r.RequestType) ? "EngineerRequest" : r.RequestType,
            ProjectId = r.ProjectId,
            Project = r.Project == null ? null : new GetProjectDto
            {
                Id = r.Project.Id,
                nameEn = r.Project.nameEn,
                nameAr = r.Project.nameAr
            },
            RequestedById = r.EngineerId,
            RequestedBy = r.Engineer == null ? null : new GetEngineerDto
            {
                Id = r.Engineer.Id,
                nameEn = r.Engineer.nameEn,
                nameAr = r.Engineer.nameAr
            },
            StatusId = r.StatusId,
            Status = r.Status == null ? null : new GetDropDownStatusDto
            {
                Id = r.Status.Id,
                nameEn = r.Status.nameEn,
                nameAr = r.Status.nameAr,
                Code = r.Status.Code,
                Kind = r.Status.Kind,
                orderNumber = r.Status.orderNumber,
                iconName = r.Status.iconName
            },
            Notes = r.Descreption,
            CreatedDate = r.CreatedDate,
            DepartmentId = r.DepartmentId,
            Department = r.Department == null ? null : new GetDepartmentDto
            {
                Id = r.Department.Id,
                nameEn = r.Department.nameEn,
                nameAr = r.Department.nameAr,
                RequiresGoodsReceipt = r.Department.RequiresGoodsReceipt,
                hasSpecialFields = r.Department.hasSpecialFields
            },
            PriorityId = r.PriorityId,
            Priority = r.Priority == null ? null : new GetDropDownPriorityDto
            {
                Id = r.Priority.Id,
                nameEn = r.Priority.nameEn,
                nameAr = r.Priority.nameAr,
                code = r.Priority.code,
                iconName = r.Priority.iconName
            },
            RequestTitle = r.RequestTitle,
            Description = r.Descreption,
            AssignedToId = r.assignToId,
            AssignedTo = r.assignTo == null ? null : new GetEngineerDto
            {
                Id = r.assignTo.Id,
                nameEn = r.assignTo.nameEn,
                nameAr = r.assignTo.nameAr
            },
            StartDate = r.startDate,
            EndDate = r.endDate,
            NeedsReceiptConfirmation = r.NeedsReceiptConfirmation,
            EngineerRequestAttachments = r.EngineerRequestAttachments == null ? new() : r.EngineerRequestAttachments.Select(a => new GetAttachmentDto { Id = a.Id, Key = a.Key, FileName = a.FileName, Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url }).ToList(),
            SpecialFieldValues = r.SpecialFieldValues == null ? new() : r.SpecialFieldValues
                .OrderBy(v => v.DepartmentSpecialField?.Order)
                .Select(v => new EngineerRequestSpecialFieldValueDto
                {
                    Id = v.Id,
                    DepartmentSpecialFieldId = v.DepartmentSpecialFieldId,
                    fieldName = v.DepartmentSpecialField?.SpecialField?.name,
                    fieldType = v.DepartmentSpecialField?.SpecialField?.fieldType,
                    value = v.value,
                    Order = v.DepartmentSpecialField?.Order ?? 0,
                    ColSpan = v.DepartmentSpecialField?.ColSpan ?? 1
                }).ToList(),
            SpecialFieldItems = r.SpecialFieldItems == null ? new() : r.SpecialFieldItems.Select(i => new GetEngineerRequestSpecialFieldItemDto
            {
                Id = i.Id,
                DepartmentSpecialFieldId = i.DepartmentSpecialFieldId,
                ConstructionItemId = i.ConstructionItemId,
                Quantity = i.Quantity,
                ReceivedQuantity = i.ReceivedQuantity,
                ApprovedQuantity = i.ApprovedQuantity,
                IsExcluded = i.IsExcluded,
                ExclusionReason = i.ExclusionReason,
                AdjustedAt = i.AdjustedAt,
                EffectiveQuantity = i.EffectiveQuantity,
                ConstructionItem = i.ConstructionItem == null ? null : new GetConstructionItemDto
                {
                    Id = i.ConstructionItem.Id,
                    nameEn = i.ConstructionItem.nameEn,
                    nameAr = i.ConstructionItem.nameAr,
                    ItemCode = i.ConstructionItem.ItemCode,
                    Units = i.ConstructionItem.Units == null ? new() : i.ConstructionItem.Units.Select(u => new ConstructionItemUnitDto { nameEn = u.nameEn, nameAr = u.nameAr }).ToList()
                }
            }).ToList(),
            SpecialFieldListItems = r.SpecialFieldListItems == null ? new() : r.SpecialFieldListItems
                .OrderBy(i => i.RowIndex).ThenBy(i => i.DepartmentSpecialField != null ? i.DepartmentSpecialField.Order : 0)
                .Select(i => new GetEngineerRequestSpecialFieldListItemDto
                {
                    Id = i.Id,
                    DepartmentSpecialFieldId = i.DepartmentSpecialFieldId,
                    fieldName = i.DepartmentSpecialField != null && i.DepartmentSpecialField.SpecialField != null ? i.DepartmentSpecialField.SpecialField.name : null,
                    fieldType = i.DepartmentSpecialField != null && i.DepartmentSpecialField.SpecialField != null ? i.DepartmentSpecialField.SpecialField.fieldType : null,
                    RowIndex = i.RowIndex,
                    value = i.value,
                    Order = i.DepartmentSpecialField != null ? i.DepartmentSpecialField.Order : 0,
                    ListGroupKey = i.DepartmentSpecialField != null ? i.DepartmentSpecialField.ListGroupKey : null,
                    ReceivedQuantity = i.ReceivedQuantity,
                    ApprovedQuantity = i.ApprovedQuantity,
                    IsExcluded = i.IsExcluded,
                    ExclusionReason = i.ExclusionReason,
                    AdjustedAt = i.AdjustedAt,
                    EffectiveQuantity = i.EffectiveQuantity
                }).ToList(),
            EngineerRequestNotes = r.EngineerRequestNotes == null ? new() : r.EngineerRequestNotes.Select(n => new GetEngineerRequestNotesDto
            {
                Id = n.Id,
                note = n.note,
                EngineerId = n.EngineerId,
                Engineer = n.Engineer == null ? null : new GetEngineerDto { Id = n.Engineer.Id, nameEn = n.Engineer.nameEn, nameAr = n.Engineer.nameAr },
                CreatedDate = n.CreatedDate,
                Attachments = n.EngineerRequestAttachments == null ? new List<GetAttachmentDto>() : n.EngineerRequestAttachments.Select(a => new GetAttachmentDto { Id = a.Id, Key = a.Key, FileName = a.FileName, Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url }).ToList()
            }).ToList(),
            EngineerRequestActivites = r.EngineerRequestActivites == null ? new() : r.EngineerRequestActivites.Select(a => new GetEngineerRequestActiviteDto
            {
                Id = a.Id,
                EngineerRequestId = a.EngineerRequestId,
                EngineerId = a.EngineerId,
                EngineerName = a.Engineer != null ? $"{a.Engineer.nameEn} / {a.Engineer.nameAr}" : null,
                StatusId = a.StatusId,
                StatusName = a.Status != null ? $"{a.Status.nameEn} / {a.Status.nameAr}" : null,
                ActionType = a.ActionType,
                Comments = a.Comments,
                CreatedDate = a.CreatedDate
            }).OrderByDescending(a => a.CreatedDate).ToList()
        }).ToList();

        return new PaginatedList<GetUnifiedRequestDto>(
            unifiedRequests,
            unifiedRequests.Count,
            1,
            int.MaxValue); // Return all items - pagination happens later
    }

    // ---------------- HELPER METHODS FOR UNIFIED REQUESTS ----------------

    private async Task<List<GetUnifiedRequestDto>> GetTransferRequestsForUnifiedAsync(
        Engineer engineer,
        EngineerRequestParticipationFilterDto filter,
        CancellationToken cancellationToken)
    {
        // Site Engineers and Admins can always see Transfer Requests in any status. Office
        // Engineers and Team Leads only see them once the request is Completed — they have no
        // role in the approval flow, so showing New/InProgress requests is noise to them.
        var transferRoles = CurrentUser.Roles;
        var isTransferAdmin = transferRoles.Any(r =>
            r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase) ||
            r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));
        var isSiteEngineer = transferRoles.Any(r =>
            r.Equals(RoleNames.Siteengineer, StringComparison.OrdinalIgnoreCase));
        var isOfficeOrTeamLead = !isTransferAdmin && !isSiteEngineer;

        // Get all project IDs this engineer is assigned to (destination project visibility)
        var engineerProjectIds = await _db.EngineerProjects
            .Where(ep => ep.EngineerId == engineer.Id)
            .Select(ep => ep.ProjectId)
            .ToListAsync(cancellationToken);

        // Collect all department IDs this engineer belongs to
        var engineerDeptIds = await _db.EngineerDepartments
            .Where(ed => ed.EngineerId == engineer.Id)
            .Select(ed => ed.DepartmentId)
            .ToListAsync(cancellationToken);

        if (engineer.DepartmentId.HasValue && !engineerDeptIds.Contains(engineer.DepartmentId.Value))
            engineerDeptIds.Add(engineer.DepartmentId.Value);

        // Does the engineer belong to any department with NotifyOnTransferComplete enabled?
        var hasNotifyDepts = engineerDeptIds.Any() && await _db.Departmentes
            .AnyAsync(d => engineerDeptIds.Contains(d.Id) && d.NotifyOnTransferComplete, cancellationToken);

        // Is a transfer request sitting at a workflow stage in one of this engineer's departments?
        //
        // The rule below predates configurable workflows, and rests on the premise that an office
        // engineer or team lead "has no role in the approval flow" — which stops being true the
        // moment a workflow routes a transfer to their department for them to approve. Such a
        // request is in New, so the Completed-only rule hid the very request they are supposed to
        // action, and the gate right here returned an empty list before the query even ran.
        //
        // Deliberately narrow: only a transfer actually **at a stage** (CurrentStageId set) in a
        // department the caller belongs to. DepartmentId was backfilled from the requester on every
        // pre-workflow row, so matching on department alone would widen visibility for all the old
        // data as well.
        var hasWorkflowStageHere = engineerDeptIds.Any() && await _db.TransferRequests
            .AsNoTracking()
            .AnyAsync(r => !r.IsDeleted
                        && r.CurrentStageId != null
                        && r.DepartmentId.HasValue
                        && engineerDeptIds.Contains(r.DepartmentId.Value),
                      cancellationToken);

        if (!isTransferAdmin && !isSiteEngineer && !hasNotifyDepts && !hasWorkflowStageHere)
            return new List<GetUnifiedRequestDto>();

        // Resolve the engineer's branch IDs so we can gate cross-department visibility
        // to the same branch only (prevents seeing completed requests from other branches).
        var engineerBranchIds = hasNotifyDepts && engineerDeptIds.Any()
            ? await _db.Departmentes
                .Where(d => engineerDeptIds.Contains(d.Id) && !d.IsDeleted)
                .Select(d => d.BranchId)
                .Distinct()
                .ToListAsync(cancellationToken)
            : new List<Guid>();

        var query = _db.TransferRequests
            .Include(r => r.SourceProject)
            .Include(r => r.DestinationProject)
            .Include(r => r.RequestedBy)
                .ThenInclude(e => e!.Department)
            .Include(r => r.Department)
            .Include(r => r.AssignedTo)
            .Include(r => r.Status)
            .Include(r => r.Items)
            .Include(r => r.Attachments)
            .Include(r => r.Activities).ThenInclude(a => a.Engineer)
            .Include(r => r.Activities).ThenInclude(a => a.FromStatus)
            .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
            .Where(r => !r.IsDeleted)
            .AsNoTracking();

        // Load status IDs once — needed for both visibility and status filtering below.
        var ts = await StatusResolver.LoadRequestStatusIdsAsync(_db);

        if (!isTransferAdmin)
        {
            if (hasNotifyDepts)
                // Notify-dept members see:
                //   1. Their own requests (any status — they submitted it)
                //   2. Completed transfers from their branch (NOT New/InProgress — the dept is
                //      only meant to learn about a transfer after it reaches its destination)
                //   3. Anything parked at a workflow stage in one of their departments — that is
                //      work waiting on them, so status must not hide it.
                query = query.Where(r =>
                    r.RequestedById == engineer.Id
                    || (r.CurrentStageId != null && r.DepartmentId.HasValue
                        && engineerDeptIds.Contains(r.DepartmentId.Value))
                    || (r.StatusId == ts.Completed && (
                        (r.SourceProject != null && r.SourceProject.BranchId.HasValue && engineerBranchIds.Contains(r.SourceProject.BranchId.Value))
                        || (r.DestinationProject != null && r.DestinationProject.BranchId.HasValue && engineerBranchIds.Contains(r.DestinationProject.BranchId.Value))
                        || (r.RequestedBy != null && r.RequestedBy.Department != null
                            && engineerBranchIds.Contains(r.RequestedBy.Department.BranchId)))));
            else
                query = query.Where(r =>
                    r.RequestedById == engineer.Id
                    || (r.CurrentStageId != null && r.DepartmentId.HasValue
                        && engineerDeptIds.Contains(r.DepartmentId.Value))
                    || (r.DestinationProjectId.HasValue
                        && engineerProjectIds.Contains(r.DestinationProjectId.Value)));
        }

        // Office Engineers and Team Leads: restricted to Completed transfers, because they play no
        // part in the ordinary transfer flow — except where a workflow has explicitly routed one to
        // their department, which is precisely a request they are being asked to act on.
        if (isOfficeOrTeamLead)
            query = query.Where(r =>
                r.StatusId == ts.Completed
                || (r.CurrentStageId != null && r.DepartmentId.HasValue
                    && engineerDeptIds.Contains(r.DepartmentId.Value)));

        if (filter.ProjectId.HasValue && filter.ProjectId.Value != Guid.Empty)
            query = query.Where(r => r.SourceProjectId == filter.ProjectId.Value || r.DestinationProjectId == filter.ProjectId.Value);

        // Transfer requests now carry a real assignee, so "assigned to this engineer" has an actual
        // answer. Kept as a superset of the old behaviour (which could only match the requester),
        // so nothing that was listed before disappears.
        if (filter.AssignToId.HasValue && filter.AssignToId.Value != Guid.Empty)
            query = query.Where(r => r.AssignedToId == filter.AssignToId.Value
                                  || r.RequestedById == filter.AssignToId.Value);

        // BranchId for transfers: resolved through the source/destination project, since a transfer
        // is about moving material between projects rather than belonging to one branch's department.
        if (filter.BranchId.HasValue && filter.BranchId.Value != Guid.Empty)
            query = query.Where(r =>
                (r.SourceProject != null && r.SourceProject.BranchId == filter.BranchId.Value)
                || (r.DestinationProject != null && r.DestinationProject.BranchId == filter.BranchId.Value));

        // Plain status filter — no NeedsAcknowledgment bypass needed because visibility is now
        // gated on StatusId==Completed (not on the transient NeedsAcknowledgment flag).
        // This ensures GetRequestsByStatus correctly shows Completed transfers even after they
        // have been acknowledged (NeedsAcknowledgment = false).
        if (filter.StatusId.HasValue && filter.StatusId.Value != Guid.Empty)
            query = query.Where(r => r.StatusId == filter.StatusId.Value);

        var requests = await query.ToListAsync(cancellationToken);

        return requests.Select(r => new GetUnifiedRequestDto
        {
            Id = r.Id,
            RequestNumber = r.RequestNumber,
            RequestType = "TransferRequest",
            ProjectId = r.SourceProjectId,
            Project = r.SourceProject == null ? null : new GetProjectDto 
            { 
                Id = r.SourceProject.Id, 
                nameEn = r.SourceProject.nameEn, 
                nameAr = r.SourceProject.nameAr 
            },
            RequestedById = r.RequestedById,
            RequestedBy = r.RequestedBy == null ? null : new GetEngineerDto 
            { 
                Id = r.RequestedBy.Id, 
                nameEn = r.RequestedBy.nameEn, 
                nameAr = r.RequestedBy.nameAr 
            },
            // The department that holds the request right now — the current stage's while a
            // workflow is running. This used to report the *requester's* department instead, so a
            // transfer routed to another department still appeared under the one it came from, and
            // any grouping by department put it in the wrong place. Falls back to the requester's
            // department for rows that have none of their own.
            DepartmentId = r.DepartmentId ?? r.RequestedBy?.DepartmentId,
            Department = r.Department != null
                ? new GetDepartmentDto
                {
                    Id = r.Department.Id,
                    nameEn = r.Department.nameEn,
                    nameAr = r.Department.nameAr,
                    RequiresGoodsReceipt = r.Department.RequiresGoodsReceipt,
                    hasSpecialFields = r.Department.hasSpecialFields,
                    NotifyOnTransferComplete = r.Department.NotifyOnTransferComplete
                }
                : r.RequestedBy?.Department == null ? null : new GetDepartmentDto
                {
                    Id = r.RequestedBy.Department.Id,
                    nameEn = r.RequestedBy.Department.nameEn,
                    nameAr = r.RequestedBy.Department.nameAr,
                    RequiresGoodsReceipt = r.RequestedBy.Department.RequiresGoodsReceipt,
                    hasSpecialFields = r.RequestedBy.Department.hasSpecialFields,
                    NotifyOnTransferComplete = r.RequestedBy.Department.NotifyOnTransferComplete
                },
            NeedsAcknowledgment = r.NeedsAcknowledgment,
            // Transfer requests carry a real assignee now, so the feed can report it like the other
            // types instead of leaving "assigned to me" permanently false for them.
            AssignedToId = r.AssignedToId,
            AssignedTo = r.AssignedTo == null ? null : new GetEngineerDto
            {
                Id = r.AssignedTo.Id,
                nameEn = r.AssignedTo.nameEn,
                nameAr = r.AssignedTo.nameAr
            },
            StatusId = r.StatusId,
            Status = r.Status == null ? null : new GetDropDownStatusDto { Id = r.Status.Id, nameEn = r.Status.nameEn, nameAr = r.Status.nameAr, Code = r.Status.Code, Kind = r.Status.Kind, orderNumber = r.Status.orderNumber, iconName = r.Status.iconName },
            Notes = r.Notes,
            CreatedDate = r.CreatedDate,
            SourceProjectId = r.SourceProjectId,
            SourceProject = r.SourceProject == null ? null : new GetProjectDto 
            { 
                Id = r.SourceProject.Id, 
                nameEn = r.SourceProject.nameEn, 
                nameAr = r.SourceProject.nameAr 
            },
            SourceWarehouse = r.SourceWarehouse,
            DestinationProjectId = r.DestinationProjectId,
            DestinationProject = r.DestinationProject == null ? null : new GetProjectDto 
            { 
                Id = r.DestinationProject.Id, 
                nameEn = r.DestinationProject.nameEn, 
                nameAr = r.DestinationProject.nameAr 
            },
            DestinationWarehouse = r.DestinationWarehouse,
            TransferItems = r.Items.Select(i => new GetTransferRequestItemDto
            {
                Id = i.Id,
                ItemCode = i.ItemCode,
                ItemName = i.ItemName,
                Unit = i.Unit,
                Quantity = i.Quantity,
                ReceivedQuantity = i.ReceivedQuantity,
                Notes = i.Notes
            }).ToList(),
            EngineerRequestAttachments = r.Attachments == null ? new() : r.Attachments.Select(a => new GetAttachmentDto { Id = a.Id, Key = a.Key, FileName = a.FileName, Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url }).ToList(),
            EngineerRequestActivites = r.Activities == null ? new() : r.Activities.Select(a => new GetEngineerRequestActiviteDto
            {
                Id = a.Id,
                EngineerRequestId = r.Id,
                EngineerId = a.EngineerId,
                EngineerName = a.Engineer != null ? $"{a.Engineer.nameEn} / {a.Engineer.nameAr}" : null,
                StatusId = a.ToStatusId,
                StatusName = a.ToStatus != null ? $"{a.ToStatus.nameEn} / {a.ToStatus.nameAr}" : null,
                ActionType = a.ActionType,
                Comments = a.Comments,
                CreatedDate = a.CreatedDate
            }).OrderByDescending(a => a.CreatedDate).ToList(),
            EngineerRequestNotes = r.Activities == null ? new() : r.Activities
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
        }).ToList();
    }

    private async Task<List<GetUnifiedRequestDto>> GetLaborAttendanceRequestsForUnifiedAsync(
        Engineer engineer,
        EngineerRequestParticipationFilterDto filter,
        CancellationToken cancellationToken)
    {
        // Get roles to check if admin
        var roles = CurrentUser.Roles;
        var isAdmin = roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                  || r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

        // Resolved once for NotifyAfterLaborApprove visibility
        var s = await StatusResolver.LoadRequestStatusIdsAsync(_db);

        var query = _db.LaborAttendanceRequests
            .Include(r => r.Project)
            .Include(r => r.Department)
            .Include(r => r.Supervisor)
            .Include(r => r.AssignedTo)
            .Include(r => r.Status)
            .Include(r => r.Records)
            .Include(r => r.Attachments)
            .Include(r => r.Activities).ThenInclude(a => a.Engineer)
            .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
            .Where(r => !r.IsDeleted)
            .AsNoTracking();

        if (filter.ProjectId.HasValue && filter.ProjectId.Value != Guid.Empty)
        {
            query = query.Where(r => r.ProjectId == filter.ProjectId.Value);
        }

        if (!isAdmin)
        {
            // Get all departments where engineer is a TeamLead
            var teamLeadDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer)
                .Select(ed => ed.DepartmentId)
                .ToListAsync(cancellationToken);

            // Fallback: check via legacy DepartmentId + global UserRoles
            if (!teamLeadDeptIds.Any() && engineer.DepartmentId.HasValue)
            {
                var isTeamLeadViaRoles = await (from userRole in _db.UserRoles
                                                join role in _db.Roles on userRole.RoleId equals role.Id
                                                where userRole.UserId == engineer.ApplicationUserId
                                                      && role.Name == RoleNames.Teamleadengineer
                                                select role.Id).AnyAsync(cancellationToken);
                if (isTeamLeadViaRoles)
                    teamLeadDeptIds.Add(engineer.DepartmentId.Value);
            }

            // If DepartmentId filter is provided, narrow down
            if (filter.DepartmentId.HasValue && filter.DepartmentId.Value != Guid.Empty)
            {
                teamLeadDeptIds = teamLeadDeptIds.Where(d => d == filter.DepartmentId.Value).ToList();
            }

            // Is this engineer in any department with NotifyAfterLaborApprove = true?
            var isInNotifyLaborDept = await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == engineer.Id && ed.Department!.NotifyAfterLaborApprove && !ed.Department.IsDeleted, cancellationToken);
            if (!isInNotifyLaborDept && engineer.DepartmentId.HasValue)
                isInNotifyLaborDept = await _db.Departmentes
                    .AnyAsync(d => d.Id == engineer.DepartmentId.Value && d.NotifyAfterLaborApprove && !d.IsDeleted, cancellationToken);

            // Departments this engineer belongs to (via EngineerDepartments + legacy DepartmentId)
            var allEngineerDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id)
                .Select(ed => ed.DepartmentId)
                .ToListAsync(cancellationToken);

            if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
                allEngineerDeptIds.Add(engineer.DepartmentId.Value);

            if (filter.DepartmentId.HasValue && filter.DepartmentId.Value != Guid.Empty)
                allEngineerDeptIds = allEngineerDeptIds.Where(d => d == filter.DepartmentId.Value).ToList();

            if (allEngineerDeptIds.Any())
            {
                // Decided per department so that leading one department and being a member of
                // another are both in scope in the same feed.
                var memberDeptIds = allEngineerDeptIds.Where(d => !teamLeadDeptIds.Contains(d)).ToList();

                // Sheets raised by their own team, wherever they were raised to — a site team
                // lead's supervisors record attendance against other departments.
                var teamMemberIds = await GetTeamMemberEngineerIdsAsync(teamLeadDeptIds, engineer.Id, cancellationToken);

                // Bulk fetch which of the member departments have a team lead (someone else)
                var deptIdsWithTeamLead = await GetDepartmentsWithTeamLeadAsync(memberDeptIds, cancellationToken);

                var deptsWithoutTeamLead = memberDeptIds.Where(d => !deptIdsWithTeamLead.Contains(d)).ToList();
                var deptsWithTeamLead = deptIdsWithTeamLead.Where(d => memberDeptIds.Contains(d)).ToList();

                query = query.Where(r =>
                    // Depts they lead: everything in the department
                    (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                    // Raised by their own team, wherever it went
                    || (r.SupervisorId.HasValue && teamMemberIds.Contains(r.SupervisorId.Value))
                    // Member depts without a team lead: unassigned requests are visible to the whole department
                    || (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                        && (r.AssignedToId == null || r.AssignedToId == Guid.Empty || r.AssignedToId == engineer.Id))
                    // Member depts with a team lead: only visible once assigned to this engineer
                    || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.AssignedToId == engineer.Id)
                    || r.AssignedToId == engineer.Id
                    || r.SupervisorId == engineer.Id
                    || (isInNotifyLaborDept && r.StatusId == s.Completed));
            }
            else
            {
                query = query.Where(r =>
                    r.SupervisorId == engineer.Id
                    || r.AssignedToId == engineer.Id
                    || (isInNotifyLaborDept && r.StatusId == s.Completed));
            }
        }
        // Admin/SuperAdmin: sees all requests (only filtered by data params above)

        if (filter.StatusId.HasValue && filter.StatusId.Value != Guid.Empty)
            query = query.Where(r => r.StatusId == filter.StatusId.Value);

        if (filter.AssignToId.HasValue && filter.AssignToId.Value != Guid.Empty)
            query = query.Where(r => r.AssignedToId == filter.AssignToId.Value);

        if (filter.BranchId.HasValue && filter.BranchId.Value != Guid.Empty)
            query = query.Where(r => r.Department != null && r.Department.BranchId == filter.BranchId.Value);

        var requests = await query.ToListAsync(cancellationToken);

        return requests.Select(r => new GetUnifiedRequestDto
        {
            Id = r.Id,
            RequestNumber = r.RequestNumber,
            RequestType = "LaborAttendance",
            ProjectId = r.ProjectId,
            Project = r.Project == null ? null : new GetProjectDto 
            { 
                Id = r.Project.Id, 
                nameEn = r.Project.nameEn, 
                nameAr = r.Project.nameAr 
            },
            DepartmentId = r.DepartmentId,
            Department = r.Department == null ? null : new GetDepartmentDto 
            { 
                Id = r.Department.Id, 
                nameEn = r.Department.nameEn, 
                nameAr = r.Department.nameAr,
                RequiresGoodsReceipt = r.Department.RequiresGoodsReceipt,
                hasSpecialFields = r.Department.hasSpecialFields
            },
            RequestedById = r.SupervisorId,
            RequestedBy = r.Supervisor == null ? null : new GetEngineerDto 
            { 
                Id = r.Supervisor.Id, 
                nameEn = r.Supervisor.nameEn, 
                nameAr = r.Supervisor.nameAr 
            },
            AssignedToId = r.AssignedToId,
            AssignedTo = r.AssignedTo == null ? null : new GetEngineerDto 
            { 
                Id = r.AssignedTo.Id, 
                nameEn = r.AssignedTo.nameEn, 
                nameAr = r.AssignedTo.nameAr 
            },
            StatusId = r.StatusId,
            Status = r.Status == null ? null : new GetDropDownStatusDto { Id = r.Status.Id, nameEn = r.Status.nameEn, nameAr = r.Status.nameAr, Code = r.Status.Code, Kind = r.Status.Kind, orderNumber = r.Status.orderNumber, iconName = r.Status.iconName },
            Notes = r.Notes,
            CreatedDate = r.CreatedDate,
            SiteName = r.SiteName,
            AttendanceDate = r.AttendanceDate,
            SupervisorId = r.SupervisorId,
            Supervisor = r.Supervisor == null ? null : new GetEngineerDto 
            { 
                Id = r.Supervisor.Id, 
                nameEn = r.Supervisor.nameEn, 
                nameAr = r.Supervisor.nameAr 
            },
            TotalAmount = r.Records.Sum(rec => rec.TotalAmount),
            // Include worker/labor records for finance department review
            LaborRecords = r.Records.Select(rec => new GetLaborAttendanceRecordDto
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
            EngineerRequestAttachments = r.Attachments == null ? new() : r.Attachments.Select(a => new GetAttachmentDto { Id = a.Id, Key = a.Key, FileName = a.FileName, Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url }).ToList(),
            EngineerRequestActivites = r.Activities == null ? new() : r.Activities.Select(a => new GetEngineerRequestActiviteDto
            {
                Id = a.Id,
                EngineerRequestId = r.Id,
                EngineerId = a.EngineerId,
                EngineerName = a.Engineer != null ? $"{a.Engineer.nameEn} / {a.Engineer.nameAr}" : null,
                StatusId = a.ToStatusId,
                StatusName = a.ToStatus != null ? $"{a.ToStatus.nameEn} / {a.ToStatus.nameAr}" : null,
                ActionType = a.ActionType,
                Comments = a.Comments,
                CreatedDate = a.CreatedDate
            }).OrderByDescending(a => a.CreatedDate).ToList(),
            EngineerRequestNotes = r.Activities == null ? new() : r.Activities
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
        }).ToList();
    }

    private async Task<List<GetUnifiedRequestDto>> GetFinancialClearancesForUnifiedAsync(
        Engineer engineer,
        EngineerRequestParticipationFilterDto filter,
        CancellationToken cancellationToken)
    {
        var query = _db.FinancialClearances
            .Include(r => r.Project)
            .Include(r => r.Department)
            .Include(r => r.RequestedBy)
            .Include(r => r.AssignedTo)
            .Include(r => r.Status)
            .Include(r => r.Items)
            .Include(r => r.Attachments)
            .Include(r => r.Activities).ThenInclude(a => a.Engineer)
            .Include(r => r.Activities).ThenInclude(a => a.ToStatus)
            .Where(r => !r.IsDeleted)
            .AsNoTracking();

        // Role-based visibility (mirrors GetLaborAttendanceRequestsForUnifiedAsync):
        // admins see all; team leads see their departments' requests (so they can assign
        // them) plus ones assigned to / created by them; everyone else sees only their own
        // requests or requests assigned to them.
        var financialRoles = CurrentUser.Roles;
        var isFinancialAdmin = financialRoles.Any(r =>
            r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase) ||
            r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

        if (!isFinancialAdmin)
        {
            var fcStatus = await StatusResolver.LoadRequestStatusIdsAsync(_db);

            var teamLeadDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer)
                .Select(ed => ed.DepartmentId)
                .ToListAsync(cancellationToken);

            if (!teamLeadDeptIds.Any() && engineer.DepartmentId.HasValue)
            {
                var isTeamLeadViaRoles = await (from userRole in _db.UserRoles
                                                join role in _db.Roles on userRole.RoleId equals role.Id
                                                where userRole.UserId == engineer.ApplicationUserId
                                                      && role.Name == RoleNames.Teamleadengineer
                                                select role.Id).AnyAsync(cancellationToken);
                if (isTeamLeadViaRoles)
                    teamLeadDeptIds.Add(engineer.DepartmentId.Value);
            }

            // Is this engineer in any department with NotifyAfterFinancialClearanceApprove = true?
            var isInNotifyFCDept = await _db.EngineerDepartments
                .AnyAsync(ed => ed.EngineerId == engineer.Id && ed.Department!.NotifyAfterFinancialClearanceApprove && !ed.Department.IsDeleted, cancellationToken);
            if (!isInNotifyFCDept && engineer.DepartmentId.HasValue)
                isInNotifyFCDept = await _db.Departmentes
                    .AnyAsync(d => d.Id == engineer.DepartmentId.Value && d.NotifyAfterFinancialClearanceApprove && !d.IsDeleted, cancellationToken);

            // Departments this engineer belongs to (via EngineerDepartments + legacy DepartmentId)
            var allEngineerDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineer.Id)
                .Select(ed => ed.DepartmentId)
                .ToListAsync(cancellationToken);

            if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
                allEngineerDeptIds.Add(engineer.DepartmentId.Value);

            if (allEngineerDeptIds.Any())
            {
                // Decided per department so that leading one department and being a member of
                // another are both in scope in the same feed.
                var memberDeptIds = allEngineerDeptIds.Where(d => !teamLeadDeptIds.Contains(d)).ToList();

                // Clearances raised by their own team, wherever they were raised to.
                var teamMemberIds = await GetTeamMemberEngineerIdsAsync(teamLeadDeptIds, engineer.Id, cancellationToken);

                var deptIdsWithTeamLead = await GetDepartmentsWithTeamLeadAsync(memberDeptIds, cancellationToken);

                var deptsWithoutTeamLead = memberDeptIds.Where(d => !deptIdsWithTeamLead.Contains(d)).ToList();
                var deptsWithTeamLead = deptIdsWithTeamLead.Where(d => memberDeptIds.Contains(d)).ToList();

                query = query.Where(r =>
                    (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                    // Raised by their own team, wherever it went
                    || (r.RequestedById.HasValue && teamMemberIds.Contains(r.RequestedById.Value))
                    || (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                        && (r.AssignedToId == null || r.AssignedToId == Guid.Empty || r.AssignedToId == engineer.Id))
                    || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.AssignedToId == engineer.Id)
                    || r.AssignedToId == engineer.Id
                    || r.RequestedById == engineer.Id
                    || (isInNotifyFCDept && r.StatusId == fcStatus.Completed));
            }
            else
            {
                query = query.Where(r =>
                    r.RequestedById == engineer.Id
                    || r.AssignedToId == engineer.Id
                    || (isInNotifyFCDept && r.StatusId == fcStatus.Completed));
            }
        }

        if (filter.ProjectId.HasValue && filter.ProjectId.Value != Guid.Empty)
            query = query.Where(r => r.ProjectId == filter.ProjectId.Value);

        if (filter.StatusId.HasValue && filter.StatusId.Value != Guid.Empty)
            query = query.Where(r => r.StatusId == filter.StatusId.Value);

        if (filter.AssignToId.HasValue && filter.AssignToId.Value != Guid.Empty)
            query = query.Where(r => r.AssignedToId == filter.AssignToId.Value);

        if (filter.BranchId.HasValue && filter.BranchId.Value != Guid.Empty)
            query = query.Where(r => r.Department != null && r.Department.BranchId == filter.BranchId.Value);

        var requests = await query.ToListAsync(cancellationToken);

        return requests.Select(r => new GetUnifiedRequestDto
        {
            Id = r.Id,
            RequestNumber = r.ClearanceNumber,
            RequestType = "FinancialClearance",
            ProjectId = r.ProjectId,
            Project = r.Project == null ? null : new GetProjectDto 
            { 
                Id = r.Project.Id, 
                nameEn = r.Project.nameEn, 
                nameAr = r.Project.nameAr 
            },
            RequestedById = r.RequestedById,
            RequestedBy = r.RequestedBy == null ? null : new GetEngineerDto
            {
                Id = r.RequestedBy.Id,
                nameEn = r.RequestedBy.nameEn,
                nameAr = r.RequestedBy.nameAr
            },
            AssignedToId = r.AssignedToId,
            AssignedTo = r.AssignedTo == null ? null : new GetEngineerDto
            {
                Id = r.AssignedTo.Id,
                nameEn = r.AssignedTo.nameEn,
                nameAr = r.AssignedTo.nameAr
            },
            StatusId = r.StatusId,
            Status = r.Status == null ? null : new GetDropDownStatusDto { Id = r.Status.Id, nameEn = r.Status.nameEn, nameAr = r.Status.nameAr, Code = r.Status.Code, Kind = r.Status.Kind, orderNumber = r.Status.orderNumber, iconName = r.Status.iconName },
            Notes = r.Notes,
            CreatedDate = r.CreatedDate,
            DepartmentId = r.DepartmentId,
            Department = r.Department == null ? null : new GetDepartmentDto
            {
                Id = r.Department.Id,
                nameEn = r.Department.nameEn,
                nameAr = r.Department.nameAr,
                RequiresGoodsReceipt = r.Department.RequiresGoodsReceipt,
                hasSpecialFields = r.Department.hasSpecialFields
            },
            StartDate = r.FromDate,
            EndDate = r.ToDate,
            ClearanceNumber = r.ClearanceNumber,
            EmployeeName = r.EmployeeName,
            AdvanceAmount = r.AdvanceAmount,
            SpentAmount = r.SpentAmount,
            RemainingAmount = r.RemainingAmount,
            FinancialClearanceItems = r.Items == null ? new() : r.Items.Select(i => new GetFinancialClearanceItemDto { Id = i.Id, Code = i.EffectiveCode, SubmittedCode = i.Code, IsCodeChanged = i.ApprovedCode != null, ItemName = i.ItemName, Description = i.Description, Value = i.Value, ApprovedValue = i.ApprovedValue, EffectiveValue = i.EffectiveValue, IsValueChanged = i.EffectiveValue != i.Value, IsExcluded = i.IsExcluded, ExclusionReason = i.ExclusionReason }).ToList(),
            EngineerRequestAttachments = r.Attachments == null ? new() : r.Attachments.Select(a => new GetAttachmentDto { Id = a.Id, Key = a.Key, FileName = a.FileName, Extension = a.Extension, FileSize = a.FileSize, Url = _storageService.GetPreSignedUrl(a.Key) ?? a.Url }).ToList(),
            EngineerRequestActivites = r.Activities == null ? new() : r.Activities.Select(a => new GetEngineerRequestActiviteDto
            {
                Id = a.Id,
                EngineerRequestId = r.Id,
                EngineerId = a.EngineerId,
                EngineerName = a.Engineer != null ? $"{a.Engineer.nameEn} / {a.Engineer.nameAr}" : null,
                StatusId = a.ToStatusId,
                StatusName = a.ToStatus != null ? $"{a.ToStatus.nameEn} / {a.ToStatus.nameAr}" : null,
                ActionType = a.ActionType,
                Comments = a.Comments,
                CreatedDate = a.CreatedDate
            }).OrderByDescending(a => a.CreatedDate).ToList(),
            EngineerRequestNotes = r.Activities == null ? new() : r.Activities
                .Where(a => !string.IsNullOrWhiteSpace(a.Comments)
                         || r.Attachments.Any(att => Math.Abs((att.CreatedDate - a.CreatedDate).TotalSeconds) <= 30))
                .OrderBy(a => a.CreatedDate)
                .Select(a => new GetEngineerRequestNotesDto
                {
                    Id          = a.Id,
                    note        = a.Comments,
                    EngineerId  = a.EngineerId,
                    Engineer    = a.Engineer == null ? null : new GetEngineerDto { Id = a.Engineer.Id, nameEn = a.Engineer.nameEn, nameAr = a.Engineer.nameAr },
                    CreatedDate = a.CreatedDate,
                    Attachments = r.Attachments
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
        }).ToList();
    }

    // ---------------- GET REQUESTS BY STATUS FOR ENGINEER ----------------
    public async Task<GetRequestsByStatusResponseDto> GetRequestsByStatusForEngineerAsync(
        GetRequestsByStatusFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var empty = new GetRequestsByStatusResponseDto { PageNumber = filter.PageIndex, PageSize = filter.PageSize };
        try
        {
            // Reuse the unified helpers with a status filter — mirrors GetCreatedRequestOrapplaied.
            // DepartmentId stays optional: with nothing passed the feed covers every department
            // the caller belongs to, so they never have to switch department to see their work.
            var participationFilter = new EngineerRequestParticipationFilterDto
            {
                PageIndex    = 1,
                PageSize     = int.MaxValue,
                StatusId     = filter.StatusId,
                DepartmentId = filter.DepartmentId,
                BranchId     = filter.BranchId,
                ProjectId    = filter.ProjectId,
                AssignToId   = filter.AssignToId
            };

            // EngineerRequests (role-filtered, includes InternalRequest rows)
            var engineerPage = await GetEngineerRequestsWithOriginalLogicAsync(participationFilter, cancellationToken);
            var all = engineerPage.Items.ToList();

            var engineer = await _db.Engineers
                .Include(x => x.ApplicationUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ApplicationUserId == Guid.Parse(CurrentUser.UserId), cancellationToken);

            if (engineer != null)
            {
                var transfers = await GetTransferRequestsForUnifiedAsync(engineer, participationFilter, cancellationToken);
                all.AddRange(transfers);

                var labor = await GetLaborAttendanceRequestsForUnifiedAsync(engineer, participationFilter, cancellationToken);
                all.AddRange(labor);

                var financial = await GetFinancialClearancesForUnifiedAsync(engineer, participationFilter, cancellationToken);
                all.AddRange(financial);
            }

            // Label each row with its department/branch and why it is visible, then apply the
            // optional narrowing filters. Counts below are taken after filtering so the summary
            // always matches the items.
            var context = await GetCurrentUserDepartmentContextAsync(cancellationToken);
            await EnrichWithUserContextAsync(all, context, cancellationToken);

            if (!string.IsNullOrWhiteSpace(filter.RequestType))
                all = all.Where(r => string.Equals(r.RequestType, filter.RequestType, StringComparison.OrdinalIgnoreCase)).ToList();

            all = ApplyDepartmentIdsFilter(all, filter.DepartmentIds);
            all = ApplyParticipationScope(all, filter.Scope);

            all = all.OrderByDescending(r => r.CreatedDate).ToList();

            int erCount       = all.Count(r => r.RequestType == "EngineerRequest" || r.RequestType == "InternalRequest");
            int transferCount = all.Count(r => r.RequestType == "TransferRequest");
            int laborCount    = all.Count(r => r.RequestType == "LaborAttendance");
            int financialCount= all.Count(r => r.RequestType == "FinancialClearance");
            int totalCount    = all.Count;

            var paged = all
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToList();

            int totalPages = (int)Math.Ceiling(totalCount / (double)filter.PageSize);
            return new GetRequestsByStatusResponseDto
            {
                Items                   = paged,
                PageNumber              = filter.PageIndex,
                PageSize                = filter.PageSize,
                TotalPages              = totalPages,
                TotalCount              = totalCount,
                FirstItemOnPage         = totalCount == 0 ? 0 : (filter.PageIndex - 1) * filter.PageSize + 1,
                LastItemOnPage          = Math.Min(filter.PageIndex * filter.PageSize, totalCount),
                IsFirstPage             = filter.PageIndex == 1,
                IsLastPage              = filter.PageIndex >= totalPages,
                EngineerRequestCount    = erCount,
                TransferCount           = transferCount,
                LaborCount              = laborCount,
                FinancialClearanceCount = financialCount,
                AssignedToMeCount       = all.Count(r => r.IsAssignedToMe),
                CreatedByMeCount        = all.Count(r => r.IsCreatedByMe),
                DepartmentSummaries     = BuildDepartmentSummaries(all, context)
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetRequestsByStatusForEngineerAsync failed for user {UserId}", CurrentUser.UserId);
            return empty;
        }
    }

    public async Task<bool> DepartmentHasTeamLeadAsync(Guid departmentId)
    {
        var teamleadRoleName = RoleNames.Teamleadengineer;

        // Check via EngineerDepartments (multi-department role assignment).
        // A soft-deleted engineer cannot sign in, so counting one as the lead leaves the department
        // looking led while nobody can act: every member is told only the team lead may act, and
        // the "lead" no longer exists. The soft-delete filter already excludes them from
        // _db.Engineers below; EngineerDepartments rows outlive their engineer's deletion, so this
        // side has to say so explicitly.
        var hasViaDepRole = await _db.EngineerDepartments
            .AnyAsync(ed => ed.DepartmentId == departmentId
                         && ed.Engineer != null && !ed.Engineer.IsDeleted
                         && ed.Role != null && ed.Role.Name == teamleadRoleName);

        if (hasViaDepRole) return true;

        // Fallback: check via legacy DepartmentId + global UserRoles
        return await (from eng in _db.Engineers
                      join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                      join role in _db.Roles on userRole.RoleId equals role.Id
                      where eng.DepartmentId == departmentId && role.Name == teamleadRoleName
                      select eng.Id).AnyAsync();
    }

    /// <summary>
    /// Who should be told that a request has landed in <paramref name="departmentId"/>: the team
    /// lead alone when the department has one, otherwise every member so somebody can pick it up.
    ///
    /// "Has a team lead" has to mean here exactly what it means in
    /// <see cref="GetDepartmentsWithTeamLeadAsync"/>, which decides who may *see* the request. When
    /// the two disagree the push goes to people every list then refuses: they tap the notification
    /// and get "Engineer request not found." That is why the legacy source — Engineers.DepartmentId
    /// plus the identity Teamlead-engineer role — is checked here too, and not only the
    /// EngineerDepartments role. Soft-deleted engineers count as neither lead nor member: a deleted
    /// "lead" would swallow the notification into an account that can no longer sign in and stop
    /// the whole-department fallback from ever running.
    ///
    /// Callers must pass the department that *currently holds* the request. A workflow's first
    /// stage moves a new request out of the department the requester picked, so a lead resolved
    /// before <c>AttachAsync</c> answers for the wrong department — it used to, and a lead-less
    /// origin department then broadcast the push to every member of the stage's department.
    /// </summary>
    private async Task<List<Guid>> ResolveDepartmentNotificationRecipientsAsync(
        Guid? departmentId,
        CancellationToken cancellationToken = default)
    {
        if (departmentId is null || departmentId == Guid.Empty) return new List<Guid>();
        var deptId = departmentId.Value;

        var leads = await _db.EngineerDepartments
            .Where(ed => ed.DepartmentId == deptId
                      && ed.Engineer != null && !ed.Engineer.IsDeleted
                      && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer)
            .Select(ed => ed.Engineer!.ApplicationUserId)
            .ToListAsync(cancellationToken);

        if (leads.Count == 0)
        {
            leads = await (from eng in _db.Engineers
                           join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                           join role in _db.Roles on userRole.RoleId equals role.Id
                           where eng.DepartmentId == deptId && role.Name == RoleNames.Teamleadengineer
                           select eng.ApplicationUserId)
                          .ToListAsync(cancellationToken);
        }

        if (leads.Count > 0)
            return leads.Distinct().Where(id => id != Guid.Empty).ToList();

        var members = await _db.EngineerDepartments
            .Where(ed => ed.DepartmentId == deptId && ed.Engineer != null && !ed.Engineer.IsDeleted)
            .Select(ed => ed.Engineer!.ApplicationUserId)
            .ToListAsync(cancellationToken);

        var legacyMembers = await _db.Engineers
            .Where(e => e.DepartmentId == deptId && !e.IsDeleted)
            .Select(e => e.ApplicationUserId)
            .ToListAsync(cancellationToken);

        return members.Union(legacyMembers).Distinct().Where(id => id != Guid.Empty).ToList();
    }

    /// <summary>
    /// Which of <paramref name="departmentIds"/> actually have a team lead — the bulk form of
    /// <see cref="DepartmentHasTeamLeadAsync"/>, and the single definition every visibility rule
    /// in this class must use.
    ///
    /// "Has a team lead" decides who may see an unassigned request: a department with a lead shows
    /// it to the lead alone, one without shows it to every member so somebody can pick it up. The
    /// rule was previously written out by hand at each call site, and those copies counted a
    /// soft-deleted engineer as the lead, while <see cref="DepartmentHasTeamLeadAsync"/> — used by
    /// the badge counts — did not. The department then looked led to the lists and lead-less to the
    /// counts: the badge said six and every list came back empty. An EngineerDepartments row
    /// outlives the engineer's deletion, so the soft-delete has to be stated on this side; the
    /// legacy branch below reads _db.Engineers, where the global filter already excludes them.
    /// </summary>
    private async Task<List<Guid>> GetDepartmentsWithTeamLeadAsync(
        IReadOnlyCollection<Guid> departmentIds,
        CancellationToken cancellationToken = default)
    {
        if (departmentIds is null || departmentIds.Count == 0)
            return new List<Guid>();

        var ids = departmentIds.Distinct().ToList();

        var viaDepartmentRole = await (from ed in _db.EngineerDepartments
                                       join role in _db.Roles on ed.RoleId equals role.Id
                                       where ids.Contains(ed.DepartmentId)
                                             && role.Name == RoleNames.Teamleadengineer
                                             && ed.Engineer != null && !ed.Engineer.IsDeleted
                                       select ed.DepartmentId)
                                      .Distinct()
                                      .ToListAsync(cancellationToken);

        var viaLegacyColumn = await (from eng in _db.Engineers
                                     join userRole in _db.UserRoles on eng.ApplicationUserId equals userRole.UserId
                                     join role in _db.Roles on userRole.RoleId equals role.Id
                                     where ids.Contains(eng.DepartmentId ?? Guid.Empty)
                                           && role.Name == RoleNames.Teamleadengineer
                                     select eng.DepartmentId!.Value)
                                    .Distinct()
                                    .ToListAsync(cancellationToken);

        foreach (var id in viaLegacyColumn.Where(id => !viaDepartmentRole.Contains(id)))
            viaDepartmentRole.Add(id);

        return viaDepartmentRole;
    }

    // ---------------- GET REQUEST ACTIVITIES ----------------
    public async Task<List<GetEngineerRequestActiviteDto>> GetRequestActivitiesAsync(Guid requestId)
    {
        var activities = await _db.EngineerRequestActivites
            .Include(a => a.Engineer)
            .Include(a => a.Status)
            .Where(a => a.EngineerRequestId == requestId)
            .OrderByDescending(a => a.CreatedDate)
            .AsNoTracking()
            .ToListAsync();

        var activitiesDto = activities.Select(a => new GetEngineerRequestActiviteDto
        {
            Id = a.Id,
            EngineerRequestId = a.EngineerRequestId,
            EngineerId = a.EngineerId,
            EngineerName = a.Engineer != null ? $"{a.Engineer.nameEn} / {a.Engineer.nameAr}" : null,
            StatusId = a.StatusId,
            StatusName = a.Status != null ? $"{a.Status.nameEn} / {a.Status.nameAr}" : null,
            ActionType = a.ActionType,
            Comments = a.Comments,
            CreatedDate = a.CreatedDate
        }).ToList();

        return activitiesDto;
    }

    // ---------------- GET ENGINEER REQUEST COUNT BY STATUS ----------------
    public async Task<List<GetEngineerRequestCountByStatusDto>> GetEngineerRequestCountByStatusAsync(Guid engineerId)
    {
        var roles = CurrentUser.Roles;
        var isAdmin = roles.Any(r => r.Equals(RoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase)
                                  || r.Equals(RoleNames.Admin, StringComparison.OrdinalIgnoreCase));

        // Load engineer — may be null for SuperAdmin with no Engineer record
        var engineer = await _db.Engineers
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == engineerId);

        var teamLeadDeptIds = new List<Guid>();
        var allEngineerDeptIds = new List<Guid>();

        if (engineer is not null)
        {
            // Get all departments where engineer is a TeamLead (via EngineerDepartments)
            teamLeadDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineerId && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer)
                .Select(ed => ed.DepartmentId)
                .ToListAsync();

            // Fallback: check via legacy DepartmentId + global UserRoles
            if (!teamLeadDeptIds.Any() && engineer.DepartmentId.HasValue)
            {
                var isTeamLeadViaRoles = await (from userRole in _db.UserRoles
                                                join role in _db.Roles on userRole.RoleId equals role.Id
                                                where userRole.UserId == engineer.ApplicationUserId
                                                      && role.Name == RoleNames.Teamleadengineer
                                                select role.Id).AnyAsync();
                if (isTeamLeadViaRoles)
                    teamLeadDeptIds.Add(engineer.DepartmentId.Value);
            }

            // Get all departments this engineer belongs to
            allEngineerDeptIds = await _db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineerId)
                .Select(ed => ed.DepartmentId)
                .ToListAsync();

            // Include the active department if set
            if (engineer.DepartmentId.HasValue && !allEngineerDeptIds.Contains(engineer.DepartmentId.Value))
                allEngineerDeptIds.Add(engineer.DepartmentId.Value);
        }

        bool isSiteEngineerForTransfer = roles.Any(r => r.Equals(RoleNames.Siteengineer, StringComparison.OrdinalIgnoreCase));

        // Computed once and reused across EngineerRequest/Labor/Financial counts below. Split per
        // department rather than per user, so that leading one department and being a member of
        // another both count: departments the engineer is only a member of are classified by
        // whether they have a team lead at all (→ unassigned requests there are visible to the
        // whole department) or not (→ only assigned ones).
        var memberDeptIds = allEngineerDeptIds.Where(d => !teamLeadDeptIds.Contains(d)).ToList();

        // Raised by the team they lead, wherever it went — must mirror the feeds, otherwise the
        // badge counts and the lists they open disagree.
        var teamMemberIds = isAdmin
            ? new List<Guid>()
            : await GetTeamMemberEngineerIdsAsync(teamLeadDeptIds, engineerId, default);

        // Same helper the feeds use, so a badge count and the list it opens can never disagree
        // about whether a department has a lead. (This used to call DepartmentHasTeamLeadAsync once
        // per department; the bulk form is the same rule in two queries instead of 2N.)
        var deptsWithoutTeamLead = new List<Guid>();
        var deptsWithTeamLead = new List<Guid>();
        if (!isAdmin && memberDeptIds.Any())
        {
            deptsWithTeamLead = await GetDepartmentsWithTeamLeadAsync(memberDeptIds);
            deptsWithoutTeamLead = memberDeptIds.Where(d => !deptsWithTeamLead.Contains(d)).ToList();
            deptsWithTeamLead = deptsWithTeamLead.Where(d => memberDeptIds.Contains(d)).ToList();
        }

        // ── EngineerRequest count (all types — same visibility as GetRequestsByStatusForEngineerAsync) ──
        IQueryable<EngineerRequest> baseQuery = _db.EngineerRequests
            .Where(er => !er.IsDeleted);

        if (!isAdmin)
        {
            if (allEngineerDeptIds.Any())
            {
                baseQuery = baseQuery.Where(er =>
                    (er.DepartmentId.HasValue && teamLeadDeptIds.Contains(er.DepartmentId.Value))
                    || (er.EngineerId.HasValue && teamMemberIds.Contains(er.EngineerId.Value))
                    || (er.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(er.DepartmentId.Value)
                        && (er.assignToId == null || er.assignToId == Guid.Empty || er.assignToId == engineerId))
                    || (er.DepartmentId.HasValue && deptsWithTeamLead.Contains(er.DepartmentId.Value) && er.assignToId == engineerId)
                    || er.assignToId == engineerId
                    || er.EngineerId == engineerId);
            }
            else
            {
                baseQuery = baseQuery.Where(er => er.EngineerId == engineerId || er.assignToId == engineerId);
            }
        }

        var engineerRequestGroups = await baseQuery
            .GroupBy(er => er.StatusId)
            .Select(g => new { StatusId = g.Key, Count = g.Count() })
            .ToListAsync();

        // Get all statuses
        var allStatuses = await _db.Statuses
            .AsNoTracking()
            .Select(s => new { s.Id, s.nameEn, s.nameAr })
            .ToListAsync();

        var erDict = engineerRequestGroups.ToDictionary(x => x.StatusId, x => x.Count);

        var requestCounts = allStatuses
            .Select(s => new GetEngineerRequestCountByStatusDto
            {
                StatusId     = s.Id,
                StatusName   = s.nameEn,
                StatusNameAr = s.nameAr ?? string.Empty,
                Count        = erDict.ContainsKey(s.Id) ? erDict[s.Id] : 0
            })
            .OrderBy(x => x.StatusName)
            .ToList();

        // --- Transfer Request counts ---
        // Mirrors GetTransferRequestsForUnifiedAsync exactly, INCLUDING its early "not visible at
        // all" gate: Site Engineers and Admins always see transfers; anyone else only sees them if
        // they belong to a NotifyOnTransferComplete department. A Team Lead/Office Engineer with no
        // such department gets zero transfers here, same as the appliedOrCreatedReqeust list — that
        // early gate must run BEFORE the RequestedById/destination-project checks below, otherwise
        // this count can include transfers the unified list would never actually return.
        var hasNotifyDeptsForCount = allEngineerDeptIds.Any() && await _db.Departmentes
            .AnyAsync(d => allEngineerDeptIds.Contains(d.Id) && d.NotifyOnTransferComplete);

        if (isAdmin || isSiteEngineerForTransfer || hasNotifyDeptsForCount)
        {
            var transferProjectIds = await _db.EngineerProjects
                .Where(ep => ep.EngineerId == engineerId)
                .Select(ep => ep.ProjectId)
                .ToListAsync();

            var transferBranchIds = hasNotifyDeptsForCount
                ? await _db.Departmentes
                    .Where(d => allEngineerDeptIds.Contains(d.Id) && !d.IsDeleted)
                    .Select(d => d.BranchId)
                    .Distinct()
                    .ToListAsync()
                : new List<Guid>();

            IQueryable<TransferRequest> transferQuery = _db.TransferRequests
                .Where(r => !r.IsDeleted);

            var tsForCount = await StatusResolver.LoadRequestStatusIdsAsync(_db);

            if (!isAdmin)
            {
                if (hasNotifyDeptsForCount)
                    // Mirror the updated GetTransferRequestsForUnifiedAsync: notify-dept members
                    // count their own requests (any status) + Completed transfers in their branch.
                    transferQuery = transferQuery.Where(r =>
                        r.RequestedById == engineerId
                        || (r.StatusId == tsForCount.Completed && (
                            (r.SourceProject != null && r.SourceProject.BranchId.HasValue && transferBranchIds.Contains(r.SourceProject.BranchId.Value))
                            || (r.DestinationProject != null && r.DestinationProject.BranchId.HasValue && transferBranchIds.Contains(r.DestinationProject.BranchId.Value))
                            || (r.RequestedBy != null && r.RequestedBy.Department != null && transferBranchIds.Contains(r.RequestedBy.Department.BranchId)))));
                else
                    transferQuery = transferQuery.Where(r =>
                        r.RequestedById == engineerId
                        || (r.DestinationProjectId.HasValue && transferProjectIds.Contains(r.DestinationProjectId.Value)));
            }

            var transferGroups = await transferQuery
                .GroupBy(r => r.StatusId)
                .Select(g => new { StatusId = g.Key, Count = g.Count() })
                .ToListAsync();

            foreach (var tg in transferGroups)
            {
                var existing = requestCounts.FirstOrDefault(x => x.StatusId == tg.StatusId);
                if (existing is not null)
                    existing.TransferCount += tg.Count;
                else if (tg.StatusId.HasValue)
                    requestCounts.Add(new GetEngineerRequestCountByStatusDto
                    {
                        StatusId = tg.StatusId.Value,
                        TransferCount = tg.Count
                    });
            }
        }

        // --- Labor Attendance counts ---
        // Mirrors GetLaborAttendanceRequestsForUnifiedAsync: admins see all, team leads
        // see their departments' requests (plus supervised/assigned), everyone else sees
        // only requests they supervise or are assigned to.
        IQueryable<LaborAttendanceRequest> laborQuery = _db.LaborAttendanceRequests
            .Where(r => !r.IsDeleted);

        if (!isAdmin)
        {
            if (allEngineerDeptIds.Any())
            {
                laborQuery = laborQuery.Where(r =>
                    (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                    || (r.SupervisorId.HasValue && teamMemberIds.Contains(r.SupervisorId.Value))
                    || (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                        && (r.AssignedToId == null || r.AssignedToId == Guid.Empty || r.AssignedToId == engineerId))
                    || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.AssignedToId == engineerId)
                    || r.AssignedToId == engineerId
                    || r.SupervisorId == engineerId);
            }
            else
            {
                laborQuery = laborQuery.Where(r =>
                    r.SupervisorId == engineerId || r.AssignedToId == engineerId);
            }
        }

        var laborGroups = await laborQuery
            .GroupBy(r => r.StatusId)
            .Select(g => new { StatusId = g.Key, Count = g.Count() })
            .ToListAsync();

        foreach (var lg in laborGroups)
        {
            var existing = requestCounts.FirstOrDefault(x => x.StatusId == lg.StatusId);
            if (existing is not null)
                existing.LaborCount += lg.Count;
            else if (lg.StatusId.HasValue)
                requestCounts.Add(new GetEngineerRequestCountByStatusDto
                {
                    StatusId = lg.StatusId.Value,
                    LaborCount = lg.Count
                });
        }

        // --- Financial Clearance counts ---
        // Mirrors GetFinancialClearancesForUnifiedAsync: admins see all; team leads see their
        // departments' clearances plus ones assigned/requested by them; everyone else sees only
        // ones they requested OR are assigned to.
        IQueryable<FinancialClearance> financialQuery = _db.FinancialClearances.Where(r => !r.IsDeleted);

        if (!isAdmin)
        {
            if (allEngineerDeptIds.Any())
            {
                financialQuery = financialQuery.Where(r =>
                    (r.DepartmentId.HasValue && teamLeadDeptIds.Contains(r.DepartmentId.Value))
                    || (r.RequestedById.HasValue && teamMemberIds.Contains(r.RequestedById.Value))
                    || (r.DepartmentId.HasValue && deptsWithoutTeamLead.Contains(r.DepartmentId.Value)
                        && (r.AssignedToId == null || r.AssignedToId == Guid.Empty || r.AssignedToId == engineerId))
                    || (r.DepartmentId.HasValue && deptsWithTeamLead.Contains(r.DepartmentId.Value) && r.AssignedToId == engineerId)
                    || r.AssignedToId == engineerId
                    || r.RequestedById == engineerId);
            }
            else
            {
                financialQuery = financialQuery.Where(r =>
                    r.RequestedById == engineerId || r.AssignedToId == engineerId);
            }
        }

        var financialGroups = await financialQuery
            .GroupBy(r => r.StatusId)
            .Select(g => new { StatusId = g.Key, Count = g.Count() })
            .ToListAsync();

        foreach (var fg in financialGroups)
        {
            var existing = requestCounts.FirstOrDefault(x => x.StatusId == fg.StatusId);
            if (existing is not null)
                existing.FinancialClearanceCount += fg.Count;
            else if (fg.StatusId.HasValue)
                requestCounts.Add(new GetEngineerRequestCountByStatusDto
                {
                    StatusId = fg.StatusId.Value,
                    FinancialClearanceCount = fg.Count
                });
        }

        return requestCounts;
    }

    public async Task ProcessScheduledStatusUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var now = Contracting.Shared.Common.DateTimeHelper.DateTimeNow;

        var statuses = await _db.Statuses
            .AsNoTracking()
            .Select(s => new StatusKindProjection(s.Id, s.Kind, s.nameEn, s.nameAr, s.Code))
            .ToListAsync(cancellationToken);

        var inProgressStatusId = FindStatusIdByKind(statuses, StatusKinds.InProgress);
        var delayedStatusId = FindStatusIdByKind(statuses, StatusKinds.Delayed);
        var completedStatusIds = ExtractStatusIds(statuses, StatusKinds.Completed);
        var newPendingStatusIds = ExtractStatusIds(statuses, StatusKinds.New);

        var activities = new List<EngineerRequestActivite>();

        // Workflow-driven requests are excluded from both automatic status moves below. Their
        // status belongs to the stage they are sitting at, so shifting it on a timer would leave
        // the request showing a status its stage does not map to, and would fake an approval that
        // nobody gave. Date tracking for those requests is reporting only.

        // Move requests to InProgress when they have planning dates.
        // This covers requests whose start date has arrived and also requests with future planned dates.
        //
        // Internal requests are stricter: their dates are set by the requester on create, so having
        // dates does not mean anyone took the work. A New one moves only once it is assigned and its
        // start day has arrived. (Dates set through take-action already move the status right there.)
        if (inProgressStatusId.HasValue && newPendingStatusIds.Count > 0)
        {
            var startCandidates = await _db.EngineerRequests
                .Where(r => r.CurrentStageId == null)
                .Where(r => r.startDate.HasValue
                            || (r.endDate.HasValue && r.endDate.Value > now))
                .Where(r => newPendingStatusIds.Contains(r.StatusId))
                .Where(r => r.startDate.HasValue
                            || r.endDate.HasValue)
                .Where(r => r.RequestType != "InternalRequest"
                            || (r.assignToId != null && r.startDate <= now))
                .ToListAsync(cancellationToken);

            foreach (var request in startCandidates)
            {
                request.StatusId = inProgressStatusId.Value;
                activities.Add(CreateAutomaticActivity(request, inProgressStatusId.Value));
            }
        }

        // For endDate: Only change to Delayed if current status is InProgress
        // This ensures we only auto-update once when the end date passes
        // If user changes status after delay, it won't be changed back to Delayed
        if (delayedStatusId.HasValue && inProgressStatusId.HasValue)
        {
            // A request only becomes Delayed once its end-date DAY has fully ended — i.e. we are now
            // on a later calendar day than endDate. Because endDate is stored at the start of its day
            // (midnight), comparing against the start of today keeps the request InProgress for the
            // whole of its end-date day and flips it to Delayed at midnight the following day, rather
            // than at the start of the end-date day.
            var startOfToday = now.Date;

            var delayCandidates = await _db.EngineerRequests
                .Where(r => r.CurrentStageId == null)
                .Where(r => r.endDate.HasValue
                            && r.endDate.Value < startOfToday
                            && r.StatusId == inProgressStatusId.Value
                            && !completedStatusIds.Contains(r.StatusId))
                .ToListAsync(cancellationToken);

            foreach (var request in delayCandidates)
            {
                request.StatusId = delayedStatusId.Value;
                activities.Add(CreateAutomaticActivity(request, delayedStatusId.Value));
            }
        }

        if (activities.Count == 0)
        {
            return;
        }

        await _db.EngineerRequestActivites.AddRangeAsync(activities, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static EngineerRequestActivite CreateAutomaticActivity(EngineerRequest request, Guid statusId)
    {
        return new EngineerRequestActivite
        {
            EngineerRequestId = request.Id,
            EngineerId = request.assignToId ?? request.EngineerId,
            StatusId = statusId,
            ActionType = EngineerRequestActionType.StatusChangedAuto.ToString()
        };
    }

    private static Guid? FindStatusIdByKind(IEnumerable<StatusKindProjection> statuses, string kind)
        => statuses.FirstOrDefault(s => s.Is(kind))?.Id;

    private static HashSet<Guid> ExtractStatusIds(IEnumerable<StatusKindProjection> statuses, string kind)
        => statuses.Where(s => s.Is(kind)).Select(s => s.Id).ToHashSet();

    private sealed record StatusKindProjection(Guid Id, string? Kind, string? NameEn, string? NameAr, string? Code)
    {
        public bool Is(string kind) => StatusKindResolver.Is(kind, Kind, Code, NameEn, NameAr);
    }

    public async Task<ErrorOr<bool>> ConfirmDeliveryDateAsync(Guid requestId)
    {
        var request = await _db.EngineerRequests
            .FirstOrDefaultAsync(r => r.Id == requestId);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.RequestNotFound]);

        if (request.endDate is null)
            return Error.Validation("Request.NoDeliveryDate", "Cannot confirm delivery date: no end date is set on this request.");

        if (request.IsDeliveryDateConfirmed)
            return Error.Conflict("Request.AlreadyConfirmed", "Delivery date is already confirmed.");

        request.IsDeliveryDateConfirmed = true;
        await _db.SaveChangesAsync();
        return true;
    }

    // ===== GOODS RECEIPT =====

    /// <summary>
    /// Matches submitted goods-receipt line items against a request's <see cref="EngineerRequestSpecialFieldItem"/> rows
    /// and applies the received quantity on each matched row.
    /// Each submitted <c>ItemId</c> may refer to either:
    ///   1) the row's own <c>Id</c> (preferred — always unambiguous), or
    ///   2) that row's <c>ConstructionItemId</c> (fallback — only accepted when exactly one row on the
    ///      request carries that ConstructionItemId, otherwise it is ambiguous and treated as unresolved).
    /// This tolerates clients that naturally send the material/ConstructionItem id instead of the
    /// EngineerRequestSpecialFieldItem row id, without ever silently dropping an update.
    /// Returns the submitted ItemIds that could not be resolved to exactly one row (empty when everything matched).
    /// </summary>
    private static List<Guid> ApplySpecialFieldItemReceivedQuantities(
        IEnumerable<EngineerRequestSpecialFieldItem> requestItems,
        IEnumerable<EngineerRequestSpecialFieldItemReceiptDto> submittedItems)
    {
        var itemsById = requestItems.ToDictionary(i => i.Id);
        var itemsByConstructionItemId = requestItems
            .GroupBy(i => i.ConstructionItemId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var unresolved = new List<Guid>();

        foreach (var submitted in submittedItems)
        {
            EngineerRequestSpecialFieldItem? match = null;

            if (itemsById.TryGetValue(submitted.ItemId, out var byIdMatch))
            {
                // Unambiguous: matched by the row's own primary key.
                match = byIdMatch;
            }
            else if (itemsByConstructionItemId.TryGetValue(submitted.ItemId, out var candidates)
                     && candidates.Count == 1)
            {
                // Fallback: matched by ConstructionItemId, only accepted when there's a single
                // candidate row on this request — otherwise which row to update is ambiguous.
                match = candidates[0];
            }

            if (match is null)
            {
                unresolved.Add(submitted.ItemId);
                continue;
            }

            // An item a review struck off was never ordered, so nothing can be received against it.
            if (match.IsExcluded)
            {
                match.ReceivedQuantity = 0;
                continue;
            }

            // Clamp against what was *approved*, not what was originally requested — after a Cost
            // Control review the approved figure is what the supplier was asked for.
            match.ReceivedQuantity = Math.Max(0, Math.Min(submitted.ReceivedQuantity, match.EffectiveQuantity));
        }

        return unresolved;
    }

    /// <summary>
    /// Same purpose as <see cref="ApplySpecialFieldItemReceivedQuantities"/>, but for generic
    /// list-group special fields (e.g. a "Qty Required" cell in a Procurement materials row
    /// configured via ListGroupKey instead of the ConstructionItem catalog). These rows have no
    /// ConstructionItemId, so ItemId must match the row's own Id - no fallback matching.
    /// The row's own <c>value</c> (parsed as an int, when possible) is treated as "ordered quantity"
    /// and clamps the received amount, mirroring how ConstructionItem rows clamp against Quantity.
    /// Returns the submitted ItemIds that could not be resolved (empty when everything matched).
    /// </summary>
    private static List<Guid> ApplySpecialFieldListItemReceivedQuantities(
        IEnumerable<EngineerRequestSpecialFieldListItem> requestItems,
        IEnumerable<EngineerRequestSpecialFieldItemReceiptDto> submittedItems)
    {
        var itemsById = requestItems.ToDictionary(i => i.Id);
        var unresolved = new List<Guid>();

        foreach (var submitted in submittedItems)
        {
            if (!itemsById.TryGetValue(submitted.ItemId, out var match))
            {
                unresolved.Add(submitted.ItemId);
                continue;
            }

            // A row a review struck off was never ordered, so nothing can be received against it.
            if (match.IsExcluded)
            {
                match.ReceivedQuantity = 0;
                continue;
            }

            var receivedQty = Math.Max(0, submitted.ReceivedQuantity);

            // An approved quantity set by a review supersedes the submitted value as the ceiling.
            var orderedQty = match.ApprovedQuantity
                ?? (int.TryParse(match.value, out var parsed) ? parsed : (int?)null);

            match.ReceivedQuantity = orderedQty.HasValue
                ? Math.Min(receivedQty, orderedQty.Value)
                : receivedQty;
        }

        return unresolved;
    }

    public async Task<ErrorOr<GetAllEngineerRequestDto>> CreateGoodsReceiptAsync(
        Guid requestId,
        CreateGoodsReceiptDto dto)
    {
        var request = await _db.EngineerRequests
            .Include(r => r.Status)
            .Include(r => r.Department)
            .Include(r => r.assignTo)
            .Include(r => r.SpecialFieldItems)
            .Include(r => r.SpecialFieldListItems)
            .FirstOrDefaultAsync(r => r.Id == requestId);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.PurchaseRequestNotFound]);

        if (request.Department == null || !request.Department.RequiresGoodsReceipt)
            return Error.Validation("Request.NotProcurement", "Goods receipts are only supported for procurement department requests.");

        if (!request.NeedsReceiptConfirmation)
        {
            return IsPurchaseClosed(request.Status)
                ? Error.Conflict("Request.AlreadyClosed", _localizer[SharedResourcesKeys.PurchaseRequestAlreadyClosed])
                : Error.Conflict("Request.NotReadyForReceipt", _localizer[SharedResourcesKeys.PurchaseRequestNotReadyForReceipt]);
        }

        var engineer = await _db.Engineers
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.ApplicationUserId == Guid.Parse(CurrentUser.UserId));

        var receipt = new PurchaseRequestReceipt
        {
            EngineerRequestId = request.Id,
            ReceivedById = engineer?.Id,
            ReceiptDate = dto.ReceiptDate ?? DateTimeHelper.Now.DateTime,
            IsPartialReceipt = dto.IsPartialReceipt,
            IsConfirmed = dto.IsConfirmed,
            Notes = dto.Notes,
        };

        await _db.PurchaseRequestReceipts.AddAsync(receipt);

        Guid newStatusId = request.StatusId;
        string actionType;

        if (dto.IsConfirmed)
        {
            // Full or partial receipt confirmed → close the request.
            //
            // A workflow-driven request reaching receipt has already passed its final stage, so
            // it is carrying that stage's (completed-kind) status. Leaving it alone keeps the
            // status and the stage agreeing; only the receipt flag needs clearing.
            if (!request.CurrentStageId.HasValue)
            {
                var closedStatus = await GetPurchaseClosedStatusAsync();
                if (closedStatus != null)
                {
                    newStatusId = closedStatus.Id;
                    request.StatusId = closedStatus.Id;
                }
            }
            request.NeedsReceiptConfirmation = false;
            actionType = EngineerRequestActionType.ClosedOnReceipt.ToString();
        }
        else if (dto.IsPartialReceipt)
        {
            // Partial receipt not yet confirmed → return to office engineer (in-progress).
            //
            // For a workflow-driven request the status belongs to its current stage, so moving it
            // to In Progress would desync the two. It stays on its stage with
            // NeedsReceiptConfirmation still true, which is what keeps it on that department's
            // list; sending it further back is the workflow's own return action.
            if (!request.CurrentStageId.HasValue)
            {
                var statuses = await _db.Statuses
                    .AsNoTracking()
                    .Select(s => new StatusKindProjection(s.Id, s.Kind, s.nameEn, s.nameAr, s.Code))
                    .ToListAsync();
                var inProgressStatusId = FindStatusIdByKind(statuses, StatusKinds.InProgress);
                if (inProgressStatusId.HasValue)
                {
                    newStatusId = inProgressStatusId.Value;
                    request.StatusId = inProgressStatusId.Value;
                }
            }
            actionType = EngineerRequestActionType.PartialReceiptPendingReview.ToString();
        }
        else
        {
            actionType = EngineerRequestActionType.GoodsReceiptRecorded.ToString();
        }

        await _db.EngineerRequestActivites.AddAsync(new EngineerRequestActivite
        {
            EngineerRequestId = request.Id,
            EngineerId = engineer?.Id,
            StatusId = newStatusId,
            ActionType = actionType,
            Comments = dto.Notes,
        });

        // Update received quantities on items
        if (request.SpecialFieldItems != null && request.SpecialFieldItems.Any())
        {
            if (dto.IsPartialReceipt && dto.SpecialFieldItems != null && dto.SpecialFieldItems.Any())
            {
                // Partial receipt: apply the quantities provided by the engineer.
                // Every submitted ItemId must resolve to a real row on this request (by row Id or,
                // when unambiguous, by ConstructionItemId) — otherwise we'd silently persist nothing
                // for that line while still returning 200 OK.
                var unresolved = ApplySpecialFieldItemReceivedQuantities(request.SpecialFieldItems, dto.SpecialFieldItems);
                if (unresolved.Count > 0)
                {
                    return Error.Validation(
                        "SpecialFieldItem.NotFound",
                        $"Item(s) {string.Join(", ", unresolved)} were not found on this request.");
                }
            }
            else if (!dto.IsPartialReceipt)
            {
                // Full receipt: mark all items as fully received
                foreach (var item in request.SpecialFieldItems)
                    item.ReceivedQuantity = item.Quantity;
            }
        }

        // Update received quantities on generic list-group items (e.g. Procurement's
        // "Qty Required" rows configured via ListGroupKey instead of ConstructionItem).
        if (request.SpecialFieldListItems != null && request.SpecialFieldListItems.Any())
        {
            if (dto.IsPartialReceipt && dto.SpecialFieldListItems != null && dto.SpecialFieldListItems.Any())
            {
                var unresolvedListItems = ApplySpecialFieldListItemReceivedQuantities(request.SpecialFieldListItems, dto.SpecialFieldListItems);
                if (unresolvedListItems.Count > 0)
                {
                    return Error.Validation(
                        "SpecialFieldListItem.NotFound",
                        $"Item(s) {string.Join(", ", unresolvedListItems)} were not found on this request.");
                }
            }
            else if (!dto.IsPartialReceipt)
            {
                // Full receipt: for any list-item cell whose value parses as a quantity, mark
                // it fully received. Non-numeric cells (S/N, description, unit, etc.) are untouched.
                foreach (var item in request.SpecialFieldListItems)
                {
                    if (int.TryParse(item.value, out var qty))
                        item.ReceivedQuantity = qty;
                }
            }
        }

        await _db.SaveChangesAsync();

        // Notify assigned office engineer on partial receipt (not confirmed) — needs review
        if (dto.IsPartialReceipt && !dto.IsConfirmed && request.assignToId.HasValue)
        {
            var assignedEngineer = request.assignTo
                ?? await _db.Engineers.FirstOrDefaultAsync(e => e.Id == request.assignToId.Value);

            if (assignedEngineer?.ApplicationUserId is not null && assignedEngineer.ApplicationUserId != Guid.Empty)
            {
                await _notificationService.SendNotificationToUserAsync(
                    assignedEngineer.ApplicationUserId,
                    _localizer.Bilingual(SharedResourcesKeys.NotificationPartialReceiptTitle),
                    _localizer.Bilingual(SharedResourcesKeys.NotificationPartialReceiptBody),
                    request.Id);
            }
        }

        // Notify assigned office engineer when receipt is confirmed (request closed)
        if (dto.IsConfirmed && request.assignToId.HasValue)
        {
            var assignedEngineer = request.assignTo
                ?? await _db.Engineers.FirstOrDefaultAsync(e => e.Id == request.assignToId.Value);

            if (assignedEngineer?.ApplicationUserId is not null && assignedEngineer.ApplicationUserId != Guid.Empty)
            {
                await _notificationService.SendNotificationToUserAsync(
                    assignedEngineer.ApplicationUserId,
                    _localizer.Bilingual(SharedResourcesKeys.NotificationReceiptConfirmedTitle),
                    _localizer.Bilingual(SharedResourcesKeys.NotificationReceiptConfirmedBody),
                    request.Id);
            }
        }

        return await GetEngineerRequestByIdAsync(requestId);
    }

    public async Task<ErrorOr<List<GetGoodsReceiptDto>>> GetGoodsReceiptsAsync(Guid requestId)
    {
        var request = await _db.EngineerRequests
            .AsNoTracking()
            .Include(r => r.Department)
            .FirstOrDefaultAsync(r => r.Id == requestId);

        if (request is null)
            return Error.NotFound("Request.NotFound", _localizer[SharedResourcesKeys.PurchaseRequestNotFound]);

        if (request.Department == null || !request.Department.RequiresGoodsReceipt)
            return Error.Validation("Request.NotProcurement", "Goods receipts are only supported for procurement department requests.");

        var receipts = await _db.PurchaseRequestReceipts
            .AsNoTracking()
            .Where(r => r.EngineerRequestId == requestId)
            .Include(r => r.ReceivedBy)
            .OrderByDescending(r => r.ReceiptDate)
            .ToListAsync();

        return receipts.Select(MapReceiptToDto).ToList();
    }

    // A purchase request is "closed" once it reaches a Completed-kind status.
    private static bool IsPurchaseClosed(Status? status) => status.Is(StatusKinds.Completed);

    private async Task<Status?> GetPurchaseClosedStatusAsync()
    {
        var statuses = await _db.Statuses.AsNoTracking().ToListAsync();
        return statuses.FirstOrDefault(s => s.Is(StatusKinds.Completed))
               ?? statuses.OrderByDescending(s => s.orderNumber).FirstOrDefault();
    }

    private GetGoodsReceiptDto MapReceiptToDto(PurchaseRequestReceipt rc)
        => new()
        {
            Id = rc.Id,
            ReceiptDate = rc.ReceiptDate,
            IsPartialReceipt = rc.IsPartialReceipt,
            IsConfirmed = rc.IsConfirmed,
            Notes = rc.Notes,
            ReceivedById = rc.ReceivedById,
            ReceivedBy = rc.ReceivedBy is null ? null : _mapper.Map<Contracting.Shared.Dtos.MasterDtos.EngineerDto.GetEngineerDto>(rc.ReceivedBy),
        };

    // Validates that any SpecialFieldValue whose fieldType is "ConstructionItem" contains a valid, existing ConstructionItem ID.
    private async Task<Error?> ValidateConstructionItemFieldsAsync(
        List<CreateEngineerRequestSpecialFieldValueDto>? sfvDtos,
        CancellationToken cancellationToken = default)
    {
        if (sfvDtos == null || !sfvDtos.Any()) return null;

        var fieldIds = sfvDtos.Select(s => s.DepartmentSpecialFieldId).ToList();
        var departmentSpecialFields = await _db.DepartmentSpecialFields
            .Include(dsf => dsf.SpecialField)
            .Where(dsf => fieldIds.Contains(dsf.Id))
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var fieldLookup = departmentSpecialFields.ToDictionary(dsf => dsf.Id);
        var constructionItemIds = new List<Guid>();

        foreach (var sfv in sfvDtos)
        {
            if (!fieldLookup.TryGetValue(sfv.DepartmentSpecialFieldId, out var dsf)) continue;
            if (dsf.SpecialField == null) continue;
            if (!string.Equals(dsf.SpecialField.fieldType, "ConstructionItem", StringComparison.OrdinalIgnoreCase)) continue;

            if (!Guid.TryParse(sfv.value, out var itemId))
                return Error.Validation(
                    "SpecialField.InvalidConstructionItem",
                    _localizer[SharedResourcesKeys.InvalidConstructionItemField]);

            constructionItemIds.Add(itemId);
        }

        if (!constructionItemIds.Any()) return null;

        var existingIds = await _db.ConstructionItems
            .Where(ci => constructionItemIds.Contains(ci.Id))
            .Select(ci => ci.Id)
            .ToListAsync(cancellationToken);

        var missingId = constructionItemIds.Except(existingIds).FirstOrDefault();
        if (missingId != Guid.Empty)
            return Error.NotFound(
                "ConstructionItem.NotFound",
                _localizer[SharedResourcesKeys.ConstructionItemNotFound]);

        return null;
    }
}

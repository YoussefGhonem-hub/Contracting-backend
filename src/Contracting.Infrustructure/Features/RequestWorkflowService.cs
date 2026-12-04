using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Inteface;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Common;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.MasterDtos.BranchDto;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.RequestWorkflowDtos;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;
using ErrorOr;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Infrustructure.Features
{
    /// <inheritdoc cref="IRequestWorkflowService"/>
    public class RequestWorkflowService : IRequestWorkflowService
    {
        /// <summary>
        /// Upper bound on stages. The client asked for "potentially up to 20"; the cap exists so a
        /// mis-click cannot create a 200-stage workflow nobody can get a request through.
        /// </summary>
        public const int MaxStages = 20;

        /// <summary>
        /// One stage is a valid workflow. Completing the last stage hands the request to the
        /// department it was addressed to, so the destination is not itself a stage — "Cost
        /// Control reviews it, then it reaches Purchasing" is exactly one configured stage.
        /// </summary>
        private const int MinStages = 1;

        private readonly ApplicationDbContext _db;

        public RequestWorkflowService(ApplicationDbContext db) => _db = db;

        // ---------------- CREATE ----------------

        public async Task<ErrorOr<GetRequestWorkflowDto>> CreateAsync(
            CreateRequestWorkflowDto dto, CancellationToken cancellationToken = default)
        {
            if (!RequestTypeKeys.IsWorkflowable(dto.RequestType))
                return Error.Validation("Workflow.InvalidRequestType",
                    $"RequestType must be one of: {string.Join(", ", RequestTypeKeys.Workflowable)}.");

            if (!await _db.Branches.AnyAsync(b => b.Id == dto.BranchId, cancellationToken))
                return Error.NotFound("Workflow.BranchNotFound", "Branch not found.");

            // A department-scoped workflow governs the requests addressed to that department, so
            // the department has to belong to the branch the workflow is configured in — otherwise
            // it could never be selected and the admin would be left with a config that silently
            // does nothing.
            var scopeDepartmentId = dto.DepartmentId == Guid.Empty ? null : dto.DepartmentId;
            if (scopeDepartmentId.HasValue)
            {
                var deptBranchId = await _db.Departmentes.AsNoTracking()
                    .Where(d => d.Id == scopeDepartmentId.Value)
                    .Select(d => (Guid?)d.BranchId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (deptBranchId is null)
                    return Error.NotFound("Workflow.DepartmentNotFound", "Department not found.");

                if (deptBranchId.Value != dto.BranchId)
                    return Error.Validation("Workflow.DepartmentNotInBranch",
                        "That department belongs to a different branch, so this workflow could never apply to it.");
            }

            var stageError = await ValidateStagesAsync(dto.Stages, cancellationToken);
            if (stageError is not null) return stageError.Value;

            var existing = await _db.RequestWorkflows
                .FirstOrDefaultAsync(w => w.BranchId == dto.BranchId
                                       && w.RequestType == dto.RequestType
                                       && w.DepartmentId == scopeDepartmentId
                                       && w.IsActive, cancellationToken);
            if (existing is not null)
                return Error.Conflict("Workflow.AlreadyConfigured",
                    scopeDepartmentId.HasValue
                        ? "That department already has an active workflow for this request type. Edit it instead — editing creates a new version."
                        : "This branch already has an active default workflow for that request type. Edit it instead — editing creates a new version.");

            var workflow = new RequestWorkflow
            {
                BranchId = dto.BranchId,
                RequestType = dto.RequestType,
                DepartmentId = scopeDepartmentId,
                Version = 1,
                IsActive = true,
                NameEn = dto.NameEn,
                NameAr = dto.NameAr,
                Stages = BuildStages(dto.Stages)
            };

            await _db.RequestWorkflows.AddAsync(workflow, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            return await GetByIdAsync(workflow.Id, cancellationToken);
        }

        // ---------------- UPDATE (new version) ----------------

        public async Task<ErrorOr<GetRequestWorkflowDto>> UpdateAsync(
            UpdateRequestWorkflowDto dto, CancellationToken cancellationToken = default)
        {
            var current = await _db.RequestWorkflows
                .FirstOrDefaultAsync(w => w.Id == dto.Id, cancellationToken);

            if (current is null)
                return Error.NotFound("Workflow.NotFound", "Workflow not found.");

            var stageError = await ValidateStagesAsync(dto.Stages, cancellationToken);
            if (stageError is not null) return stageError.Value;

            // Requests mid-approval hold a CurrentStageId from this version. Mutating the stage
            // list under them would move or orphan them, so an edit always becomes a new version
            // and the old one is simply retired.
            // Scoped by department as well: a department override and the branch default are
            // separate workflows with separate histories, so they number their versions
            // independently. Without the department in this filter, editing one would jump the
            // other's version number and the admin screen's history would read as nonsense.
            var nextVersion = await _db.RequestWorkflows
                .Where(w => w.BranchId == current.BranchId
                         && w.RequestType == current.RequestType
                         && w.DepartmentId == current.DepartmentId)
                .MaxAsync(w => (int?)w.Version, cancellationToken) ?? current.Version;

            current.IsActive = false;

            var replacement = new RequestWorkflow
            {
                BranchId = current.BranchId,
                RequestType = current.RequestType,
                // An edit never re-scopes a workflow: changing which department it governs is a
                // different operation from editing its stages, and silently moving it would
                // change which requests it governs with no sign on the screen.
                DepartmentId = current.DepartmentId,
                Version = nextVersion + 1,
                IsActive = true,
                NameEn = dto.NameEn ?? current.NameEn,
                NameAr = dto.NameAr ?? current.NameAr,
                Stages = BuildStages(dto.Stages)
            };

            await _db.RequestWorkflows.AddAsync(replacement, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            return await GetByIdAsync(replacement.Id, cancellationToken);
        }

        // ---------------- DEACTIVATE ----------------

        public async Task<ErrorOr<GenericResponse>> DeactivateAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var workflow = await _db.RequestWorkflows
                .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

            if (workflow is null)
                return Error.NotFound("Workflow.NotFound", "Workflow not found.");

            if (!workflow.IsActive)
                return GenericResponse.SuccessResult("Workflow is already inactive.");

            workflow.IsActive = false;
            await _db.SaveChangesAsync(cancellationToken);

            var inFlight = await GetInFlightCountAsync(id, cancellationToken);
            return GenericResponse.SuccessResult(inFlight == 0
                ? "Workflow deactivated. New requests will no longer use a workflow for this request type."
                : $"Workflow deactivated. {inFlight} request(s) already in flight will finish on it.");
        }

        // ---------------- READ ----------------

        public async Task<ErrorOr<List<GetRequestWorkflowDto>>> GetAllForBranchAsync(
            Guid branchId, CancellationToken cancellationToken = default)
        {
            // Within a request type, the branch default comes first, then the per-department
            // overrides, each newest version first — the order the config screen reads in.
            var ids = await _db.RequestWorkflows.AsNoTracking()
                .Where(w => w.BranchId == branchId)
                .OrderBy(w => w.RequestType)
                .ThenBy(w => w.DepartmentId.HasValue)
                .ThenBy(w => w.DepartmentId)
                .ThenByDescending(w => w.Version)
                .Select(w => w.Id)
                .ToListAsync(cancellationToken);

            var result = new List<GetRequestWorkflowDto>();
            foreach (var id in ids)
            {
                var one = await GetByIdAsync(id, cancellationToken);
                if (!one.IsError) result.Add(one.Value);
            }
            return result;
        }

        public async Task<ErrorOr<GetRequestWorkflowDto>> GetActiveAsync(
            Guid branchId, string requestType, CancellationToken cancellationToken = default)
        {
            // No department asked for: the branch-wide default.
            var id = await _db.RequestWorkflows.AsNoTracking()
                .Where(w => w.BranchId == branchId && w.RequestType == requestType
                         && w.DepartmentId == null && w.IsActive)
                .Select(w => (Guid?)w.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (id is null)
                return Error.NotFound("Workflow.NotConfigured",
                    "No active default workflow is configured for this branch and request type.");

            return await GetByIdAsync(id.Value, cancellationToken);
        }

        // ---------------- RESOLVE (which workflow will actually run) ----------------

        /// <inheritdoc />
        public async Task<ErrorOr<ResolvedRequestWorkflowDto>> ResolveAsync(
            Guid departmentId, string requestType, CancellationToken cancellationToken = default)
        {
            if (!RequestTypeKeys.IsWorkflowable(requestType))
                return Error.Validation("Workflow.InvalidRequestType",
                    $"RequestType must be one of: {string.Join(", ", RequestTypeKeys.Workflowable)}.");

            var department = await _db.Departmentes.AsNoTracking()
                .Where(d => d.Id == departmentId)
                .Select(d => new { d.Id, d.nameEn, d.nameAr, d.BranchId })
                .FirstOrDefaultAsync(cancellationToken);

            if (department is null)
                return Error.NotFound("Workflow.DepartmentNotFound", "Department not found.");

            // Same rule the engine applies when a request is created, so this answer and what
            // actually happens cannot drift apart.
            var candidates = await _db.RequestWorkflows.AsNoTracking()
                .Where(w => w.BranchId == department.BranchId
                         && w.RequestType == requestType
                         && w.IsActive
                         && (w.DepartmentId == null || w.DepartmentId == departmentId))
                .Select(w => new { w.Id, w.DepartmentId })
                .ToListAsync(cancellationToken);

            var chosen = candidates
                .OrderByDescending(w => w.DepartmentId.HasValue)
                .FirstOrDefault();

            var result = new ResolvedRequestWorkflowDto
            {
                DepartmentId   = department.Id,
                DepartmentNameEn = department.nameEn,
                DepartmentNameAr = department.nameAr,
                RequestType    = requestType,
                HasDefault     = candidates.Any(w => w.DepartmentId == null),
                HasOwnWorkflow = candidates.Any(w => w.DepartmentId != null)
            };

            if (chosen is null)
            {
                result.Source = RequestWorkflowSources.None;
                return result;
            }

            result.Source = chosen.DepartmentId.HasValue
                ? RequestWorkflowSources.Department
                : RequestWorkflowSources.BranchDefault;

            var workflow = await GetByIdAsync(chosen.Id, cancellationToken);
            if (workflow.IsError) return workflow.Errors;

            result.Workflow = workflow.Value;
            return result;
        }

        public async Task<ErrorOr<GetRequestWorkflowDto>> GetByIdAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var workflow = await _db.RequestWorkflows.AsNoTracking()
                .Include(w => w.Branch)
                .Include(w => w.Department)
                .Include(w => w.Stages)
                .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

            if (workflow is null)
                return Error.NotFound("Workflow.NotFound", "Workflow not found.");

            var stages = workflow.Stages.OrderBy(s => s.Sequence).ToList();
            var departmentIds = stages.Select(s => s.DepartmentId).Distinct().ToList();
            var statusIds = stages.Select(s => s.StatusId).Distinct().ToList();

            var departments = await _db.Departmentes.AsNoTracking()
                .Where(d => departmentIds.Contains(d.Id))
                .Include(d => d.Branch)
                .ToListAsync(cancellationToken);

            var statuses = await _db.Statuses.AsNoTracking()
                .Where(s => statusIds.Contains(s.Id))
                .ToListAsync(cancellationToken);

            // A stage pointing at an empty department means requests would arrive there with
            // nobody able to act — surfaced so the config screen can warn rather than fail later.
            var populatedDepartmentIds = await _db.EngineerDepartments.AsNoTracking()
                .Where(ed => departmentIds.Contains(ed.DepartmentId))
                .Select(ed => ed.DepartmentId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var legacyPopulated = await _db.Engineers.AsNoTracking()
                .Where(e => e.DepartmentId.HasValue && departmentIds.Contains(e.DepartmentId.Value) && !e.IsDeleted)
                .Select(e => e.DepartmentId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken);

            var populated = populatedDepartmentIds.Union(legacyPopulated).ToHashSet();

            return new GetRequestWorkflowDto
            {
                Id = workflow.Id,
                BranchId = workflow.BranchId,
                BranchNameEn = workflow.Branch?.nameEn,
                BranchNameAr = workflow.Branch?.nameAr,
                RequestType = workflow.RequestType,
                DepartmentId = workflow.DepartmentId,
                DepartmentNameEn = workflow.Department?.nameEn,
                DepartmentNameAr = workflow.Department?.nameAr,
                IsBranchDefault = workflow.DepartmentId is null,
                Version = workflow.Version,
                IsActive = workflow.IsActive,
                NameEn = workflow.NameEn,
                NameAr = workflow.NameAr,
                InFlightCount = await GetInFlightCountAsync(workflow.Id, cancellationToken),
                Stages = stages.Select(s =>
                {
                    var dept = departments.FirstOrDefault(d => d.Id == s.DepartmentId);
                    var status = statuses.FirstOrDefault(st => st.Id == s.StatusId);
                    return new GetRequestWorkflowStageDto
                    {
                        Id = s.Id,
                        Sequence = s.Sequence,
                        DepartmentId = s.DepartmentId,
                        Department = dept is null ? null : new GetDepartmentDto
                        {
                            Id = dept.Id,
                            nameEn = dept.nameEn,
                            nameAr = dept.nameAr,
                            BranchId = dept.BranchId,
                            Branch = dept.Branch is null ? null : new BranchDropDownDto
                            {
                                Id = dept.Branch.Id,
                                nameEn = dept.Branch.nameEn,
                                nameAr = dept.Branch.nameAr
                            },
                            hasSpecialFields = dept.hasSpecialFields,
                            RequiresGoodsReceipt = dept.RequiresGoodsReceipt
                        },
                        StatusId = s.StatusId,
                        Status = status is null ? null : new GetDropDownStatusDto
                        {
                            Id = status.Id,
                            nameEn = status.nameEn,
                            nameAr = status.nameAr,
                            Code = status.Code,
                            Kind = status.Kind,
                            orderNumber = status.orderNumber,
                            iconName = status.iconName
                        },
                        NameEn = s.NameEn,
                        NameAr = s.NameAr,
                        CanAdjustItems = s.CanAdjustItems,
                        IsFinal = s.IsFinal,
                        DepartmentHasNoMembers = !populated.Contains(s.DepartmentId)
                    };
                }).ToList()
            };
        }

        public async Task<int> GetInFlightCountAsync(Guid workflowId, CancellationToken cancellationToken = default)
        {
            // "In flight" = still pointing at a stage of this version. Completed and rejected
            // requests keep their WorkflowId for history but have left the workflow behind, so
            // they are excluded via the status kind.
            var terminalStatusIds = await _db.Statuses.AsNoTracking()
                .Where(s => s.Kind == StatusKinds.Completed
                         || s.Kind == StatusKinds.Rejected
                         || s.Kind == StatusKinds.Cancelled)
                .Select(s => s.Id)
                .ToListAsync(cancellationToken);

            var engineer = await _db.EngineerRequests.AsNoTracking()
                .CountAsync(r => r.WorkflowId == workflowId
                              && r.CurrentStageId != null
                              && !terminalStatusIds.Contains(r.StatusId), cancellationToken);

            var financial = await _db.FinancialClearances.AsNoTracking()
                .CountAsync(r => r.WorkflowId == workflowId
                              && r.CurrentStageId != null
                              && (r.StatusId == null || !terminalStatusIds.Contains(r.StatusId.Value)), cancellationToken);

            var labor = await _db.LaborAttendanceRequests.AsNoTracking()
                .CountAsync(r => r.WorkflowId == workflowId
                              && r.CurrentStageId != null
                              && (r.StatusId == null || !terminalStatusIds.Contains(r.StatusId.Value)), cancellationToken);

            var transfer = await _db.TransferRequests.AsNoTracking()
                .CountAsync(r => r.WorkflowId == workflowId
                              && r.CurrentStageId != null
                              && (r.StatusId == null || !terminalStatusIds.Contains(r.StatusId.Value)), cancellationToken);

            return engineer + financial + labor + transfer;
        }

        // ---------------- VALIDATION ----------------

        private async Task<Error?> ValidateStagesAsync(
            List<RequestWorkflowStageInputDto> stages, CancellationToken cancellationToken)
        {
            if (stages is null || stages.Count < MinStages)
                return Error.Validation("Workflow.TooFewStages",
                    MinStages == 1
                        ? "A workflow needs at least one stage."
                        : $"A workflow needs at least {MinStages} stages.");

            if (stages.Count > MaxStages)
                return Error.Validation("Workflow.TooManyStages",
                    $"A workflow cannot have more than {MaxStages} stages.");

            // Contiguous 1..N, so there is never an unreachable gap in the sequence.
            var sequences = stages.Select(s => s.Sequence).OrderBy(s => s).ToList();
            for (var i = 0; i < sequences.Count; i++)
            {
                if (sequences[i] != i + 1)
                    return Error.Validation("Workflow.NonContiguousSequence",
                        $"Stage sequences must run 1..{stages.Count} with no gaps or duplicates.");
            }

            var finals = stages.Where(s => s.IsFinal).ToList();
            if (finals.Count != 1)
                return Error.Validation("Workflow.FinalStageRequired",
                    "Exactly one stage must be marked as final.");

            if (finals[0].Sequence != stages.Count)
                return Error.Validation("Workflow.FinalStageMustBeLast",
                    "The final stage must be the last one in the sequence.");

            var departmentIds = stages.Select(s => s.DepartmentId).Distinct().ToList();
            if (departmentIds.Any(id => id == Guid.Empty))
                return Error.Validation("Workflow.DepartmentRequired", "Every stage needs a department.");

            var foundDepartments = await _db.Departmentes.AsNoTracking()
                .Where(d => departmentIds.Contains(d.Id))
                .Select(d => d.Id)
                .ToListAsync(cancellationToken);
            if (foundDepartments.Count != departmentIds.Count)
                return Error.NotFound("Workflow.DepartmentNotFound",
                    "One or more stage departments do not exist.");

            var statusIds = stages.Select(s => s.StatusId).Distinct().ToList();
            if (statusIds.Any(id => id == Guid.Empty))
                return Error.Validation("Workflow.StatusRequired", "Every stage needs a status.");

            var foundStatuses = await _db.Statuses.AsNoTracking()
                .Where(s => statusIds.Contains(s.Id))
                .Select(s => new { s.Id, s.Kind })
                .ToListAsync(cancellationToken);
            if (foundStatuses.Count != statusIds.Count)
                return Error.NotFound("Workflow.StatusNotFound",
                    "One or more stage statuses do not exist.");

            // A terminal status on an intermediate stage would strand the request: the engine
            // refuses further action on a rejected/cancelled request, so it could never advance.
            var terminal = foundStatuses.FirstOrDefault(s => StatusKinds.IsTerminal(s.Kind));
            if (terminal is not null)
                return Error.Validation("Workflow.TerminalStatusOnStage",
                    "A stage cannot use a Rejected or Cancelled status — a request there could never advance.");

            return null;
        }

        private static List<RequestWorkflowStage> BuildStages(List<RequestWorkflowStageInputDto> stages)
            => stages.OrderBy(s => s.Sequence)
                .Select(s => new RequestWorkflowStage
                {
                    Sequence = s.Sequence,
                    DepartmentId = s.DepartmentId,
                    StatusId = s.StatusId,
                    NameEn = s.NameEn,
                    NameAr = s.NameAr,
                    CanAdjustItems = s.CanAdjustItems,
                    IsFinal = s.IsFinal
                })
                .ToList();
    }
}

using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;

namespace Contracting.Shared.Dtos.MasterDtos.RequestWorkflowDtos
{
    // ── Write ────────────────────────────────────────────────────────────────

    public class CreateRequestWorkflowDto
    {
        public Guid BranchId { get; set; }
        /// <summary>One of RequestTypeKeys.Workflowable.</summary>
        public string RequestType { get; set; } = string.Empty;

        /// <summary>
        /// Which department's requests this workflow governs — the department a request is
        /// **addressed to**, not the requester's own.
        ///
        /// Leave it null (or omit it) for the branch-wide default: the workflow used by every
        /// department that has no workflow of its own. Set it to give one department a different
        /// path for the same request type; that department then stops following the default.
        ///
        /// Must belong to <see cref="BranchId"/>.
        /// </summary>
        public Guid? DepartmentId { get; set; }

        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public List<RequestWorkflowStageInputDto> Stages { get; set; } = new();
    }

    /// <summary>
    /// Replaces the stage list wholesale. Saving creates a new version rather than editing in
    /// place, so requests already in flight keep running the version they started on.
    /// </summary>
    public class UpdateRequestWorkflowDto
    {
        public Guid Id { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public List<RequestWorkflowStageInputDto> Stages { get; set; } = new();
    }

    public class RequestWorkflowStageInputDto
    {
        /// <summary>1-based, contiguous across the list.</summary>
        public int Sequence { get; set; }
        public Guid DepartmentId { get; set; }
        /// <summary>The master status shown while a request sits at this stage.</summary>
        public Guid StatusId { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        /// <summary>This stage may adjust approved quantities and exclude items (Cost Control / Finance).</summary>
        public bool CanAdjustItems { get; set; }
        /// <summary>Approving this stage completes the request. Exactly one per workflow, and it must be last.</summary>
        public bool IsFinal { get; set; }
    }

    // ── Read ─────────────────────────────────────────────────────────────────

    public class GetRequestWorkflowDto
    {
        public Guid Id { get; set; }
        public Guid BranchId { get; set; }
        public string? BranchNameEn { get; set; }
        public string? BranchNameAr { get; set; }
        public string RequestType { get; set; } = string.Empty;

        /// <summary>
        /// The department this workflow governs, or null when it is the branch-wide default used
        /// by every department without one of its own.
        /// </summary>
        public Guid? DepartmentId { get; set; }
        public string? DepartmentNameEn { get; set; }
        public string? DepartmentNameAr { get; set; }

        /// <summary>
        /// True when <see cref="DepartmentId"/> is null — convenience for the config screen, which
        /// shows the default and the per-department overrides differently.
        /// </summary>
        public bool IsBranchDefault { get; set; }

        public int Version { get; set; }
        public bool IsActive { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        /// <summary>How many requests are currently running this version. Non-zero means editing creates a new version.</summary>
        public int InFlightCount { get; set; }
        public List<GetRequestWorkflowStageDto> Stages { get; set; } = new();
    }

    /// <summary>
    /// Which workflow a request addressed to a given department would actually run, and why.
    ///
    /// With a default plus per-department overrides, the configuration screen can no longer show
    /// the answer by listing rows — a department with no row of its own still runs something. This
    /// is that answer, resolved by the same rule the engine uses when a request is created.
    /// </summary>
    public class ResolvedRequestWorkflowDto
    {
        public Guid DepartmentId { get; set; }
        public string? DepartmentNameEn { get; set; }
        public string? DepartmentNameAr { get; set; }
        public string RequestType { get; set; } = string.Empty;

        /// <summary>Department | BranchDefault | None — see <c>RequestWorkflowSources</c>.</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>True when this department has a workflow of its own for this request type.</summary>
        public bool HasOwnWorkflow { get; set; }

        /// <summary>True when the branch has a default workflow for this request type.</summary>
        public bool HasDefault { get; set; }

        /// <summary>The workflow that will run; null when <see cref="Source"/> is None.</summary>
        public GetRequestWorkflowDto? Workflow { get; set; }
    }

    /// <summary>Where a resolved workflow came from — the values of <see cref="ResolvedRequestWorkflowDto.Source"/>.</summary>
    public static class RequestWorkflowSources
    {
        /// <summary>The department has a workflow of its own, and it overrides the branch default.</summary>
        public const string Department = "Department";

        /// <summary>The department has none of its own, so it follows the branch-wide default.</summary>
        public const string BranchDefault = "BranchDefault";

        /// <summary>Neither is configured: requests go straight to the department, with no stages.</summary>
        public const string None = "None";
    }

    public class GetRequestWorkflowStageDto
    {
        public Guid Id { get; set; }
        public int Sequence { get; set; }
        public Guid DepartmentId { get; set; }
        public GetDepartmentDto? Department { get; set; }
        public Guid StatusId { get; set; }
        public GetDropDownStatusDto? Status { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public bool CanAdjustItems { get; set; }
        public bool IsFinal { get; set; }

        /// <summary>
        /// True when this stage's department currently has no members at all — a request would
        /// arrive there with nobody able to act on it. Surfaced so the config screen can warn.
        /// </summary>
        public bool DepartmentHasNoMembers { get; set; }
    }
}

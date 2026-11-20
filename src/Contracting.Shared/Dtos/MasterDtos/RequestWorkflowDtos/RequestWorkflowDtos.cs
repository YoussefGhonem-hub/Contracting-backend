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
        public int Version { get; set; }
        public bool IsActive { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        /// <summary>How many requests are currently running this version. Non-zero means editing creates a new version.</summary>
        public int InFlightCount { get; set; }
        public List<GetRequestWorkflowStageDto> Stages { get; set; } = new();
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

using Contracting.Shared.BusinessDtos.EngineerRequestActiviteDto;
using Contracting.Shared.BusinessDtos.EngineerRequestDto;
using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using Contracting.Shared.BusinessDtos.LaborAttendanceDto;
using Contracting.Shared.BusinessDtos.FinancialClearanceDto;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.PriorityDto;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;

namespace Contracting.Shared.BusinessDtos.UnifiedRequestDto
{
    /// <summary>
    /// Unified DTO representing all types of requests in the system
    /// </summary>
    public class GetUnifiedRequestDto
    {
        public Guid Id { get; set; }
        public string? RequestNumber { get; set; }
        public string RequestType { get; set; } = string.Empty; // "EngineerRequest", "TransferRequest", "LaborAttendance", "FinancialClearance"
        
        // Common fields
        public Guid? ProjectId { get; set; }
        public GetProjectDto? Project { get; set; }
        public Guid? RequestedById { get; set; }
        public GetEngineerDto? RequestedBy { get; set; }
        public Guid? StatusId { get; set; }
        public GetDropDownStatusDto? Status { get; set; }
        public string? Notes { get; set; }
        public DateTimeOffset CreatedDate { get; set; }
        
        // Engineer Request specific fields
        public Guid? DepartmentId { get; set; }
        public GetDepartmentDto? Department { get; set; }

        // ── Department / branch context ─────────────────────────────────────────
        // Flattened so a list row can label "which department is this about?" without
        // having to dig into the nested Department object (which some request types
        // only populate partially).
        public string? DepartmentNameEn { get; set; }
        public string? DepartmentNameAr { get; set; }
        public Guid? BranchId { get; set; }
        public string? BranchNameEn { get; set; }
        public string? BranchNameAr { get; set; }

        // ── Why does the caller see this request? ───────────────────────────────
        // A user may belong to several departments at once, so the same feed mixes
        // requests from all of them. These flags let the client explain each row
        // instead of forcing the user to switch department to find their work.
        public bool IsAssignedToMe { get; set; }
        public bool IsCreatedByMe { get; set; }
        /// <summary>True when the request's department is one the caller belongs to.</summary>
        public bool IsMyDepartment { get; set; }
        /// <summary>Role the caller holds in this request's department (null when not a member).</summary>
        public string? MyRoleInDepartment { get; set; }

        /// <summary>
        /// True when this was raised by someone in a department the caller leads. The reason it is
        /// separate from <see cref="IsMyDepartment"/>: a request belongs to the department it was
        /// raised *to*, so a site team lead's own team's requests sit in other departments
        /// entirely. This is what marks them as the lead's team's work.
        /// </summary>
        public bool IsRaisedByMyTeam { get; set; }

        /// <summary>Name of the team member who raised it, when <see cref="IsRaisedByMyTeam"/> is true.</summary>
        public string? RaisedByTeamMemberName { get; set; }
        /// <summary>
        /// Primary reason this row is in the caller's feed:
        /// AssignedToMe | CreatedByMe | TeamLeadOfDepartment | DepartmentMember | Administrator.
        /// </summary>
        public string? VisibilityReason { get; set; }

        /// <summary>
        /// True when the caller may take this request themselves with
        /// <c>POST /api/EngineerRequest/{id}/assign-to-me</c>: they lead its department (or it has
        /// no lead, the request is unassigned and they are a member), it is not already theirs, and
        /// it is not rejected, cancelled or completed. Drives the "Assign to me" button.
        /// </summary>
        public bool CanAssignToMe { get; set; }
        public Guid? PriorityId { get; set; }
        public GetDropDownPriorityDto? Priority { get; set; }
        public string? RequestTitle { get; set; }
        public string? Description { get; set; }
        public Guid? AssignedToId { get; set; }
        public GetEngineerDto? AssignedTo { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool NeedsReceiptConfirmation { get; set; }
        public bool NeedsAcknowledgment { get; set; }
        
        // Transfer Request specific fields
        public Guid? SourceProjectId { get; set; }
        public GetProjectDto? SourceProject { get; set; }
        public string? SourceWarehouse { get; set; }
        public Guid? DestinationProjectId { get; set; }
        public GetProjectDto? DestinationProject { get; set; }
        public string? DestinationWarehouse { get; set; }
        public List<GetTransferRequestItemDto> TransferItems { get; set; } = new();
        
        // Labor Attendance specific fields
        public string? SiteName { get; set; }
        public DateTime? AttendanceDate { get; set; }
        public Guid? SupervisorId { get; set; }
        public GetEngineerDto? Supervisor { get; set; }
        public decimal? TotalAmount { get; set; }
        public List<GetLaborAttendanceRecordDto> LaborRecords { get; set; } = new(); // Worker/Labor info for finance review
        
        // Financial Clearance specific fields
        public string? ClearanceNumber { get; set; }
        public string? EmployeeName { get; set; }
        public decimal? AdvanceAmount { get; set; }
        public decimal? SpentAmount { get; set; }
        public decimal? RemainingAmount { get; set; }
        public List<GetFinancialClearanceItemDto> FinancialClearanceItems { get; set; } = new();
        
        // Common collections
        public List<GetAttachmentDto> EngineerRequestAttachments { get; set; } = new();

        // Engineer Request special fields
        public List<EngineerRequestSpecialFieldValueDto> SpecialFieldValues { get; set; } = new();
        public List<GetEngineerRequestSpecialFieldItemDto> SpecialFieldItems { get; set; } = new();
        public List<GetEngineerRequestSpecialFieldListItemDto> SpecialFieldListItems { get; set; } = new();

        // Engineer Request notes and activities
        public List<GetEngineerRequestNotesDto> EngineerRequestNotes { get; set; } = new();
        public List<GetEngineerRequestActiviteDto> EngineerRequestActivites { get; set; } = new();

        // Original request data (for detailed view)
        public object? OriginalRequest { get; set; }
    }
}

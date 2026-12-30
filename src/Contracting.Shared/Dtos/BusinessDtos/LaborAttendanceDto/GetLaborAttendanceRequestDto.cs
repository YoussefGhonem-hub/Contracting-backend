using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;

namespace Contracting.Shared.BusinessDtos.LaborAttendanceDto
{
    public class GetLaborAttendanceRequestDto
    {
        /// <summary>
        /// Role the caller holds in this request's department, or null when they are not a member.
        /// Decide which actions to offer from this, not from the roles in the token: the same user
        /// can lead one department and be an ordinary engineer in another. Filled by get-by-id only.
        /// </summary>
        public string? MyRoleInDepartment { get; set; }

        /// <summary>Whether this request's department has a team leader. Filled by get-by-id only.</summary>
        public bool? DepartmentHasTeamLead { get; set; }

        public Guid Id { get; set; }
        public string? RequestNumber { get; set; }
        public Guid? ProjectId { get; set; }
        public GetProjectDto? Project { get; set; }
        public Guid? DepartmentId { get; set; }
        public GetDepartmentDto? Department { get; set; }
        public string? SiteName { get; set; }
        public DateTime AttendanceDate { get; set; }
        public Guid? SupervisorId { get; set; }
        public GetEngineerDto? Supervisor { get; set; }
        public Guid? AssignedToId { get; set; }
        public GetEngineerDto? AssignedTo { get; set; }
        public string? Notes { get; set; }
        public Guid? StatusId { get; set; }
        public GetDropDownStatusDto? Status { get; set; }
        /// <summary>Total of the sheet as submitted.</summary>
        public decimal TotalAmount { get; set; }

        /// <summary>Total after the review — what is actually payable. Equals TotalAmount when nothing changed.</summary>
        public decimal EffectiveTotalAmount { get; set; }
        public DateTimeOffset CreatedDate { get; set; }
        public List<GetLaborAttendanceRecordDto> Records { get; set; } = new();
        public List<GetAttachmentDto> Attachments { get; set; } = new();
        public List<GetLaborAttendanceActivityDto> Activities { get; set; } = new();
        /// <summary>Activity comments projected into the same Notes shape used by other request types.</summary>
        public List<GetEngineerRequestNotesDto> EngineerRequestNotes { get; set; } = new();
    }
}

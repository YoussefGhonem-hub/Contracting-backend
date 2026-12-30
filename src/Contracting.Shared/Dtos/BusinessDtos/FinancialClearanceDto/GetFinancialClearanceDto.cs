using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;

namespace Contracting.Shared.BusinessDtos.FinancialClearanceDto
{
    public class GetFinancialClearanceDto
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
        public string? ClearanceNumber { get; set; }
        public string? EmployeeName { get; set; }
        public Guid? DepartmentId { get; set; }
        public GetDepartmentDto? Department { get; set; }
        public Guid? ProjectId { get; set; }
        public GetProjectDto? Project { get; set; }
        public DateTime RequestDate { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public decimal AdvanceAmount { get; set; }
        /// <summary>Total spent, as submitted.</summary>
        public decimal Total { get; set; }
        /// <summary>Advance minus <see cref="Total"/>.</summary>
        public decimal RemainingAmount { get; set; }

        /// <summary>Total spent after the review. Equals Total when nothing changed.</summary>
        public decimal EffectiveTotal { get; set; }
        /// <summary>Advance minus <see cref="EffectiveTotal"/>.</summary>
        public decimal EffectiveRemainingAmount { get; set; }
        public string? Notes { get; set; }
        public List<GetFinancialClearanceItemDto> Items { get; set; } = new();
        public Guid? StatusId { get; set; }
        public GetDropDownStatusDto? Status { get; set; }
        public Guid? RequestedById { get; set; }
        public GetEngineerDto? RequestedBy { get; set; }
        public Guid? AssignedToId { get; set; }
        public GetEngineerDto? AssignedTo { get; set; }
        public DateTimeOffset CreatedDate { get; set; }
        public List<GetFinancialClearanceAttachmentDto> Attachments { get; set; } = new();
        public List<GetFinancialClearanceActivityDto> Activities { get; set; } = new();
        public List<GetEngineerRequestNotesDto> EngineerRequestNotes { get; set; } = new();
    }
}

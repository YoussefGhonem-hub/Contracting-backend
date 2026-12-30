using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.DepartmentDtos;
using Contracting.Shared.Dtos.MasterDtos.ProjectDtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;
using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;

namespace Contracting.Shared.BusinessDtos.TransferRequestDto
{
    public class GetTransferRequestDto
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
        public DateTime RequestDate { get; set; }
        public Guid? SourceProjectId { get; set; }
        public GetProjectDto? SourceProject { get; set; }
        public string? SourceWarehouse { get; set; }
        public Guid? DestinationProjectId { get; set; }
        public GetProjectDto? DestinationProject { get; set; }
        public string? DestinationWarehouse { get; set; }
        public Guid? RequestedById { get; set; }
        public GetEngineerDto? RequestedBy { get; set; }

        /// <summary>
        /// The department that holds this request **right now**. While a configured workflow is
        /// running this is the current stage's department, so it moves as the request advances —
        /// exactly as it does on the other request types. Clients group and route by this.
        /// </summary>
        public Guid? DepartmentId { get; set; }
        public GetDepartmentDto? Department { get; set; }

        /// <summary>The department the request started in. Null on rows that predate workflows.</summary>
        public Guid? OriginDepartmentId { get; set; }
        public GetDepartmentDto? OriginDepartment { get; set; }

        /// <summary>Engineer the request is assigned to, as on the other request types.</summary>
        public Guid? AssignedToId { get; set; }
        public GetEngineerDto? AssignedTo { get; set; }
        public string? Notes { get; set; }
        public Guid? StatusId { get; set; }
        public GetDropDownStatusDto? Status { get; set; }
        public DateTimeOffset CreatedDate { get; set; }
        public List<GetTransferRequestItemDto> Items { get; set; } = new();
        public List<GetAttachmentDto> Attachments { get; set; } = new();
        public List<GetTransferRequestActivityDto> Activities { get; set; } = new();
        /// <summary>Activity comments projected into the same Notes shape used by other request types.</summary>
        public List<GetEngineerRequestNotesDto> EngineerRequestNotes { get; set; } = new();
        public bool NeedsAcknowledgment { get; set; }
    }
}

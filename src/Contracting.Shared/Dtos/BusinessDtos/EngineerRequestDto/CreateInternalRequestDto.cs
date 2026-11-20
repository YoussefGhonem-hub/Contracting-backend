using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;
using Microsoft.AspNetCore.Http;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class CreateInternalRequestDto
    {
        /// <summary>Department within the requester's branch to route the request to.</summary>
        public Guid DepartmentId { get; set; }

        /// <summary>
        /// The engineer in that department who will receive the request directly.
        ///
        /// **Optional.** Leave it null (or empty) to route the request to the department as a
        /// whole: it arrives unassigned, the department's Team Leader is notified, and they either
        /// handle it themselves or delegate it with the existing assign / reassign actions. That
        /// is the same way a request raised to a department has always worked — this field being
        /// mandatory was the only thing forcing a named person on internal requests.
        /// </summary>
        public Guid? AssignToEngineerId { get; set; }

        public Guid? PriorityId { get; set; }
        public string? RequestTitle { get; set; }
        public string? Descreption { get; set; }
        public string? Notes { get; set; }
        public ICollection<IFormFile>? Attachments { get; set; }
    }
}

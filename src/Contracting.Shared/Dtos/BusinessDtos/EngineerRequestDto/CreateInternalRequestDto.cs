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

        // ── Schedule ─────────────────────────────────────────────────────────
        // Optional, but the two go together. The end date is not accepted from the client: the
        // server stores startDate + timeDuration and returns it as `endDate`.

        /// <summary>The day the work should start.</summary>
        public DateTime? startDate { get; set; }

        /// <summary>Duration in calendar days, at least 1. 18 May + 5 days ends on 23 May.</summary>
        public int? timeDuration { get; set; }
        public ICollection<IFormFile>? Attachments { get; set; }

        // ── Special fields ───────────────────────────────────────────────────
        // The department an internal request is raised to may have special fields configured
        // (HR's hiring details, Purchasing's materials list, …). They are filled in on the same
        // screen and sent here, exactly as they are on a site engineer's request — same three
        // collections, same shape — so the client reuses its existing form.
        //
        // All three are optional. Every DepartmentSpecialFieldId sent must belong to
        // <see cref="DepartmentId"/>: these are that department's fields, and accepting another
        // department's would store data no screen will ever show.

        /// <summary>Plain single-value fields (text, number, date, ConstructionItem picker).</summary>
        public List<CreateEngineerRequestSpecialFieldValueDto>? SpecialFieldValues { get; set; } = new();

        /// <summary>Catalogue item + quantity lines, for fields configured as an item picker.</summary>
        public List<CreateEngineerRequestSpecialFieldItemDto>? SpecialFieldItems { get; set; } = new();

        /// <summary>
        /// Repeatable rows for list-group fields — one entry per cell, grouped by
        /// <c>RowIndex</c>. This is what every department configured today actually uses.
        /// </summary>
        public List<CreateEngineerRequestSpecialFieldListItemDto>? SpecialFieldListItems { get; set; } = new();
    }
}

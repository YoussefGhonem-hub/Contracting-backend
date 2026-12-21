using System.ComponentModel.DataAnnotations.Schema;
using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;
using Contracting.Domain.Entities.business.enums;

namespace Contracting.Domain.Entities.business
{
    public class LaborAttendanceRecord : BaseAuditableEntity
    {
        public Guid LaborAttendanceRequestId { get; set; }
        public LaborAttendanceRequest? LaborAttendanceRequest { get; set; }
        public string? Name { get; set; }

        /// <summary>
        /// BOQ / cost item code the worker's day is charged to — "كود البند". Optional: rows
        /// written before this existed have none, and a site that does not code its labour can
        /// keep leaving it out. Same field as <see cref="TransferRequestItem.ItemCode"/>.
        /// </summary>
        public string? ItemCode { get; set; }

        public string? JobTitle { get; set; }
        public WorkerAttendanceStatus AttendanceStatus { get; set; }
        public decimal DailyRate { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal TotalAmount { get; set; }
        public string? Notes { get; set; }

        // ── Cost Control / Finance review ───────────────────────────────────
        // A review may cut amount or strike a line off, never inflate or delete it: the
        // requested figure above is never overwritten, so the original claim stays auditable.
        // All nullable / defaulted, so rows written before the review existed stay valid.

        /// <summary>
        /// Item code a review put in place of <see cref="ItemCode"/>, which always stays as
        /// submitted. Null means the submitted code stands; an empty string means the review
        /// removed the code, which null could not express.
        /// </summary>
        public string? ApprovedItemCode { get; set; }

        /// <summary>
        /// The code the row is charged to: the review's when it set one, else the submitted one.
        /// Null when there is none. Not mapped to a column.
        /// </summary>
        [NotMapped]
        public string? EffectiveItemCode
            => ApprovedItemCode is null ? ItemCode : ApprovedItemCode.Length == 0 ? null : ApprovedItemCode;

        /// <summary>Amount the reviewer approved. Null means the requested amount stands.</summary>
        public decimal? ApprovedAmount { get; set; }

        /// <summary>Struck off by the reviewer. The row is kept, visibly excluded.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Why the row was excluded — required when <see cref="IsExcluded"/> is set.</summary>
        public string? ExclusionReason { get; set; }

        public Guid? AdjustedById { get; set; }
        public Engineer? AdjustedBy { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// What downstream stages work from: zero for an excluded line, otherwise the approved
        /// amount if the reviewer set one, else what was requested. Not mapped to a column.
        /// </summary>
        [NotMapped]
        public decimal EffectiveAmount => IsExcluded ? 0m : ApprovedAmount ?? TotalAmount;
    }
}

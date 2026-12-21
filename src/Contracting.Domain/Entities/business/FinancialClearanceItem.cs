using System.ComponentModel.DataAnnotations.Schema;
using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class FinancialClearanceItem : BaseEntity
    {
        public Guid FinancialClearanceId { get; set; }
        public FinancialClearance? FinancialClearance { get; set; }
        public string? Code { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Value { get; set; }

        // ── Cost Control / Finance review ───────────────────────────────────
        // A review may cut value or strike a line off, never inflate or delete it: the
        // requested figure above is never overwritten, so the original claim stays auditable.
        // All nullable / defaulted, so rows written before the review existed stay valid.

        /// <summary>
        /// Item code a review put in place of <see cref="Code"/>, which always stays as submitted.
        /// Null means the submitted code stands; an empty string means the review removed the
        /// code, which null could not express.
        /// </summary>
        public string? ApprovedCode { get; set; }

        /// <summary>
        /// The code the line is charged to: the review's when it set one, else the submitted one.
        /// Null when there is none. Not mapped to a column.
        /// </summary>
        [NotMapped]
        public string? EffectiveCode
            => ApprovedCode is null ? Code : ApprovedCode.Length == 0 ? null : ApprovedCode;

        /// <summary>Value the reviewer approved. Null means the requested value stands.</summary>
        public decimal? ApprovedValue { get; set; }

        /// <summary>Struck off by the reviewer. The row is kept, visibly excluded.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Why the row was excluded — required when <see cref="IsExcluded"/> is set.</summary>
        public string? ExclusionReason { get; set; }

        public Guid? AdjustedById { get; set; }
        public Engineer? AdjustedBy { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// What downstream stages work from: zero for an excluded line, otherwise the approved
        /// value if the reviewer set one, else what was requested. Not mapped to a column.
        /// </summary>
        [NotMapped]
        public decimal EffectiveValue => IsExcluded ? 0m : ApprovedValue ?? Value;
    }
}

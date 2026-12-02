using System.ComponentModel.DataAnnotations.Schema;
using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class TransferRequestItem : BaseAuditableEntity
    {
        public Guid TransferRequestId { get; set; }
        public TransferRequest? TransferRequest { get; set; }
        public string? ItemCode { get; set; }
        public string? ItemName { get; set; }
        public string? Unit { get; set; }
        public decimal Quantity { get; set; }
        public decimal? ReceivedQuantity { get; set; }
        public string? Notes { get; set; }

        // ── Cost Control / Finance review ───────────────────────────────────
        // A review may cut quantity or strike a line off, never inflate or delete it: the
        // requested figure above is never overwritten, so the original claim stays auditable.
        // All nullable / defaulted, so rows written before the review existed stay valid.

        /// <summary>Quantity the reviewer approved. Null means the requested quantity stands.</summary>
        public decimal? ApprovedQuantity { get; set; }

        /// <summary>Struck off by the reviewer. The row is kept, visibly excluded.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Why the row was excluded — required when <see cref="IsExcluded"/> is set.</summary>
        public string? ExclusionReason { get; set; }

        public Guid? AdjustedById { get; set; }
        public Engineer? AdjustedBy { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// What downstream stages work from: zero for an excluded line, otherwise the approved
        /// quantity if the reviewer set one, else what was requested. Not mapped to a column.
        /// </summary>
        [NotMapped]
        public decimal EffectiveQuantity => IsExcluded ? 0m : ApprovedQuantity ?? Quantity;
    }
}

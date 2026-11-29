using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class EngineerRequestSpecialFieldListItem : BaseAuditableEntity
    {
        public Guid EngineerRequestId { get; set; }
        public EngineerRequest? EngineerRequest { get; set; }

        public Guid DepartmentSpecialFieldId { get; set; }
        public DepartmentSpecialField? DepartmentSpecialField { get; set; }

        /// <summary>Groups cells belonging to the same repeated row across different list-flagged fields.</summary>
        public int RowIndex { get; set; }

        public string? value { get; set; }

        /// <summary>
        /// Goods-receipt tracking for list-group fields that represent a quantity (e.g. "Qty
        /// Required" in a Procurement materials list). Only meaningful for the numeric
        /// "quantity" cell within a row; other cells in the same row (S/N, description, unit,
        /// item code, etc.) leave this null.
        /// </summary>
        public int? ReceivedQuantity { get; set; }

        // ── Cost Control / Finance review ────────────────────────────────────────
        // Same contract as EngineerRequestSpecialFieldItem: the submitted value is never
        // overwritten and rows are never deleted. For a list group these apply to the row as a
        // whole — the quantity cell carries ApprovedQuantity, and IsExcluded strikes off the
        // whole RowIndex.

        /// <summary>Quantity the review approved for this row. Null = not reviewed.</summary>
        public int? ApprovedQuantity { get; set; }

        /// <summary>The whole row was struck off by a review. Kept, not deleted.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Why the row was excluded — required when <see cref="IsExcluded"/> is set.</summary>
        public string? ExclusionReason { get; set; }

        public Guid? AdjustedById { get; set; }
        public Engineer? AdjustedBy { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// The quantity everything downstream should work from: what the review approved, or the
        /// submitted value when it has not been reviewed. Null on a cell that holds no quantity
        /// (the code, description and unit cells of a row).
        ///
        /// Zero once the line is excluded, so a caller that reads only this number cannot order
        /// something a review struck off.
        /// </summary>
        public int? EffectiveQuantity => IsExcluded
            ? 0
            : ApprovedQuantity ?? (int.TryParse(value, out var submitted) ? submitted : null);
    }
}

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

        /// <summary>
        /// What a review put in this cell's place — a different item code, description or unit when
        /// the reviewer substitutes one material for another. Null = not substituted, so
        /// <see cref="value"/> stands. The submitted value is never overwritten, for the same
        /// reason <see cref="ApprovedQuantity"/> sits beside it rather than replacing it: the
        /// requester has to be able to see what they asked for and what the review changed it to.
        /// </summary>
        public string? ApprovedValue { get; set; }

        /// <summary>
        /// Why the material was substituted — recorded once per row, on every cell of it, the same
        /// way <see cref="ExclusionReason"/> is.
        /// </summary>
        public string? SubstitutionReason { get; set; }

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

        /// <summary>
        /// What this cell actually says once the review is taken into account: the substituted
        /// value when there is one, otherwise what was submitted. Everything downstream — purchase
        /// orders, goods receipt, the printed report — should read this rather than
        /// <see cref="value"/>, or it will order the material the review rejected.
        /// </summary>
        public string? EffectiveValue => ApprovedValue ?? value;
    }
}

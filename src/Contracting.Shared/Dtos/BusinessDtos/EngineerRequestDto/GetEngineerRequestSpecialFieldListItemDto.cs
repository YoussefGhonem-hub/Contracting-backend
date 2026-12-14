namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class GetEngineerRequestSpecialFieldListItemDto
    {
        public Guid Id { get; set; }
        public Guid DepartmentSpecialFieldId { get; set; }
        public string? fieldName { get; set; }
        public string? fieldType { get; set; }
        public int RowIndex { get; set; }
        public string? value { get; set; }
        public int Order { get; set; }
        public string? ListGroupKey { get; set; }
        public int? ReceivedQuantity { get; set; }

        // ── Cost Control / Finance review ────────────────────────────────────
        // Carried on every read of the request, not just the review screen: once a review stage
        // has cut a quantity or struck a line off, every later stage — and Procurement, who
        // actually buys — has to see what was approved rather than what was asked for.
        // `value` above is always the original submission and is never rewritten.

        /// <summary>Quantity the review approved. Null = not reviewed.</summary>
        public int? ApprovedQuantity { get; set; }

        /// <summary>Struck off by a review. Still returned — render it visibly excluded, not hidden.</summary>
        public bool IsExcluded { get; set; }

        public string? ExclusionReason { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// What downstream work should use: <see cref="ApprovedQuantity"/> when the line was
        /// reviewed, otherwise the submitted value. Null on cells that hold no quantity.
        /// </summary>
        public int? EffectiveQuantity { get; set; }

        // ── Item substitution ────────────────────────────────────────────────
        // A review stage may replace the material itself, not only its quantity: for a list group
        // that means rewriting the row's cells (item code, description, unit). `value` above is
        // still the submitted text; the review's version sits beside it.

        /// <summary>What a review put in this cell's place. Null = this cell was not changed.</summary>
        public string? ApprovedValue { get; set; }

        /// <summary>Why the material was substituted — stamped on every cell of the row.</summary>
        public string? SubstitutionReason { get; set; }

        /// <summary>True when a review rewrote this cell. Render submitted → approved.</summary>
        public bool IsSubstituted { get; set; }

        /// <summary>
        /// What this cell actually says once the review is taken into account:
        /// <c>ApprovedValue ?? value</c>. Print this, not <c>value</c>.
        /// </summary>
        public string? EffectiveValue { get; set; }
    }
}

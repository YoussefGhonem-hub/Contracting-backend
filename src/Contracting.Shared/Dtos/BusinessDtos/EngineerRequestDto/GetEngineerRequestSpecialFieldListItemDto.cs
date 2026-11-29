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
    }
}

namespace Contracting.Shared.BusinessDtos.RequestWorkflowDtos
{
    // ── Cost Control / Finance line-item review ──────────────────────────────

    public class ReviewRequestItemsDto
    {
        public List<ReviewRequestItemDto> Items { get; set; } = new();
        /// <summary>Optional note recorded once on the activity log for the whole review.</summary>
        public string? Comments { get; set; }
    }

    public class ReviewRequestItemDto
    {
        /// <summary>
        /// The line's own row id, as returned by the review-context endpoint — either an
        /// EngineerRequestSpecialFieldItem id or an EngineerRequestSpecialFieldListItem id.
        /// </summary>
        public Guid ItemId { get; set; }

        /// <summary>
        /// Quantity being approved. Null leaves the requested quantity standing. Must be 0 or more
        /// and not above the requested quantity — a review may cut, never inflate.
        /// </summary>
        public int? ApprovedQuantity { get; set; }

        /// <summary>Strike the line off. The row is kept on the request, visibly excluded.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Required when <see cref="IsExcluded"/> is true.</summary>
        public string? ExclusionReason { get; set; }
    }

    /// <summary>
    /// One line as the review screen needs it: what was asked for, what this project already
    /// bought, and (once a BOQ module exists) what the BOQ allows.
    /// </summary>
    public class RequestItemReviewContextDto
    {
        public Guid ItemId { get; set; }
        /// <summary>SpecialFieldItem | SpecialFieldListItem — which table the row came from.</summary>
        public string ItemSource { get; set; } = string.Empty;

        public Guid? ConstructionItemId { get; set; }
        public string? ItemCode { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public string? Unit { get; set; }

        /// <summary>Row index within a repeatable list group; null for picker-based items.</summary>
        public int? RowIndex { get; set; }

        /// <summary>Which list group the row belongs to; null for picker-based items.</summary>
        public string? ListGroupKey { get; set; }

        /// <summary>
        /// Every cell of this row exactly as it was submitted.
        ///
        /// A list-group field stores one database row per cell, and a department configures its
        /// own columns — so <see cref="ItemCode"/>, <see cref="NameEn"/> and <see cref="Unit"/>
        /// above are a best-effort read of the usual code / description / unit / quantity layout.
        /// This list is the complete, unguessed answer: clients that want to show exactly the
        /// columns the department configured should render from here.
        ///
        /// Empty for picker-based (catalogue) items, which have real columns of their own.
        /// </summary>
        public List<RequestItemCellDto> Cells { get; set; } = new();

        public int RequestedQuantity { get; set; }

        /// <summary>
        /// How much of this item the project has already received on earlier closed requests.
        /// Computed from existing data.
        /// </summary>
        public int PreviouslyPurchasedQuantity { get; set; }

        /// <summary>
        /// Quantity the approved BOQ allows for this item on this project. **Always null today** —
        /// there is no BOQ module in the system yet. The field is here so the review screen can be
        /// built against its final shape and start showing numbers with no API change once BOQ
        /// lands. Clients must treat null as "unknown", not as zero.
        /// </summary>
        public int? BoqQuantity { get; set; }

        /// <summary>
        /// BOQ quantity minus what has already been purchased. **Always null today** — see
        /// <see cref="BoqQuantity"/>.
        /// </summary>
        public int? BoqRemainingQuantity { get; set; }

        // Current review state of the line.
        public int? ApprovedQuantity { get; set; }
        public bool IsExcluded { get; set; }
        public string? ExclusionReason { get; set; }
        public string? AdjustedByName { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>What downstream stages and goods receipt work from.</summary>
        public int EffectiveQuantity { get; set; }
    }

    /// <summary>One cell of a repeatable list row — the field it belongs to and the value entered.</summary>
    public class RequestItemCellDto
    {
        public Guid CellId { get; set; }
        /// <summary>The column name the department configured, e.g. "Item code", "Description".</summary>
        public string? FieldName { get; set; }
        /// <summary>text | number | … as configured on the special field.</summary>
        public string? FieldType { get; set; }
        /// <summary>Display order of the column within the row.</summary>
        public int Order { get; set; }
        /// <summary>What the requester actually typed.</summary>
        public string? Value { get; set; }
        /// <summary>True for the cell the review and goods receipt write quantities against.</summary>
        public bool IsQuantity { get; set; }
    }

    public class RequestItemReviewSummaryDto
    {
        public int ItemCount { get; set; }
        public int AdjustedCount { get; set; }
        public int ExcludedCount { get; set; }
        public List<RequestItemReviewContextDto> Items { get; set; } = new();
    }

    // ── The same review for the other request types ──────────────────────────
    //
    // Financial clearances, labor attendance sheets and transfer requests each hold plain,
    // strongly typed line rows rather than the engineer request's configurable special fields, and
    // the figure under review is a decimal (a quantity on a transfer, money on the other two)
    // rather than an integer quantity. These DTOs are therefore a decimal sibling of the types
    // above, with one shape across all three so a single client screen can serve them:
    // <see cref="LineItemReviewContextDto.AmountKind"/> says what the figure means.

    public class ReviewLineItemsDto
    {
        public List<ReviewLineItemDto> Items { get; set; } = new();
        /// <summary>Optional note recorded once on the activity log for the whole review.</summary>
        public string? Comments { get; set; }
    }

    public class ReviewLineItemDto
    {
        /// <summary>The line's own row id, as returned by the review-context endpoint.</summary>
        public Guid ItemId { get; set; }

        /// <summary>
        /// The figure being approved. Null leaves the requested figure standing. Must be 0 or more
        /// and not above what was requested — a review may cut, never inflate.
        /// </summary>
        public decimal? ApprovedAmount { get; set; }

        /// <summary>Strike the line off. The row is kept on the request, visibly excluded.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Required when <see cref="IsExcluded"/> is true.</summary>
        public string? ExclusionReason { get; set; }
    }

    /// <summary>One line as the review screen needs it, for the non-engineer request types.</summary>
    public class LineItemReviewContextDto
    {
        public Guid ItemId { get; set; }

        /// <summary>What the figure under review means: Quantity | Value | Amount.</summary>
        public string AmountKind { get; set; } = string.Empty;

        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public string? Notes { get; set; }

        public decimal RequestedAmount { get; set; }

        // Current review state of the line.
        public decimal? ApprovedAmount { get; set; }
        public bool IsExcluded { get; set; }
        public string? ExclusionReason { get; set; }
        public string? AdjustedByName { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>What downstream stages work from — zero when the line is excluded.</summary>
        public decimal EffectiveAmount { get; set; }
    }

    public class LineItemReviewSummaryDto
    {
        public int ItemCount { get; set; }
        public int AdjustedCount { get; set; }
        public int ExcludedCount { get; set; }

        /// <summary>Sum of <see cref="LineItemReviewContextDto.RequestedAmount"/>.</summary>
        public decimal RequestedTotal { get; set; }

        /// <summary>Sum of <see cref="LineItemReviewContextDto.EffectiveAmount"/>.</summary>
        public decimal EffectiveTotal { get; set; }

        public List<LineItemReviewContextDto> Items { get; set; } = new();
    }
}

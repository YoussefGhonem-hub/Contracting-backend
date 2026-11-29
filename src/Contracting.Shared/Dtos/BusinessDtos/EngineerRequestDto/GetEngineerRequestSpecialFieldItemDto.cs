using Contracting.Shared.Dtos.MasterDtos.ConstructionItemDtos;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class GetEngineerRequestSpecialFieldItemDto
    {
        public Guid Id { get; set; }
        public Guid DepartmentSpecialFieldId { get; set; }
        public Guid ConstructionItemId { get; set; }
        /// <summary>What was requested. Never rewritten by a review.</summary>
        public int Quantity { get; set; }
        public int? ReceivedQuantity { get; set; }
        public GetConstructionItemDto? ConstructionItem { get; set; }

        // ── Cost Control / Finance review ────────────────────────────────────
        // Carried on every read of the request, not just the review screen: once a review stage
        // has cut a quantity or struck a line off, every later stage — and Procurement, who
        // actually buys — has to see what was approved rather than what was asked for.

        /// <summary>Quantity the review approved. Null = not reviewed.</summary>
        public int? ApprovedQuantity { get; set; }

        /// <summary>Struck off by a review. Still returned — render it visibly excluded, not hidden.</summary>
        public bool IsExcluded { get; set; }

        public string? ExclusionReason { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// What downstream work should use: <c>ApprovedQuantity ?? Quantity</c>. Goods receipt
        /// already clamps against this.
        /// </summary>
        public int EffectiveQuantity { get; set; }
    }
}

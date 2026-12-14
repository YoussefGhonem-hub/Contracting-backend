using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class EngineerRequestSpecialFieldItem : BaseAuditableEntity
    {
        public Guid EngineerRequestId { get; set; }
        public EngineerRequest? EngineerRequest { get; set; }

        public Guid DepartmentSpecialFieldId { get; set; }
        public DepartmentSpecialField? DepartmentSpecialField { get; set; }

        public Guid ConstructionItemId { get; set; }
        public ConstructionItem? ConstructionItem { get; set; }

        /// <summary>What was asked for. Never overwritten by a review — the original request stays auditable.</summary>
        public int Quantity { get; set; }
        public int? ReceivedQuantity { get; set; }

        // ── Cost Control / Finance review ────────────────────────────────────────
        // A review stage may cut a quantity down or strike an item off. Both are recorded
        // alongside the original rather than replacing it, so the requester can see what was
        // changed and why. Downstream stages and goods receipt work from
        // (ApprovedQuantity ?? Quantity) and skip excluded rows.

        /// <summary>Quantity the review approved. Null = not reviewed, so Quantity stands.</summary>
        public int? ApprovedQuantity { get; set; }

        /// <summary>Struck off by a review. The row is kept, not deleted.</summary>
        public bool IsExcluded { get; set; }

        /// <summary>Why the item was excluded — required when <see cref="IsExcluded"/> is set.</summary>
        public string? ExclusionReason { get; set; }

        /// <summary>
        /// The catalogue item a review put in this line's place, when the reviewer substitutes one
        /// material for another. Null = not substituted, so <see cref="ConstructionItemId"/>
        /// stands. The requested item is never overwritten, for the same reason
        /// <see cref="ApprovedQuantity"/> sits beside <see cref="Quantity"/>.
        /// </summary>
        public Guid? ApprovedConstructionItemId { get; set; }
        public ConstructionItem? ApprovedConstructionItem { get; set; }

        /// <summary>Why the material was substituted.</summary>
        public string? SubstitutionReason { get; set; }

        public Guid? AdjustedById { get; set; }
        public Engineer? AdjustedBy { get; set; }
        public DateTimeOffset? AdjustedAt { get; set; }

        /// <summary>
        /// Quantity downstream stages should work from. Zero once the line is excluded, so a
        /// caller that reads only this number cannot order something a review struck off.
        /// </summary>
        public int EffectiveQuantity => IsExcluded ? 0 : ApprovedQuantity ?? Quantity;

        /// <summary>
        /// The catalogue item everything downstream should order: the substitute when a review
        /// named one, otherwise what was requested.
        /// </summary>
        public Guid EffectiveConstructionItemId => ApprovedConstructionItemId ?? ConstructionItemId;
    }
}

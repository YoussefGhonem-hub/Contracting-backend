namespace Contracting.Shared.BusinessDtos.FinancialClearanceDto
{
    public class GetFinancialClearanceItemDto
    {
        public Guid Id { get; set; }

        /// <summary>The item code the line is charged to now — after any review correction.</summary>
        public string? Code { get; set; }

        /// <summary>The item code as it was submitted. Never changed by a review.</summary>
        public string? SubmittedCode { get; set; }

        /// <summary>True when a review changed the code: show both values.</summary>
        public bool IsCodeChanged { get; set; }

        public string ItemName { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>The value as submitted. Never changed by a review.</summary>
        public decimal Value { get; set; }

        /// <summary>The value a review approved instead. Null when it left the value alone.</summary>
        public decimal? ApprovedValue { get; set; }

        /// <summary>
        /// The value that counts: zero when excluded, else the approved value when there is one,
        /// else <see cref="Value"/>.
        /// </summary>
        public decimal EffectiveValue { get; set; }

        /// <summary>True when the value that counts differs from the submitted one: show both.</summary>
        public bool IsValueChanged { get; set; }

        /// <summary>Struck off by a review. The line stays on the clearance.</summary>
        public bool IsExcluded { get; set; }
        public string? ExclusionReason { get; set; }
    }
}

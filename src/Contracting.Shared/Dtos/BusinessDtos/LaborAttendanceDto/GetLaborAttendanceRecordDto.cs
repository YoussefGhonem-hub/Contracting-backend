namespace Contracting.Shared.BusinessDtos.LaborAttendanceDto
{
    public class GetLaborAttendanceRecordDto
    {
        public Guid Id { get; set; }
        public string? Name { get; set; }

        /// <summary>
        /// BOQ / cost item code the worker's day is charged to now — after any review correction.
        /// Null when there is none.
        /// </summary>
        public string? ItemCode { get; set; }

        /// <summary>The item code as the site submitted it. Never changed by a review.</summary>
        public string? SubmittedItemCode { get; set; }

        /// <summary>True when a review changed the code: show both values.</summary>
        public bool IsItemCodeChanged { get; set; }

        public string? JobTitle { get; set; }
        public string? AttendanceStatus { get; set; }
        public decimal DailyRate { get; set; }
        public decimal OvertimeHours { get; set; }

        /// <summary>The amount as submitted. Never changed by a review.</summary>
        public decimal TotalAmount { get; set; }

        /// <summary>The amount a review approved instead. Null when it left the amount alone.</summary>
        public decimal? ApprovedAmount { get; set; }

        /// <summary>
        /// The amount that counts: zero when excluded, else the approved amount when there is one,
        /// else <see cref="TotalAmount"/>.
        /// </summary>
        public decimal EffectiveAmount { get; set; }

        /// <summary>True when the amount that counts differs from the submitted one: show both.</summary>
        public bool IsAmountChanged { get; set; }

        /// <summary>Struck off by a review. The row stays on the sheet.</summary>
        public bool IsExcluded { get; set; }
        public string? ExclusionReason { get; set; }

        public string? Notes { get; set; }
    }
}

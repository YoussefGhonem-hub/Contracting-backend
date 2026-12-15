namespace Contracting.Shared.BusinessDtos.LaborAttendanceDto
{
    public class CreateLaborAttendanceRecordDto
    {
        public string? Name { get; set; }

        /// <summary>
        /// BOQ / cost item code this worker's day is charged to — "كود البند". **Optional**,
        /// up to 100 characters. Leave it out and the row behaves exactly as before.
        /// </summary>
        public string? ItemCode { get; set; }

        public string? JobTitle { get; set; }
        /// <summary>Present, Absent, HalfDay, Overtime</summary>
        public string AttendanceStatus { get; set; } = "Present";
        public decimal DailyRate { get; set; }
        public decimal OvertimeHours { get; set; }
        public string? Notes { get; set; }
    }
}

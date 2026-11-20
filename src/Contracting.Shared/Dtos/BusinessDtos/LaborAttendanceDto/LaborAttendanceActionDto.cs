namespace Contracting.Shared.BusinessDtos.LaborAttendanceDto
{
    public class LaborAttendanceActionDto
    {
        /// <summary>Submit, Validate, Approve, Close, Assign</summary>
        public string ActionType { get; set; } = string.Empty;
        public Guid? AssignedToId { get; set; }
        public string? Comments { get; set; }

        /// <summary>
        /// With a configured stage workflow: ActionType may be approve / return / reject, and this
        /// names the earlier stage to return to (omit to go back exactly one stage).
        /// </summary>
        public Guid? ToStageId { get; set; }
    }
}

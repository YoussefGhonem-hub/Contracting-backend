namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    /// <summary>
    /// Result of <c>POST /api/EngineerRequest/{requestId}/assign-to-me</c>: the caller took the
    /// request themselves instead of handing it to someone on their team.
    /// </summary>
    public class AssignToMeResponseDto
    {
        public Guid RequestId { get; set; }

        /// <summary>EngineerRequest · InternalRequest · TransferRequest · LaborAttendance · FinancialClearance</summary>
        public string RequestType { get; set; } = string.Empty;

        /// <summary>The caller's engineer id, which is now the request's assignee.</summary>
        public Guid AssignedToId { get; set; }

        /// <summary>True when somebody else held the request before; false when it was unassigned.</summary>
        public bool WasReassigned { get; set; }

        public string Message { get; set; } = string.Empty;
    }
}

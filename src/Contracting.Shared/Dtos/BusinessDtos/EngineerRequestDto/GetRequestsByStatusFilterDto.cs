using Contracting.Shared.Dtos;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class GetRequestsByStatusFilterDto : BaseFilterDto
    {
        public Guid StatusId { get; set; }

        // Optional narrowing — all of these are off by default, so the endpoint returns
        // every department the caller belongs to rather than only their active one.
        public Guid? DepartmentId { get; set; }
        /// <summary>Narrow to several departments at once (repeat the query param).</summary>
        public List<Guid>? DepartmentIds { get; set; }
        public Guid? BranchId { get; set; }
        public Guid? ProjectId { get; set; }
        public Guid? AssignToId { get; set; }
        /// <summary>Filter by request type: EngineerRequest, InternalRequest, TransferRequest, LaborAttendance, FinancialClearance</summary>
        public string? RequestType { get; set; }
        /// <summary>See <see cref="RequestParticipationScope"/>. Defaults to All.</summary>
        public string? Scope { get; set; }
    }
}

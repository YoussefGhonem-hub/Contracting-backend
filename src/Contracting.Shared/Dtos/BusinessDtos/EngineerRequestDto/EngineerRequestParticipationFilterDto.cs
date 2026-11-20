using System;
using Contracting.Shared.Dtos;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class EngineerRequestParticipationFilterDto : BaseFilterDto
    {
        public Guid? BranchId { get; set; }
        public Guid? ProjectId { get; set; }
        public Guid? AssignToId { get; set; }
        public Guid? DepartmentId { get; set; }
        /// <summary>
        /// Narrow to several departments at once (repeat the query param). Use this instead of
        /// DepartmentId when a multi-department user wants a subset of their departments; leaving
        /// both empty returns every department the caller belongs to.
        /// </summary>
        public List<Guid>? DepartmentIds { get; set; }
        public Guid? StatusId { get; set; }
        /// <summary>Filter by request type: EngineerRequest, InternalRequest, TransferRequest, LaborAttendance, FinancialClearance</summary>
        public string? RequestType { get; set; }
        /// <summary>See <see cref="RequestParticipationScope"/>. Defaults to All.</summary>
        public string? Scope { get; set; }
    }
}

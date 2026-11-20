namespace Contracting.Shared.BusinessDtos.UnifiedRequestDto
{
    /// <summary>
    /// Per-department breakdown of a request feed. A user who belongs to several
    /// departments gets one entry per department that appears in the result, so the
    /// client can render department chips/filters instead of making the user switch
    /// their active department to find the rest of their work.
    /// </summary>
    public class RequestDepartmentSummaryDto
    {
        public Guid? DepartmentId { get; set; }
        public string? DepartmentNameEn { get; set; }
        public string? DepartmentNameAr { get; set; }
        public Guid? BranchId { get; set; }
        public string? BranchNameEn { get; set; }
        public string? BranchNameAr { get; set; }

        /// <summary>Role the caller holds in this department (null when not a member).</summary>
        public string? MyRoleInDepartment { get; set; }
        /// <summary>True when the caller belongs to this department.</summary>
        public bool IsMyDepartment { get; set; }

        /// <summary>Total requests from this department in the (unpaginated) result.</summary>
        public int Count { get; set; }
        public int AssignedToMeCount { get; set; }
        public int CreatedByMeCount { get; set; }
    }
}

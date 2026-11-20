namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    /// <summary>
    /// One department the signed-in user belongs to. Clients use this to build a department
    /// filter over the unified request feed, instead of asking the user to switch their
    /// active department to reach work in another one.
    /// </summary>
    public class MyDepartmentDto
    {
        public Guid DepartmentId { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public Guid? BranchId { get; set; }
        public string? BranchNameEn { get; set; }
        public string? BranchNameAr { get; set; }

        /// <summary>
        /// Role the user holds in this department. Identical across all of their
        /// departments — either Teamlead-engineer or an employee role.
        /// </summary>
        public string? MyRole { get; set; }
        /// <summary>True when the user is the Team Leader of this department.</summary>
        public bool IsTeamLead { get; set; }
        /// <summary>True when the department has a Team Leader at all (anyone, including the user).</summary>
        public bool HasTeamLead { get; set; }
    }
}

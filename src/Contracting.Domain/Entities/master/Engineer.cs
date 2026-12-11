using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.master
{
    public class Engineer : BaseAuditableEntity
    {
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? address { get; set; }
        public string? passportNumber { get; set; }
        public string? nationalId { get; set; }
        public string? position { get; set; }
        public int? yearExperience { get; set; }
        public string? phoneNumber { get; set; }
        public string? Email { get; set; }
        // When set, performance/site-analytics calculates this engineer's metrics starting from
        // this date instead of CreatedDate. Null falls back to CreatedDate.
        public DateTime? EffectiveDate { get; set; }
        public Guid ApplicationUserId { get; set; }
        public ApplicationUser ApplicationUser { get; set; }
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>
        /// Which shareholder company inside the branch this employee belongs to. Nullable because
        /// not every branch is run by partners, and because the 77 engineers that predate this
        /// column have none until an admin fills them in.
        ///
        /// Lives on the engineer rather than the department because a branch's departments are
        /// functional and shared across all partners, so partner identity is not derivable from
        /// the department tree. A workflow stage set to route "by requester partner" reads this.
        /// Null simply means the stage falls back to its fixed department.
        /// </summary>
        public Guid? PartnerId { get; set; }
        public Partner? Partner { get; set; }

        public ICollection<EngineerProject> EngineerProjects { get; set; } = new List<EngineerProject>();
        public ICollection<EngineerDepartment> EngineerDepartments { get; set; } = new List<EngineerDepartment>();
    }
}

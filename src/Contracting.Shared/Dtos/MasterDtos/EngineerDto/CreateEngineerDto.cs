namespace Contracting.Shared.Dtos.MasterDtos.EngineerDto
{
    public class CreateEngineerDto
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
        public DateTime? EffectiveDate { get; set; }
        public string? password { get; set; }
        public Guid DepartmentId { get; set; }

        /// <summary>
        /// Which shareholder partner of the branch this employee belongs to. Optional: leave it
        /// null for a branch that is not run by partners. A workflow stage set to route by partner
        /// reads this; null simply means such a stage falls back to its fixed department.
        ///
        /// Must be a partner of the same branch as <see cref="DepartmentId"/>.
        /// </summary>
        public Guid? PartnerId { get; set; }

        public List<Guid> Roles { get; set; } = new();
        public List<ProjectAssignDto> Projects { get; set; } = new();
        public List<DepartmentRoleDto> DepartmentRoles { get; set; } = new();

    }
}

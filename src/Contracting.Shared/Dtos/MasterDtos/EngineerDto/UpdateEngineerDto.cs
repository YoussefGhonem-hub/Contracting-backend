namespace Contracting.Shared.Dtos.MasterDtos.EngineerDto
{
    public class UpdateEngineerDto
    {
        public Guid Id { get; set; }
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
        public Guid ApplicationUserId { get; set; }
        public Guid? ChangeDepartmentId { get; set; }

        /// <summary>
        /// The employee's shareholder partner, or null to clear it.
        ///
        /// Note this takes effect on requests already in flight as well as new ones: a
        /// partner-routed stage resolves the requester's partner each time it is read, so moving
        /// someone between partners moves their open requests to the other partner's desk. That is
        /// usually what is wanted, but it is worth warning about on the screen.
        /// </summary>
        public Guid? PartnerId { get; set; }
        public List<Guid> Roles { get; set; } = new();
        public List<Guid> ProjectIds { get; set; } = new();
        public List<ProjectAssignDto> Projects { get; set; } = new();
        public List<DepartmentRoleDto>? DepartmentRoles { get; set; }

    }
}

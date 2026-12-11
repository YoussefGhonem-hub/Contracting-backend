namespace Contracting.Shared.Dtos.MasterDtos.PartnerDtos
{
    // ── Write ────────────────────────────────────────────────────────────────

    public class CreatePartnerDto
    {
        /// <summary>The branch this company is a shareholder in. A partner never spans branches.</summary>
        public Guid BranchId { get; set; }

        public string? nameEn { get; set; }
        public string? nameAr { get; set; }

        /// <summary>Optional short code for screens and reports. Unique within the branch.</summary>
        public string? Code { get; set; }
    }

    public class UpdatePartnerDto
    {
        public Guid Id { get; set; }
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }

        /// <summary>
        /// Clearing this retires the partner: it stops being offered when configuring routes or
        /// employees, but existing engineers and in-flight requests keep working.
        /// </summary>
        public bool IsActive { get; set; } = true;
    }

    // ── Read ─────────────────────────────────────────────────────────────────

    public class GetPartnerDto
    {
        public Guid Id { get; set; }
        public Guid BranchId { get; set; }
        public string? BranchNameEn { get; set; }
        public string? BranchNameAr { get; set; }
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }
        public bool IsActive { get; set; }

        /// <summary>
        /// How many employees are assigned to this partner. Zero on a partner used in a routing
        /// table means that route can never fire — worth a warning on the config screen.
        /// </summary>
        public int EngineerCount { get; set; }

        /// <summary>
        /// How many active workflow stages route by partner and have a destination configured for
        /// this one. Non-zero means deactivating it changes where live requests are sent.
        /// </summary>
        public int RoutedStageCount { get; set; }
    }

    public class GetDropDownPartnerDto
    {
        public Guid Id { get; set; }
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }
    }
}

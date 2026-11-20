namespace Contracting.Shared.Dtos.MasterDtos.StatusDtos
{
    public class GetDropDownStatusDto
    {
        public Guid Id { get; set; }
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }

        /// <summary>
        /// Semantic meaning of this status — one of <c>StatusKinds</c>. Clients should branch on
        /// this rather than on <c>Code</c> or the display name.
        /// </summary>
        public string? Kind { get; set; }

        public int orderNumber { get; set; }
        public bool showInDropdown { get; set; }
        public string? iconName { get; set; }

    }
}

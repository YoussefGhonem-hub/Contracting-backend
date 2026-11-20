namespace Contracting.Shared.Dtos.MasterDtos.StatusDtos
{
    public class UpdateStatusDto
    {
        public Guid Id { get; set; }
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }

        /// <summary>
        /// What the system should do when a request sits in this status — one of <c>StatusKinds</c>.
        /// Leave null to keep the current value, so clients that do not send it are unaffected.
        /// </summary>
        public string? Kind { get; set; }

        public int orderNumber { get; set; }
        public bool showInDropdown { get; set; }
        public string? iconName { get; set; }

    }
}

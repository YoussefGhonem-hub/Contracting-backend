namespace Contracting.Shared.Dtos.MasterDtos.StatusDtos
{
    public class CreateStatusDto
    {
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }

        /// <summary>
        /// Required. What the system should do when a request sits in this status — one of
        /// <c>StatusKinds</c>. Use <c>Custom</c> for an ordinary workflow stage that carries no
        /// special behaviour.
        /// </summary>
        public string? Kind { get; set; }

        public int orderNumber { get; set; }
        public bool showInDropdown { get; set; }
        public string? iconName { get; set; }

    }
}

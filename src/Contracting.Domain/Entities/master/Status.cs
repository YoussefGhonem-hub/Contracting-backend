using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.master
{
    public class Status : BaseAuditableEntity
    {
        public string? nameEn { get; set; }
        public string? nameAr { get; set; }
        public string? Code { get; set; }

        /// <summary>
        /// What the system should do when a request sits in this status — see
        /// <see cref="Contracting.Shared.Constants.StatusKinds"/>. Behaviour keys off this rather
        /// than off the status name, so admin-defined statuses cannot accidentally trigger the
        /// goods-receipt loop or make a request look final.
        ///
        /// Empty on rows created before this column existed; the resolver falls back to the old
        /// name matching for those, so legacy data keeps behaving exactly as it did.
        /// </summary>
        public string? Kind { get; set; }

        public int orderNumber { get; set; }
        public bool showInDropdown { get; set; }
        public string? iconName { get; set; }
    }
}

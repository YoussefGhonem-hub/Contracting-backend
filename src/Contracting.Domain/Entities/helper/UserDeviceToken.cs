using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.helper
{
    public class UserDeviceToken : BaseAuditableEntity
    {
        public Guid UserId { get; set; }
        public string FcmToken { get; set; } = default!;
        // "ar" or "en": the language the app on this device was in when it last registered the
        // token. Push notifications to this device are sent in this language.
        public string? Language { get; set; }
    }
}

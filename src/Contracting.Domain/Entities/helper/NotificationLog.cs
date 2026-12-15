using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.helper
{
    public class NotificationLog : BaseAuditableEntity
    {
        public Guid UserId { get; set; }
        public string? Token { get; set; }
        public string Title { get; set; } = default!;
        public string Body { get; set; } = default!;
        // Arabic forms of Title/Body (Title/Body hold English). Null for rows written before
        // notifications were stored in both languages - readers then fall back to Title/Body.
        public string? TitleAr { get; set; }
        public string? BodyAr { get; set; }
        public bool IsSent { get; set; }
        public bool IsRead { get; set; }
        public DateTimeOffset? ReadAt { get; set; }
        public string? ErrorMessage { get; set; }
        public Guid? EngineerId { get; set; }
        public Engineer? Engineer { get; set; }
        public Guid? DepartmentId { get; set; }
        public Guid? RequestId { get; set; }
        public Guid? ChatGroupId { get; set; }
        public string? Type { get; set; }
        public DateTimeOffset SentAt { get; set; }
    }
}

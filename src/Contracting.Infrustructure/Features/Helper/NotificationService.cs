using Contracting.Domain.Entities.helper;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.Helper;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Common;
using Contracting.Shared.CurrentUser;
using Contracting.Shared.Dtos.HelperDtos;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.Builder.Extensions;
using Hangfire;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using MapsterMapper;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Contracting.Infrustructure.Features.Helper
{
    public class NotificationService : INotificationService
    {
        private readonly ILogger<NotificationService> _logger;
        private readonly ApplicationDbContext _db;
        private readonly IBackgroundJobClient _backgroundJobClient;
        private readonly IMapper _mapper;

        public NotificationService(ILogger<NotificationService> logger, ApplicationDbContext db, IOptions<FirebaseSettings> firebaseOptions, IBackgroundJobClient backgroundJobClient, IMapper mapper)
        {
            _logger = logger;
            _mapper = mapper;

            if (FirebaseApp.DefaultInstance == null)
            {
                var settings = firebaseOptions.Value;
                var json = $@"{{
                ""type"": ""{settings.Type}"",
                ""project_id"": ""{settings.ProjectId}"",
                ""private_key_id"": ""{settings.PrivateKeyId}"",
                ""private_key"": ""{settings.PrivateKey}"",
                ""client_email"": ""{settings.ClientEmail}"",
                ""client_id"": ""{settings.ClientId}"",
                ""auth_uri"": ""{settings.AuthUri}"",
                ""token_uri"": ""{settings.TokenUri}"",
                ""auth_provider_x509_cert_url"": ""{settings.AuthProviderX509CertUrl}"",
                ""client_x509_cert_url"": ""{settings.ClientX509CertUrl}"",
                ""universe_domain"": ""{settings.UniverseDomain}""
            }}";
                FirebaseApp.Create(new AppOptions()
                {
                    Credential = GoogleCredential.FromJson(json)
                });
            }

            _db = db;
            _backgroundJobClient = backgroundJobClient;
        }

        public async Task<bool> GenerateToken(string fcmToken)
        {
            var currentUserId = Guid.Parse(CurrentUser.UserId);

            // Hard-delete any registrations of this token under OTHER users (stale cross-account
            // tokens). Use ExecuteDeleteAsync to bypass the soft-delete interceptor — a pruned token
            // that stays as IsDeleted=true would still block the unique index (UserId, FcmToken)
            // and prevent re-registration.
            await _db.userDeviceTokens
                .IgnoreQueryFilters()
                .Where(t => t.FcmToken == fcmToken && t.UserId != currentUserId)
                .ExecuteDeleteAsync();

            // The language the app is in right now (Accept-Language of this request). Pushes to
            // this device are sent in it, and the client re-registers when the user switches.
            var language = NotificationText.CurrentLanguage;

            // Check including soft-deleted rows so we can restore instead of inserting a duplicate.
            var existing = await _db.userDeviceTokens
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(t => t.UserId == currentUserId && t.FcmToken == fcmToken);

            if (existing is null)
            {
                _db.userDeviceTokens.Add(new UserDeviceToken
                {
                    UserId = currentUserId,
                    FcmToken = fcmToken,
                    Language = language
                });
                await _db.SaveChangesAsync();
                return true;
            }

            if (existing.IsDeleted)
            {
                // Token was previously pruned (Firebase once rejected it). Restore it — the client
                // has re-registered it, so it is valid again.
                existing.IsDeleted = false;
                existing.DeletedDate = null;
                existing.DeletedBy = null;
            }

            // Already registered: re-registering is how the client reports a language switch (and
            // its periodic refresh), so this is a success, not a failure.
            existing.Language = language;
            await _db.SaveChangesAsync();
            return true;
        }

        public async Task<bool> RemoveToken(string token)
        {
            // Hard-delete: bypass soft-delete so the unique index is freed for re-registration.
            var deleted = await _db.userDeviceTokens
                .IgnoreQueryFilters()
                .Where(t => t.UserId == Guid.Parse(CurrentUser.UserId) && t.FcmToken == token)
                .ExecuteDeleteAsync();
            return deleted > 0;
        }

        public async Task SendAsync(PushNotificationDto notification)
        {
            var data = notification.Data ?? new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(notification.EngineerId))
                data["EngineerId"] = notification.EngineerId;
            if (!string.IsNullOrEmpty(notification.DepartmentId))
                data["DepartmentId"] = notification.DepartmentId;
            if (!string.IsNullOrEmpty(notification.RequestId))
                data["RequestId"] = notification.RequestId;
            if (!string.IsNullOrEmpty(notification.ChatGroupId))
                data["ChatGroupId"] = notification.ChatGroupId;
            if (!string.IsNullOrEmpty(notification.Type))
                data["Type"] = notification.Type;

            var message = new Message()
            {
                Token = notification.Token,
                Notification = new Notification
                {
                    Title = notification.Title,
                    Body = notification.Body
                },
                Data = data
            };

            var isSent = false;
            var errorMessage = (string?)null;

            try
            {
                await FirebaseMessaging.DefaultInstance.SendAsync(message);
                isSent = true;
            }
            catch (FirebaseMessagingException fcmEx)
            {
                errorMessage = fcmEx.Message;
                _logger.LogError(fcmEx, "Failed to send Firebase notification");

                // A token Firebase reports as unregistered/invalid will never succeed again
                // (app uninstalled, token rotated without re-registering, etc.) - every future
                // notification to it would otherwise fail silently forever. Prune it now so the
                // recipient's remaining valid tokens (if any) aren't drowned out by dead ones.
                if (fcmEx.MessagingErrorCode == MessagingErrorCode.Unregistered
                    || fcmEx.MessagingErrorCode == MessagingErrorCode.InvalidArgument)
                {
                    await PruneStaleTokenAsync(notification.Token);
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                _logger.LogError(ex, "Failed to send Firebase notification");
            }
            finally
            {
                // Log the notification attempt
                await LogNotificationAsync(notification, isSent, errorMessage);
            }
        }

        private async Task PruneStaleTokenAsync(string token)
        {
            try
            {
                // Hard-delete: a soft-deleted token still occupies the unique index (UserId, FcmToken)
                // and silently blocks re-registration when the client gets a new token with the same value.
                var deleted = await _db.userDeviceTokens
                    .IgnoreQueryFilters()
                    .Where(t => t.FcmToken == token)
                    .ExecuteDeleteAsync();

                if (deleted > 0)
                    _logger.LogWarning(
                        "Removed {Count} stale FCM token registration(s) after Firebase reported the token as unregistered/invalid.",
                        deleted);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to prune stale FCM token");
            }
        }

        private async Task LogNotificationAsync(PushNotificationDto notification, bool isSent, string? errorMessage)
        {
            try
            {
                // A single logical notification can fan out to several FCM tokens when the recipient
                // has more than one registered device. All of those per-token delivery attempts are
                // folded into the ONE NotificationLog row created up-front in
                // SendNotificationToUserAsync (identified by NotificationLogId) — otherwise every
                // device/token the user owns (including stale, no-longer-valid tokens) would produce
                // its own row and the same message would appear duplicated in the "my notifications" list.
                if (notification.NotificationLogId.HasValue)
                {
                    var existing = await _db.NotificationLogs.FindAsync(notification.NotificationLogId.Value);
                    if (existing is not null)
                    {
                        existing.Token = notification.Token;
                        // Consider the logical notification "sent" as soon as any one device receives it;
                        // don't let a later failing token flip a prior success back to failed.
                        existing.IsSent = existing.IsSent || isSent;
                        existing.ErrorMessage = isSent ? null : errorMessage;
                        await _db.SaveChangesAsync();
                        return;
                    }
                }

                var engineerId = string.IsNullOrEmpty(notification.EngineerId) ? (Guid?)null : Guid.Parse(notification.EngineerId);
                var departmentId = string.IsNullOrEmpty(notification.DepartmentId) ? (Guid?)null : Guid.Parse(notification.DepartmentId);
                var requestId = string.IsNullOrEmpty(notification.RequestId) ? (Guid?)null : Guid.Parse(notification.RequestId);
                var chatGroupId = string.IsNullOrEmpty(notification.ChatGroupId) ? (Guid?)null : Guid.Parse(notification.ChatGroupId);

                // Attribute the log to the recipient. CurrentUser is empty inside the Hangfire
                // background job (no HTTP context), so rely on the recipient id carried on the DTO.
                var logUserId = notification.UserId
                    ?? (Guid.TryParse(CurrentUser.UserId, out var current) ? current : Guid.Empty);

                var notificationLog = new NotificationLog
                {
                    UserId = logUserId,
                    Token = notification.Token,
                    Title = notification.Title,
                    Body = notification.Body,
                    IsSent = isSent,
                    ErrorMessage = errorMessage,
                    EngineerId = engineerId,
                    DepartmentId = departmentId,
                    RequestId = requestId,
                    ChatGroupId = chatGroupId,
                    Type = notification.Type,
                    SentAt = Contracting.Shared.Common.DateTimeHelper.Now
                };

                _db.NotificationLogs.Add(notificationLog);
                await _db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to log notification");
            }
        }

        public Task SendNotificationToUserAsync(Guid userId, NotificationText title, NotificationText body, Guid? requestId = null, Guid? departmentId = null, Guid? chatGroupId = null, string? type = null)
            => SendToUserAsync(userId, title, body, requestId, departmentId, chatGroupId, type, skipActingUser: true);

        public Task SendFanOutNotificationAsync(Guid userId, NotificationText title, NotificationText body, Guid? requestId = null, Guid? departmentId = null, Guid? chatGroupId = null, string? type = null)
            // NOTE: intentionally no self-notification guard here — department fan-out notifications
            // must reach every member including the team lead who triggered the status change.
            => SendToUserAsync(userId, title, body, requestId, departmentId, chatGroupId, type, skipActingUser: false);

        private async Task SendToUserAsync(Guid userId, NotificationText title, NotificationText body, Guid? requestId, Guid? departmentId, Guid? chatGroupId, string? type, bool skipActingUser)
        {
            if (userId == Guid.Empty)
                return;

            var hasActingUser = Guid.TryParse(CurrentUser.UserId, out var actingUserId) && actingUserId != Guid.Empty;

            // Never notify the user who triggered the action about their own action.
            if (skipActingUser && hasActingUser && actingUserId == userId)
                return;

            // Resolve the EngineerId from the ApplicationUserId
            var engineerId = await _db.Engineers
                .Where(e => e.ApplicationUserId == userId)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync();

            // Each device carries the language its app was in when it registered, so a user with
            // an Arabic phone and an English browser gets each push in the right language.
            var devices = (await _db.userDeviceTokens
                    .Where(t => t.UserId == userId)
                    .Select(t => new { t.FcmToken, t.Language })
                    .ToListAsync())
                .GroupBy(t => t.FcmToken)
                .Select(g => g.First())
                .ToList();

            // Defensive: never push to a token that is also registered to the acting user — that
            // token is physically the sender's device, so pushing to it would notify the sender of
            // their own action. (GenerateToken keeps tokens single-owner; this guards stale data.)
            if (skipActingUser && hasActingUser)
            {
                var actingUserTokens = await _db.userDeviceTokens
                    .Where(t => t.UserId == actingUserId)
                    .Select(t => t.FcmToken)
                    .ToListAsync();

                if (actingUserTokens.Count > 0)
                    devices = devices.Where(d => !actingUserTokens.Contains(d.FcmToken)).ToList();
            }

            // Create exactly ONE NotificationLog row for this logical notification, regardless of how
            // many device tokens the recipient has registered. A recipient with two (or more) devices —
            // or a stale/rotated token that was never cleaned up alongside a current one — must still
            // see the message ONCE in "my notifications", not once per token. Each per-token push
            // attempt below folds its result (sent/failed) into this same row instead of inserting its
            // own (see LogNotificationAsync).
            //
            // This row must exist even when the recipient has NO registered device (tokens.Count == 0):
            // the "my notifications" list is this row's reader, and a user who simply hasn't opened the
            // mobile app yet (or is web-only) still needs to see they were notified - a push failure is
            // not a reason to make the notification invisible everywhere.
            //
            // Both languages are stored; the list endpoints pick one per reader (see ApplyLanguage).
            var notificationLog = new NotificationLog
            {
                UserId = userId,
                Title = title.En,
                Body = body.En,
                TitleAr = title.Ar,
                BodyAr = body.Ar,
                IsSent = false,
                EngineerId = engineerId,
                DepartmentId = departmentId,
                RequestId = requestId,
                ChatGroupId = chatGroupId,
                Type = type,
                SentAt = Contracting.Shared.Common.DateTimeHelper.Now
            };
            _db.NotificationLogs.Add(notificationLog);
            await _db.SaveChangesAsync();

            if (devices.Count == 0)
            {
                _logger.LogWarning("No FCM tokens for userId {UserId} — notification logged but not pushed to Firebase.", userId);
                return;
            }

            // enqueue a background job per token
            foreach (var device in devices)
            {
                var notification = new PushNotificationDto
                {
                    Token = device.FcmToken,
                    UserId = userId,
                    Title = title.For(device.Language),
                    Body = body.For(device.Language),
                    EngineerId = engineerId?.ToString(),
                    RequestId = requestId?.ToString(),
                    DepartmentId = departmentId?.ToString(),
                    ChatGroupId = chatGroupId?.ToString(),
                    Type = type,
                    NotificationLogId = notificationLog.Id
                };
                try
                {
                    // SendAsync (the background job) is the single source of truth for recording the
                    // real send result. It updates the shared NotificationLog row created above rather
                    // than inserting a new one — do NOT log here too, or every device/token would be
                    // written to NotificationLogs as its own row and show up duplicated in the list.
                    _backgroundJobClient.Enqueue<NotificationService>(svc => svc.SendAsync(notification));
                }
                catch (Exception ex)
                {
                    // Enqueue itself failed, so SendAsync will never run — log the failure here.
                    _logger.LogError(ex, "Failed to enqueue notification job");
                    await LogNotificationAsync(notification, false, ex.Message);
                }
            }
        }

        /// <summary>
        /// Shows a stored notification in the language of the current request (the reader's app
        /// language). Rows written before both languages were stored have no Arabic text and keep
        /// the text they were written with.
        /// </summary>
        private static void ApplyLanguage(GetNotificationDto dto, NotificationLog log)
        {
            var language = NotificationText.CurrentLanguage;
            dto.Title = new NotificationText(log.Title, log.TitleAr ?? log.Title).For(language);
            dto.Body = new NotificationText(log.Body, log.BodyAr ?? log.Body).For(language);
        }

        public async Task<PaginatedList<GetNotificationDto>> GetNotificationsByEngineerAsync(Guid engineerId, NotificationFilterDto filter)
        {
            var query = _db.NotificationLogs
                .Include(n => n.Engineer)
                .Where(n => n.EngineerId == engineerId)
                .AsNoTracking();

            if (filter.IsRead.HasValue)
            {
                query = query.Where(n => n.IsRead == filter.IsRead.Value);
            }

            query = query.OrderByDescending(n => n.CreatedDate);

            var totalCount = await query.CountAsync();

            if (totalCount == 0)
            {
                return new PaginatedList<GetNotificationDto>(
                    new List<GetNotificationDto>(),
                    0,
                    filter.PageIndex,
                    filter.PageSize);
            }

            var notifications = await query
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync();

            var requestIds = notifications
                .Where(n => n.RequestId.HasValue)
                .Select(n => n.RequestId!.Value)
                .Distinct()
                .ToList();

            var requestMeta = await ResolveRequestMetaAsync(requestIds);

            var dtos = notifications.Select(n =>
            {
                var dto = _mapper.Map<GetNotificationDto>(n);
                ApplyLanguage(dto, n);
                dto.EngineerName = n.Engineer != null
                    ? $"{n.Engineer.nameEn} / {n.Engineer.nameAr}"
                    : null;
                if (n.RequestId.HasValue && requestMeta.TryGetValue(n.RequestId.Value, out var meta))
                {
                    dto.RequestType  = meta.RequestType;
                    dto.RequestTitle = meta.Title;
                }
                return dto;
            }).ToList();

            return new PaginatedList<GetNotificationDto>(
                dtos,
                totalCount,
                filter.PageIndex,
                filter.PageSize);
        }

        public async Task<GetNotificationDto> GetNotificationByIdAsync(Guid notificationId)
        {
            var notification = await _db.NotificationLogs
                .Include(n => n.Engineer)
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == notificationId);

            if (notification is null)
                return null!;

            var dto = _mapper.Map<GetNotificationDto>(notification);
            ApplyLanguage(dto, notification);
            dto.EngineerName = notification.Engineer != null
                ? $"{notification.Engineer.nameEn} / {notification.Engineer.nameAr}"
                : null;

            if (notification.RequestId.HasValue)
            {
                dto.RequestTitle = await _db.EngineerRequests
                    .Where(r => r.Id == notification.RequestId.Value)
                    .Select(r => r.RequestTitle)
                    .FirstOrDefaultAsync();
            }

            return dto;
        }

        public async Task<GenericResponse> MarkAsReadAsync(Guid notificationId)
        {
            var notification = await _db.NotificationLogs
                .FirstOrDefaultAsync(n => n.Id == notificationId);

            if (notification is null)
                return GenericResponse.FailureResult("Notification not found.");

            if (notification.IsRead)
                return GenericResponse.SuccessResult("Notification already marked as read.");

            notification.IsRead = true;
                notification.ReadAt = Contracting.Shared.Common.DateTimeHelper.Now;
            await _db.SaveChangesAsync();

            return GenericResponse.SuccessResult("Notification marked as read.");
        }

        public async Task<GenericResponse> MarkAllAsReadAsync(Guid engineerId)
        {
            var unread = await _db.NotificationLogs
                .Where(n => n.EngineerId == engineerId && !n.IsRead)
                .ToListAsync();

            if (unread.Count == 0)
                return GenericResponse.SuccessResult("No unread notifications.");

            var now = Contracting.Shared.Common.DateTimeHelper.Now;
            foreach (var n in unread)
            {
                n.IsRead = true;
                n.ReadAt = now;
            }

            await _db.SaveChangesAsync();
            return GenericResponse.SuccessResult($"{unread.Count} notifications marked as read.");
        }

        public async Task<int> GetUnreadCountAsync(Guid engineerId)
        {
            return await _db.NotificationLogs
                .Where(n => n.EngineerId == engineerId && !n.IsRead)
                .CountAsync();
        }

        // ---------------------------------------------------------------------
        // Current-user (token-resolved) variants — keyed on UserId so they work
        // for every recipient, including clients/team members who are not engineers.
        // ---------------------------------------------------------------------

        public async Task<PaginatedList<GetNotificationDto>> GetMyNotificationsAsync(NotificationFilterDto filter)
        {
            if (!Guid.TryParse(CurrentUser.UserId, out var userId) || userId == Guid.Empty)
            {
                return new PaginatedList<GetNotificationDto>(
                    new List<GetNotificationDto>(), 0, filter.PageIndex, filter.PageSize);
            }

            var query = _db.NotificationLogs
                .Include(n => n.Engineer)
                .Where(n => n.UserId == userId)
                .AsNoTracking();

            if (filter.IsRead.HasValue)
            {
                query = query.Where(n => n.IsRead == filter.IsRead.Value);
            }

            query = query.OrderByDescending(n => n.CreatedDate);

            var totalCount = await query.CountAsync();

            if (totalCount == 0)
            {
                return new PaginatedList<GetNotificationDto>(
                    new List<GetNotificationDto>(), 0, filter.PageIndex, filter.PageSize);
            }

            var notifications = await query
                .Skip((filter.PageIndex - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync();

            var requestIds = notifications
                .Where(n => n.RequestId.HasValue)
                .Select(n => n.RequestId!.Value)
                .Distinct()
                .ToList();

            var requestMeta = await ResolveRequestMetaAsync(requestIds);

            var dtos = notifications.Select(n =>
            {
                var dto = _mapper.Map<GetNotificationDto>(n);
                ApplyLanguage(dto, n);
                dto.EngineerName = n.Engineer != null
                    ? $"{n.Engineer.nameEn} / {n.Engineer.nameAr}"
                    : null;
                if (n.RequestId.HasValue && requestMeta.TryGetValue(n.RequestId.Value, out var meta))
                {
                    dto.RequestType  = meta.RequestType;
                    dto.RequestTitle = meta.Title;
                }
                return dto;
            }).ToList();

            return new PaginatedList<GetNotificationDto>(
                dtos, totalCount, filter.PageIndex, filter.PageSize);
        }

        // Resolves (RequestType, RequestTitle) for a batch of request IDs by checking all four
        // request tables. Each ID appears in at most one table; the dictionary is safe to query
        // for any notification on the page without N+1 round-trips.
        private async Task<Dictionary<Guid, (string RequestType, string? Title)>> ResolveRequestMetaAsync(List<Guid> requestIds)
        {
            var meta = new Dictionary<Guid, (string, string?)>();
            if (requestIds.Count == 0) return meta;

            var erRows = await _db.EngineerRequests
                .Where(r => requestIds.Contains(r.Id))
                .Select(r => new { r.Id, r.RequestType, r.RequestTitle })
                .ToListAsync();
            foreach (var r in erRows)
                meta[r.Id] = (r.RequestType ?? "EngineerRequest", r.RequestTitle);

            var laRows = await _db.LaborAttendanceRequests
                .Where(r => requestIds.Contains(r.Id))
                .Select(r => new { r.Id, r.RequestNumber })
                .ToListAsync();
            foreach (var r in laRows)
                meta[r.Id] = ("LaborAttendance", r.RequestNumber);

            var fcRows = await _db.FinancialClearances
                .Where(r => requestIds.Contains(r.Id))
                .Select(r => new { r.Id, r.ClearanceNumber })
                .ToListAsync();
            foreach (var r in fcRows)
                meta[r.Id] = ("FinancialClearance", r.ClearanceNumber);

            var trRows = await _db.TransferRequests
                .Where(r => requestIds.Contains(r.Id))
                .Select(r => new { r.Id, r.RequestNumber })
                .ToListAsync();
            foreach (var r in trRows)
                meta[r.Id] = ("TransferRequest", r.RequestNumber);

            return meta;
        }

        public async Task<GenericResponse> MarkAllAsReadForCurrentUserAsync()
        {
            if (!Guid.TryParse(CurrentUser.UserId, out var userId) || userId == Guid.Empty)
                return GenericResponse.FailureResult("User not found.");

            var unread = await _db.NotificationLogs
                .Where(n => n.UserId == userId && !n.IsRead)
                .ToListAsync();

            if (unread.Count == 0)
                return GenericResponse.SuccessResult("No unread notifications.");

            var now = Contracting.Shared.Common.DateTimeHelper.Now;
            foreach (var n in unread)
            {
                n.IsRead = true;
                n.ReadAt = now;
            }

            await _db.SaveChangesAsync();
            return GenericResponse.SuccessResult($"{unread.Count} notifications marked as read.");
        }

        public async Task<int> GetMyUnreadCountAsync()
        {
            if (!Guid.TryParse(CurrentUser.UserId, out var userId) || userId == Guid.Empty)
                return 0;

            return await _db.NotificationLogs
                .Where(n => n.UserId == userId && !n.IsRead)
                .CountAsync();
        }

    }
}

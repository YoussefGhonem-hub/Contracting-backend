using Contracting.Domain.Entities.master;
using Contracting.Shared.Constants;

namespace Contracting.Infrustructure.Extensions.Helpers
{
    /// <summary>
    /// Single place that answers "does this status mean X?".
    ///
    /// Prefers the explicit <see cref="Status.Kind"/>. When a row has no kind yet — rows created
    /// before the column existed, or by a client that does not send it — it falls back to the
    /// original name/code keyword matching, so behaviour on existing data is unchanged.
    /// A row whose kind is <see cref="StatusKinds.Custom"/> is an explicit "no special
    /// behaviour" and deliberately matches nothing, which is what lets an admin name a workflow
    /// stage "Review Completed" without it triggering the goods-receipt flow.
    /// </summary>
    public static class StatusKindResolver
    {
        // The original keyword lists, kept only as the fallback for rows with no Kind.
        private static readonly string[] NewKeywords = { "new", "pending", "open", "submitted", "created" };
        private static readonly string[] InProgressKeywords = { "in progress", "progress", "processing", "working" };
        private static readonly string[] DelayedKeywords = { "delay", "delayed", "late", "overdue" };
        private static readonly string[] CompletedKeywords = { "completed", "complete", "done", "finished", "finish", "closed" };
        private static readonly string[] RejectedKeywords = { "rejected", "reject", "denied", "deny" };
        private static readonly string[] PendingInfoKeywords = { "missing information", "missing info", "missing_information" };
        private static readonly string[] OnHoldKeywords = { "on_hold", "on hold", "hold" };
        private static readonly string[] CancelledKeywords = { "cancelled", "canceled", "cancel" };

        /// <summary>Does the status identified by these fields carry the given kind?</summary>
        public static bool Is(string targetKind, string? kind, string? code, string? nameEn, string? nameAr)
        {
            if (!string.IsNullOrWhiteSpace(kind))
                return kind.Trim().Equals(targetKind, StringComparison.OrdinalIgnoreCase);

            var keywords = KeywordsFor(targetKind);
            if (keywords is null) return false;

            return HasKeyword(code, keywords)
                || HasKeyword(nameEn, keywords)
                || HasKeyword(nameAr, keywords);
        }

        public static bool Is(this Status? status, string targetKind)
            => status is not null && Is(targetKind, status.Kind, status.Code, status.nameEn, status.nameAr);

        /// <summary>True when the status accepts no further action (rejected or cancelled).</summary>
        public static bool IsTerminal(this Status? status)
            => status.Is(StatusKinds.Rejected) || status.Is(StatusKinds.Cancelled);

        /// <summary>
        /// The kind a status would resolve to today. Used by the migration backfill and by the
        /// admin API so a status always reports a concrete kind.
        /// </summary>
        public static string ResolveKind(string? kind, string? code, string? nameEn, string? nameAr)
        {
            if (!string.IsNullOrWhiteSpace(kind) && StatusKinds.IsValid(kind))
                return kind.Trim();

            // Order matters because the keyword lists can both match one name. The narrower
            // meanings are tried first so that, say, "Pending Information" resolves to
            // PendingInfo rather than to New (whose list contains "pending").
            foreach (var candidate in new[]
                     {
                         StatusKinds.PendingInfo, StatusKinds.OnHold, StatusKinds.Cancelled,
                         StatusKinds.Rejected, StatusKinds.Completed, StatusKinds.Delayed,
                         StatusKinds.InProgress, StatusKinds.New
                     })
            {
                if (Is(candidate, null, code, nameEn, nameAr))
                    return candidate;
            }

            return StatusKinds.Custom;
        }

        private static string[]? KeywordsFor(string targetKind) => targetKind switch
        {
            StatusKinds.New => NewKeywords,
            StatusKinds.InProgress => InProgressKeywords,
            StatusKinds.Delayed => DelayedKeywords,
            StatusKinds.Completed => CompletedKeywords,
            StatusKinds.Rejected => RejectedKeywords,
            StatusKinds.PendingInfo => PendingInfoKeywords,
            StatusKinds.OnHold => OnHoldKeywords,
            StatusKinds.Cancelled => CancelledKeywords,
            _ => null   // Custom and anything unknown match nothing
        };

        private static bool HasKeyword(string? value, string[] keywords)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var normalized = value.Trim().ToLowerInvariant();
            return keywords.Any(normalized.Contains);
        }
    }
}

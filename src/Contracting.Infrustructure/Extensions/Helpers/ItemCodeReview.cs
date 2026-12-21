using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;

namespace Contracting.Infrustructure.Extensions.Helpers
{
    /// <summary>
    /// The rules for correcting a line's item code during a review, shared by the request types
    /// that allow it (labor attendance and financial clearance) so they cannot drift apart.
    ///
    /// The code is a classification, not a cut: correcting it neither locks the row to whoever
    /// did it nor is blocked by somebody else having cut the amount. The submitted code is never
    /// overwritten; the correction is stored beside it.
    /// </summary>
    internal static class ItemCodeReview
    {
        /// <summary>Matches the column length on every table that stores an item code.</summary>
        public const int MaxLength = 100;

        public static string? Normalize(string? code)
            => string.IsNullOrWhiteSpace(code) ? null : code.Trim();

        /// <summary>A null code means "not sent", so it never counts as a change; blank clears.</summary>
        public static bool Changes(ReviewLineItemDto decision, string? currentCode)
            => decision.ItemCode is not null && Normalize(decision.ItemCode) != Normalize(currentCode);

        /// <summary>
        /// What to store beside the submitted code. Null when the new code is the submitted one
        /// (no correction left to record), empty when the review removed the code.
        /// </summary>
        public static string? ToStored(string? submittedCode, string? newCode)
            => newCode == Normalize(submittedCode) ? null : newCode ?? string.Empty;

        /// <summary>
        /// Does this line leave the amount decision exactly as it stands and only concern the item
        /// code? For a stage the code must really change: a row sent back untouched is the reviewer
        /// confirming the amount, which is still recorded against them. For a department correction
        /// an unchanged code counts too, so a client that posts every row of the request is not
        /// refused over — and does not take ownership of — rows it did not edit.
        /// </summary>
        public static bool IsCodeEditOnly(
            ReviewLineItemDto decision,
            ItemAdjustmentPermit permit,
            string? currentCode,
            decimal? approvedAmount,
            bool isExcluded,
            string? exclusionReason)
        {
            if (decision.ItemCode is null) return false;

            var leavesAmountAlone =
                (decision.ApprovedAmount is null || decision.ApprovedAmount == approvedAmount)
                && decision.IsExcluded == isExcluded
                && (!decision.IsExcluded || decision.ExclusionReason == exclusionReason);

            return leavesAmountAlone
                && (permit.IsDepartmentCorrection || Changes(decision, currentCode));
        }

        /// <summary>The activity log line for a review: what was decided, and each code's old and new value.</summary>
        public static string BuildTally(int reviewed, int excluded, IReadOnlyCollection<string> codeChanges)
            => $"{reviewed} item(s) reviewed, {excluded} excluded"
             + (codeChanges.Count > 0
                    ? $", {codeChanges.Count} item code(s) changed: {string.Join("; ", codeChanges)}"
                    : string.Empty)
             + ".";
    }
}

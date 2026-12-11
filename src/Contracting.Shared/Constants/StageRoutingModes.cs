namespace Contracting.Shared.Constants
{
    /// <summary>
    /// How a workflow stage decides which department reviews it.
    /// Stored as a string on the stage so adding a mode later needs no migration of existing rows.
    /// </summary>
    public static class StageRoutingModes
    {
        /// <summary>
        /// The stage always goes to its configured department. Every stage created before
        /// partner routing existed is this, which is why it is the default.
        /// </summary>
        public const string Fixed = "Fixed";

        /// <summary>
        /// The stage goes to whichever department is mapped to the requester's partner, falling
        /// back to the stage's own department when the requester has no partner or the partner has
        /// no mapping.
        /// </summary>
        public const string ByRequesterPartner = "ByRequesterPartner";

        public static readonly string[] All = { Fixed, ByRequesterPartner };

        public static bool IsValid(string? mode) =>
            !string.IsNullOrWhiteSpace(mode) &&
            All.Any(m => string.Equals(m, mode, StringComparison.OrdinalIgnoreCase));

        /// <summary>Maps any casing/null to the canonical constant, defaulting to <see cref="Fixed"/>.</summary>
        public static string Normalize(string? mode) =>
            All.FirstOrDefault(m => string.Equals(m, mode, StringComparison.OrdinalIgnoreCase)) ?? Fixed;
    }
}

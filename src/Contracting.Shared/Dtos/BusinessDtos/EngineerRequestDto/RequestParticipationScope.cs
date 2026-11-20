namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    /// <summary>
    /// How to narrow a request feed by the caller's own participation. Visibility rules
    /// still apply first; this only trims what the caller already has access to.
    /// </summary>
    public static class RequestParticipationScope
    {
        /// <summary>Everything the caller can see (default — preserves old behaviour).</summary>
        public const string All = "All";
        /// <summary>Only requests assigned to the caller, across every department they belong to.</summary>
        public const string AssignedToMe = "AssignedToMe";
        /// <summary>Only requests the caller created.</summary>
        public const string CreatedByMe = "CreatedByMe";
        /// <summary>Only requests the caller is assigned to or created.</summary>
        public const string AssignedToOrCreatedByMe = "AssignedToOrCreatedByMe";

        /// <summary>
        /// Only requests raised by a member of a department the caller leads. Lets a Team Leader
        /// isolate their team's work — most useful for a site team lead, whose engineers raise
        /// requests to other departments. Returns nothing for a caller who leads no department.
        /// </summary>
        public const string MyTeam = "MyTeam";

        public static readonly string[] AllValues = { All, AssignedToMe, CreatedByMe, AssignedToOrCreatedByMe, MyTeam };

        public static bool IsValid(string? value) =>
            string.IsNullOrWhiteSpace(value) || AllValues.Contains(value, StringComparer.OrdinalIgnoreCase);
    }
}

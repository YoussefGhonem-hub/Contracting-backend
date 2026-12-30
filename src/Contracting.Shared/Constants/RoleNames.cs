namespace Contracting.Shared.Constants
{
    public static class RoleNames
    {
        public const string SuperAdmin = "SuperAdmin";
        public const string Admin = "Admin";
        public const string Teamleadengineer = "Teamlead-engineer";
        public const string Siteengineer = "Site-engineer";
        public const string Officeengineer = "Office-engineer";
        public const string Accounts = "Accounts";
        public const string IT = "IT";
        public const string Viewer = "Viewer";
        public const string Client = "Client";

        /// <summary>
        /// Gets all available role names
        /// </summary>
        public static readonly string[] All = new[]
        {
            SuperAdmin,
            Admin,
            Teamleadengineer,
            Siteengineer,
            Officeengineer,
            Accounts,
            IT,
            Viewer,
            Client
        };

        /// <summary>
        /// Roles that can be held inside a department. An engineer carries exactly one of these
        /// per department, and it may differ from one department to the next: Team Leader
        /// (<see cref="Teamleadengineer"/>) in one, employee (<see cref="Siteengineer"/> /
        /// <see cref="Officeengineer"/>) in another.
        /// </summary>
        public static readonly string[] DepartmentRoles = new[]
        {
            Teamleadengineer,
            Siteengineer,
            Officeengineer
        };

        /// <summary>
        /// Checks if a role name is valid
        /// </summary>
        public static bool IsValid(string roleName)
        {
            return All.Contains(roleName, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Is this one of the per-department engineer roles?</summary>
        public static bool IsDepartmentRole(string? roleName)
        {
            return roleName is not null && DepartmentRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
        }
    }
}

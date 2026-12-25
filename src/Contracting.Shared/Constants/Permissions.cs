namespace Contracting.Shared.Constants
{
    /// <summary>
    /// The permission catalogue: what a user may see and do. "Where" (which countries) is decided
    /// separately by the branch scope — see COUNTRY_SCOPED_SUPER_ADMIN_DESIGN.md.
    ///
    /// A permission is granted to a user through a profile: an Identity role that carries the
    /// permission as a role claim (<see cref="ClaimType"/>). <see cref="RoleNames.SuperAdmin"/>
    /// holds every permission implicitly, including ones added here later.
    ///
    /// The string values are stored in the database and sent to the apps — never rename one;
    /// add a new key and migrate instead.
    /// </summary>
    public static class Permissions
    {
        /// <summary>Claim type used on security.RoleClaims rows.</summary>
        public const string ClaimType = "permission";

        public static class Dashboard
        {
            public const string View = "Dashboard.View";
        }

        public static class Requests
        {
            /// <summary>See every request in scope — not only the ones you raised, hold or lead.</summary>
            public const string ViewAll = "Requests.ViewAll";
            /// <summary>Take actions, assign and reassign on any request in scope.</summary>
            public const string Act = "Requests.Act";
            public const string Delete = "Requests.Delete";
        }

        public static class Reports
        {
            public const string View = "Reports.View";
            public const string Export = "Reports.Export";
        }

        public static class Projects
        {
            public const string View = "Projects.View";
            public const string Manage = "Projects.Manage";
        }

        public static class Engineers
        {
            public const string View = "Engineers.View";
            /// <summary>Create and edit engineers, reset their passwords.</summary>
            public const string Manage = "Engineers.Manage";
        }

        public static class Departments
        {
            public const string View = "Departments.View";
            public const string Manage = "Departments.Manage";
        }

        public static class Partners
        {
            public const string Manage = "Partners.Manage";
        }

        public static class Workflows
        {
            /// <summary>Request workflows and request-type default departments.</summary>
            public const string Manage = "Workflows.Manage";
        }

        public static class Clients
        {
            public const string View = "Clients.View";
            /// <summary>Clients and their portal content: drawings, invoices, 2D/3D, variation orders.</summary>
            public const string Manage = "Clients.Manage";
        }

        public static class Chat
        {
            public const string Manage = "Chat.Manage";
        }

        public static class Setup
        {
            /// <summary>
            /// Data shared by every country: statuses, priorities, construction items, special
            /// fields, survey questions, branches. Global only — see <see cref="PermissionInfo.GlobalOnly"/>.
            /// </summary>
            public const string Manage = "Setup.Manage";
        }

        public static class Access
        {
            /// <summary>Profiles, back-office users and their country access. Global only.</summary>
            public const string Manage = "Access.Manage";
        }

        /// <summary>Every permission, with the labels the admin screen shows.</summary>
        public static readonly IReadOnlyList<PermissionInfo> All = new List<PermissionInfo>
        {
            new(Dashboard.View,      "Dashboard",   "View dashboard",                 "عرض لوحة التحكم"),

            new(Requests.ViewAll,    "Requests",    "View all requests",              "عرض كل الطلبات"),
            new(Requests.Act,        "Requests",    "Act on, assign and reassign requests", "اتخاذ إجراء وإسناد الطلبات"),
            new(Requests.Delete,     "Requests",    "Delete requests",                "حذف الطلبات"),

            new(Reports.View,        "Reports",     "View reports and analytics",     "عرض التقارير والتحليلات"),
            new(Reports.Export,      "Reports",     "Export reports",                 "تصدير التقارير"),

            new(Projects.View,       "Projects",    "View projects",                  "عرض المشاريع"),
            new(Projects.Manage,     "Projects",    "Create and edit projects",       "إضافة وتعديل المشاريع"),

            new(Engineers.View,      "Engineers",   "View engineers",                 "عرض المهندسين"),
            new(Engineers.Manage,    "Engineers",   "Create and edit engineers",      "إضافة وتعديل المهندسين"),

            new(Departments.View,    "Departments", "View departments",               "عرض الأقسام"),
            new(Departments.Manage,  "Departments", "Create and edit departments",    "إضافة وتعديل الأقسام"),

            new(Partners.Manage,     "Partners",    "Manage partners",                "إدارة الشركاء"),
            new(Workflows.Manage,    "Workflows",   "Manage workflows and default departments", "إدارة مسارات العمل والأقسام الافتراضية"),

            new(Clients.View,        "Clients",     "View clients",                   "عرض العملاء"),
            new(Clients.Manage,      "Clients",     "Manage clients and portal content", "إدارة العملاء ومحتوى البوابة"),

            new(Chat.Manage,         "Chat",        "Manage client chats",            "إدارة محادثات العملاء"),

            new(Setup.Manage,        "Setup",       "Edit shared setup (statuses, priorities, items, branches)", "تعديل الإعدادات المشتركة (الحالات، الأولويات، البنود، الفروع)", GlobalOnly: true),
            new(Access.Manage,       "Access",      "Manage users, profiles and country access", "إدارة المستخدمين والصلاحيات والدول", GlobalOnly: true),
        };

        private static readonly HashSet<string> Known =
            new(All.Select(p => p.Key), StringComparer.Ordinal);

        private static readonly HashSet<string> GlobalOnlyKeys =
            new(All.Where(p => p.GlobalOnly).Select(p => p.Key), StringComparer.Ordinal);

        public static bool IsKnown(string? key) => key is not null && Known.Contains(key);

        /// <summary>
        /// Changes data shared by every country, so it takes effect only for a user who sees every
        /// country — whatever their profile says. Stops a partner's account from editing the other
        /// country's statuses or granting itself more access.
        /// </summary>
        public static bool IsGlobalOnly(string key) => GlobalOnlyKeys.Contains(key);
    }

    /// <param name="Key">Stored value, e.g. "Projects.Manage".</param>
    /// <param name="Module">Group on the admin screen.</param>
    /// <param name="GlobalOnly">Effective only for users with every country (HasAllBranches).</param>
    public sealed record PermissionInfo(string Key, string Module, string NameEn, string NameAr, bool GlobalOnly = false);
}

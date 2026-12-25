using Contracting.Infrustructure.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Contracting.API.Authorization
{
    /// <summary>
    /// <c>[HasPermission(Permissions.Projects.Manage)]</c> — the permission-based replacement for
    /// <c>[Authorize(Roles = "...")]</c>. The permission is resolved from the database through
    /// <see cref="ICurrentAccess"/> (cached a minute), not from the token.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class HasPermissionAttribute : AuthorizeAttribute
    {
        public const string PolicyPrefix = "permission:";

        public HasPermissionAttribute(string permission) : base(PolicyPrefix + permission)
        {
            Permission = permission;
        }

        public string Permission { get; }
    }

    public sealed class PermissionRequirement : IAuthorizationRequirement
    {
        public PermissionRequirement(string permission) => Permission = permission;
        public string Permission { get; }
    }

    /// <summary>Builds a policy on demand for every "permission:X" name, so no policy has to be registered per permission.</summary>
    public sealed class PermissionPolicyProvider : IAuthorizationPolicyProvider
    {
        private readonly DefaultAuthorizationPolicyProvider _fallback;

        public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
            => _fallback = new DefaultAuthorizationPolicyProvider(options);

        public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            if (policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
            {
                var permission = policyName[HasPermissionAttribute.PolicyPrefix.Length..];
                return Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .AddRequirements(new PermissionRequirement(permission))
                    .Build());
            }

            return _fallback.GetPolicyAsync(policyName);
        }

        public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();
        public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();
    }

    public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly ICurrentAccess _access;

        public PermissionAuthorizationHandler(ICurrentAccess access) => _access = access;

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (context.User.Identity?.IsAuthenticated != true) return;

            var access = await _access.GetAsync();
            // IsSystem means "no signed-in user" — never true here, but never let it pass either.
            if (!access.IsSystem && access.Has(requirement.Permission))
                context.Succeed(requirement);
        }
    }
}

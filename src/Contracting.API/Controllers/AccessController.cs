using Contracting.API.Authorization;
using Contracting.API.Controllers.Shared;
using Contracting.Infrustructure.Access;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.AccessDtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Contracting.API.Controllers
{
    /// <summary>
    /// Who can see which countries and do what: permission profiles and back-office users (a
    /// partner's account, accounts staff). Engineers keep being managed from the engineer screens.
    ///
    /// Everything here needs <c>Access.Manage</c>, which only takes effect for a user who sees
    /// every country — a partner's account can never manage access, whatever its profile says.
    /// The signed-in user's own access is <c>GET /api/Auth/me/access</c>.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [HasPermission(Permissions.Access.Manage)]
    public class AccessController : APIBaseController
    {
        private readonly IAccessManagementService _service;

        public AccessController(IAccessManagementService service) => _service = service;

        /// <summary>The permission catalogue, grouped by module — the checkboxes of the profile editor.</summary>
        [HttpGet("permissions")]
        public IActionResult GetPermissions() => Ok(_service.GetPermissionCatalogue());

        // ── Profiles ────────────────────────────────────────────────────────────────────────────

        [HttpGet("profiles")]
        public async Task<IActionResult> GetProfiles(CancellationToken ct)
            => Ok(await _service.GetProfilesAsync(ct));

        [HttpPost("profiles")]
        public async Task<IActionResult> CreateProfile([FromBody] SaveProfileDto dto, CancellationToken ct)
        {
            var result = await _service.CreateProfileAsync(dto, ct);
            return result.Match(p => Ok(p), errors => Problem(errors));
        }

        /// <summary>Replaces the profile's permissions (and display name). Built-in SuperAdmin, engineer roles and Client are refused.</summary>
        [HttpPut("profiles/{id:guid}")]
        public async Task<IActionResult> UpdateProfile(Guid id, [FromBody] SaveProfileDto dto, CancellationToken ct)
        {
            var result = await _service.UpdateProfileAsync(id, dto, ct);
            return result.Match(p => Ok(p), errors => Problem(errors));
        }

        /// <summary>409 while any user still has the profile. Built-in profiles cannot be deleted.</summary>
        [HttpDelete("profiles/{id:guid}")]
        public async Task<IActionResult> DeleteProfile(Guid id, CancellationToken ct)
        {
            var result = await _service.DeleteProfileAsync(id, ct);
            return result.Match(_ => NoContent(), errors => Problem(errors));
        }

        // ── Users ───────────────────────────────────────────────────────────────────────────────

        /// <summary>Back-office users: anyone with a profile managed here or any country access.</summary>
        [HttpGet("users")]
        public async Task<IActionResult> GetUsers([FromQuery] AccessUserFilterDto filter, CancellationToken ct)
            => Ok(await _service.GetUsersAsync(filter, ct));

        [HttpGet("users/{id:guid}")]
        public async Task<IActionResult> GetUser(Guid id, CancellationToken ct)
        {
            var result = await _service.GetUserAsync(id, ct);
            return result.Match(u => Ok(u), errors => Problem(errors));
        }

        /// <summary>Create a back-office user, e.g. a partner's account: profiles + countries (or all countries).</summary>
        [HttpPost("users")]
        public async Task<IActionResult> CreateUser([FromBody] CreateAccessUserDto dto, CancellationToken ct)
        {
            var result = await _service.CreateUserAsync(dto, ct);
            return result.Match(u => Ok(u), errors => Problem(errors));
        }

        /// <summary>
        /// Replace a user's profiles, countries and active flag. Engineer roles and Client are kept
        /// untouched. You cannot edit yourself. Passwords: <c>POST /api/Auth/admin-reset-password</c>.
        /// </summary>
        [HttpPut("users/{id:guid}")]
        public async Task<IActionResult> UpdateUser(Guid id, [FromBody] UpdateAccessUserDto dto, CancellationToken ct)
        {
            var result = await _service.UpdateUserAsync(id, dto, ct);
            return result.Match(u => Ok(u), errors => Problem(errors));
        }
    }
}

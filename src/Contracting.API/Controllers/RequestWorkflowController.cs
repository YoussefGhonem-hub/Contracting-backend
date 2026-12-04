using Contracting.API.Controllers.Shared;
using Contracting.Application.Features.Master.RequestWorkflow;
using Contracting.Shared.Dtos.MasterDtos.RequestWorkflowDtos;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Contracting.API.Controllers
{
    /// <summary>
    /// Admin configuration of the stage workflows a request must pass through — ordered stages,
    /// each owned by a department. **Managed entirely from the Angular admin area**; the mobile
    /// app only reads a request's workflow state, it never configures one.
    ///
    /// Workflows are versioned: editing one creates a new version and retires the old, so
    /// requests already mid-approval keep running the definition they started on.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class RequestWorkflowController : APIBaseController
    {
        private readonly IMediator _mediator;

        public RequestWorkflowController(IMediator mediator) => _mediator = mediator;

        // Create the workflow for a branch + request type
        [HttpPost]
        [Authorize(Roles = "SuperAdmin,IT")]
        public async Task<IActionResult> Create([FromBody] CreateRequestWorkflowDto dto)
        {
            var result = await _mediator.Send(new CreateRequestWorkflowCommand(dto));
            return result.Match(workflow => Ok(workflow), errors => Problem(errors));
        }

        // Edit a workflow — saves as a NEW version, leaving in-flight requests on the old one
        [HttpPut]
        [Authorize(Roles = "SuperAdmin,IT")]
        public async Task<IActionResult> Update([FromBody] UpdateRequestWorkflowDto dto)
        {
            var result = await _mediator.Send(new UpdateRequestWorkflowCommand(dto));
            return result.Match(workflow => Ok(workflow), errors => Problem(errors));
        }

        // Deactivate — new requests stop picking it up, in-flight ones finish on it
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "SuperAdmin,IT")]
        public async Task<IActionResult> Deactivate(Guid id)
        {
            var result = await _mediator.Send(new DeactivateRequestWorkflowCommand(id));
            return result.Match(success => Ok(success), errors => Problem(errors));
        }

        // Every workflow version configured for a branch (admin config page)
        [HttpGet("branch/{branchId:guid}")]
        public async Task<IActionResult> GetAllForBranch(Guid branchId)
        {
            var result = await _mediator.Send(new GetRequestWorkflowsForBranchQuery(branchId));
            return result.Match(workflows => Ok(workflows), errors => Problem(errors));
        }

        // The active BRANCH DEFAULT for a branch + request type. 404 when none is configured.
        // A department with a workflow of its own does not run this one — ask `resolve` for what
        // a given department will actually do.
        [HttpGet("active/{branchId:guid}/{requestType}")]
        public async Task<IActionResult> GetActive(Guid branchId, string requestType)
        {
            var result = await _mediator.Send(new GetActiveRequestWorkflowQuery(branchId, requestType));
            return result.Match(workflow => Ok(workflow), errors => Problem(errors));
        }

        // Which workflow a request addressed to this department would actually run, and why:
        // the department's own, the branch default, or none. Always 200 when the department and
        // request type are valid — `source: "None"` is the answer for "no workflow at all",
        // rather than a 404 the config screen would have to special-case.
        [HttpGet("resolve/{departmentId:guid}/{requestType}")]
        public async Task<IActionResult> Resolve(Guid departmentId, string requestType)
        {
            var result = await _mediator.Send(new ResolveRequestWorkflowQuery(departmentId, requestType));
            return result.Match(resolved => Ok(resolved), errors => Problem(errors));
        }

        // One workflow version, including its in-flight request count
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _mediator.Send(new GetRequestWorkflowByIdQuery(id));
            return result.Match(workflow => Ok(workflow), errors => Problem(errors));
        }
    }
}

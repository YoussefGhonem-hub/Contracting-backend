using Contracting.API.Controllers.Shared;
using Contracting.Application.Features.Business.LaborAttendance.Command.CreateLaborAttendance;
using Contracting.Application.Features.Business.LaborAttendance.Command.DeleteLaborAttendance;
using Contracting.Application.Features.Business.LaborAttendance.Command.ReassignLaborAttendance;
using Contracting.Application.Features.Business.LaborAttendance.Command.TakeActionLaborAttendance;
using Contracting.Application.Features.Business.LaborAttendance.Command.UpdateLaborAttendance;
using Contracting.Application.Features.Business.LaborAttendance.Query.GetAllLaborAttendances;
using Contracting.Application.Features.Business.LaborAttendance.Query.GetLaborAttendanceById;
using Contracting.Application.Features.Business.LaborAttendance.Query.GetPublicLaborAttendanceReport;
using Contracting.Application.Features.Business.LaborAttendance.Query.GetWorkflowState;
using Contracting.Shared.BusinessDtos.LaborAttendanceDto;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Contracting.Application.Features.Business.LaborAttendance.Query.LineItemReview;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;

namespace Contracting.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class LaborAttendanceController : APIBaseController
    {
        private readonly IMediator _mediator;
        public LaborAttendanceController(IMediator mediator) => _mediator = mediator;

        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateLaborAttendanceRequestDto dto)
        {
            var result = await _mediator.Send(new CreateLaborAttendanceCommand(dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpPut]
        public async Task<IActionResult> Update([FromForm] UpdateLaborAttendanceRequestDto dto)
        {
            var result = await _mediator.Send(new UpdateLaborAttendanceCommand(dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _mediator.Send(new DeleteLaborAttendanceCommand(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _mediator.Send(new GetLaborAttendanceByIdQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Public printable report — anonymous access by unguessable GUID.
        // Returns the request + creator/approver signatories with signature URLs.
        [HttpGet("public/{id:guid}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetPublicReport(Guid id)
        {
            var result = await _mediator.Send(new GetPublicLaborAttendanceReportQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] LaborAttendanceFilterDto filter)
        {
            var result = await _mediator.Send(new GetAllLaborAttendancesQuery(filter));
            return Ok(result);
        }

        [HttpPost("{id:guid}/action")]
        public async Task<IActionResult> TakeAction(Guid id, [FromBody] LaborAttendanceActionDto dto)
        {
            var result = await _mediator.Send(new TakeActionLaborAttendanceCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Where this sheet sits in its configured workflow, and what the caller may do about
        // it. Same response shape as the engineer-request endpoint of the same name.
        // hasWorkflow=false means no workflow is configured for this request type — the client
        // keeps its existing status-based UI.
        [HttpGet("{id:guid}/workflow")]
        public async Task<IActionResult> GetWorkflowState(Guid id)
        {
            var result = await _mediator.Send(new GetLaborAttendanceWorkflowStateQuery(id));
            return result.Match(state => Ok(state), errors => Problem(errors));
        }

        // Reassign the request to a different engineer (status unchanged)
        [HttpPost("{id:guid}/reassign")]
        public async Task<IActionResult> Reassign(Guid id, [FromBody] ReassignLaborAttendanceDto dto)
        {
            var result = await _mediator.Send(new ReassignLaborAttendanceCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Cost Control / Finance review screen data for this sheet: what was claimed per line,
        // what has been approved, and what is struck off. Same shape for every request type —
        // each row's amountKind says whether the figure is a Quantity, a Value or an Amount.
        [HttpGet("{id:guid}/items/review-context")]
        public async Task<IActionResult> GetLineItemReviewContext(Guid id)
        {
            var result = await _mediator.Send(new GetLaborAttendanceLineItemReviewContextQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Apply a review: cut approved figures, strike off lines that are not supported, and
        // correct the item code a row is charged to. Two ways in, both reported by the workflow
        // state's canAdjustItems:
        //   • the sheet sits at a stage configured with canAdjustItems — a review;
        //   • the workflow has finished and the department holding the sheet corrects it. It may
        //     change any row's item code, but not an amount a review stage decided.
        [HttpPost("{id:guid}/items/review")]
        public async Task<IActionResult> ReviewLineItems(Guid id, [FromBody] ReviewLineItemsDto dto)
        {
            var result = await _mediator.Send(new ReviewLaborAttendanceLineItemsCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }
    }
}

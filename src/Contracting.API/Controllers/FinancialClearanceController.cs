using Contracting.API.Controllers.Shared;
using Contracting.Application.Features.Business.FinancialClearance.Command.CreateFinancialClearance;
using Contracting.Application.Features.Business.FinancialClearance.Command.DeleteFinancialClearance;
using Contracting.Application.Features.Business.FinancialClearance.Command.ReassignFinancialClearance;
using Contracting.Application.Features.Business.FinancialClearance.Command.TakeActionFinancialClearance;
using Contracting.Application.Features.Business.FinancialClearance.Command.UpdateFinancialClearance;
using Contracting.Application.Features.Business.FinancialClearance.Query.GetAllFinancialClearances;
using Contracting.Application.Features.Business.FinancialClearance.Query.GetFinancialClearanceById;
using Contracting.Application.Features.Business.FinancialClearance.Query.GetPublicFinancialClearanceReport;
using Contracting.Application.Features.Business.FinancialClearance.Query.GetWorkflowState;
using Contracting.Shared.BusinessDtos.FinancialClearanceDto;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Contracting.Application.Features.Business.FinancialClearance.Query.LineItemReview;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;

namespace Contracting.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class FinancialClearanceController : APIBaseController
    {
        private readonly IMediator _mediator;
        public FinancialClearanceController(IMediator mediator) => _mediator = mediator;

        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateFinancialClearanceDto dto)
        {
            var result = await _mediator.Send(new CreateFinancialClearanceCommand(dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpPut]
        public async Task<IActionResult> Update([FromForm] UpdateFinancialClearanceDto dto)
        {
            var result = await _mediator.Send(new UpdateFinancialClearanceCommand(dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _mediator.Send(new DeleteFinancialClearanceCommand(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _mediator.Send(new GetFinancialClearanceByIdQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Public printable report — anonymous access by unguessable GUID.
        // Returns the clearance + creator/approver signatories with signature URLs.
        [HttpGet("public/{id:guid}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetPublicReport(Guid id)
        {
            var result = await _mediator.Send(new GetPublicFinancialClearanceReportQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] FinancialClearanceFilterDto filter)
        {
            var result = await _mediator.Send(new GetAllFinancialClearancesQuery(filter));
            return Ok(result);
        }

        [HttpPost("{id:guid}/action")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> TakeAction(Guid id, [FromForm] FinancialClearanceActionDto dto)
        {
            var result = await _mediator.Send(new TakeActionFinancialClearanceCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Where this clearance sits in its configured workflow, and what the caller may do about
        // it. Same response shape as the engineer-request endpoint of the same name.
        // hasWorkflow=false means no workflow is configured for this request type — the client
        // keeps its existing status-based UI.
        [HttpGet("{id:guid}/workflow")]
        public async Task<IActionResult> GetWorkflowState(Guid id)
        {
            var result = await _mediator.Send(new GetFinancialClearanceWorkflowStateQuery(id));
            return result.Match(state => Ok(state), errors => Problem(errors));
        }

        // Reassign the request to a different engineer (status unchanged)
        [HttpPost("{id:guid}/reassign")]
        public async Task<IActionResult> Reassign(Guid id, [FromBody] ReassignFinancialClearanceDto dto)
        {
            var result = await _mediator.Send(new ReassignFinancialClearanceCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Cost Control / Finance review screen data for this clearance: what was claimed per line,
        // what has been approved, and what is struck off. Same shape for every request type —
        // each row's amountKind says whether the figure is a Quantity, a Value or an Amount.
        [HttpGet("{id:guid}/items/review-context")]
        public async Task<IActionResult> GetLineItemReviewContext(Guid id)
        {
            var result = await _mediator.Send(new GetFinancialClearanceLineItemReviewContextQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Apply a review: cut approved figures, strike off lines that are not supported, and
        // correct the item code a line is charged to. Two ways in, both reported by the workflow
        // state's canAdjustItems:
        //   • the clearance sits at a stage configured with canAdjustItems — a review;
        //   • the workflow has finished and the department holding the clearance corrects it. It
        //     may change any line's item code, but not a value a review stage decided.
        [HttpPost("{id:guid}/items/review")]
        public async Task<IActionResult> ReviewLineItems(Guid id, [FromBody] ReviewLineItemsDto dto)
        {
            var result = await _mediator.Send(new ReviewFinancialClearanceLineItemsCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }
    }
}

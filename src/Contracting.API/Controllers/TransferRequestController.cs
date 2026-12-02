using Contracting.API.Controllers.Shared;
using Contracting.Application.Features.Business.TransferRequest.Command.CreateTransferRequest;
using Contracting.Application.Features.Business.TransferRequest.Command.DeleteTransferRequest;
using Contracting.Application.Features.Business.TransferRequest.Command.TakeActionTransferRequest;
using Contracting.Application.Features.Business.TransferRequest.Command.UpdateTransferRequest;
using Contracting.Application.Features.Business.TransferRequest.Query.GetAllTransferRequests;
using Contracting.Application.Features.Business.TransferRequest.Query.GetPublicTransferRequestReport;
using Contracting.Application.Features.Business.TransferRequest.Query.GetTransferRequestById;
using Contracting.Application.Features.Business.TransferRequest.Query.GetWorkflowState;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Contracting.Application.Features.Business.TransferRequest.Query.LineItemReview;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Application.Features.Business.TransferRequest.Command.ReassignTransferRequest;

namespace Contracting.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class TransferRequestController : APIBaseController
    {
        private readonly IMediator _mediator;
        public TransferRequestController(IMediator mediator) => _mediator = mediator;

        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateTransferRequestDto dto)
        {
            var result = await _mediator.Send(new CreateTransferRequestCommand(dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpPut]
        public async Task<IActionResult> Update([FromForm] UpdateTransferRequestDto dto)
        {
            var result = await _mediator.Send(new UpdateTransferRequestCommand(dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _mediator.Send(new DeleteTransferRequestCommand(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _mediator.Send(new GetTransferRequestByIdQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Public printable report — anonymous access by unguessable GUID.
        // Returns the transfer + creator/receiver signatories with signature URLs.
        [HttpGet("public/{id:guid}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetPublicReport(Guid id)
        {
            var result = await _mediator.Send(new GetPublicTransferRequestReportQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] TransferRequestFilterDto filter)
        {
            var result = await _mediator.Send(new GetAllTransferRequestsQuery(filter));
            return Ok(result);
        }

        [HttpPost("{id:guid}/action")]
        public async Task<IActionResult> TakeAction(Guid id, [FromBody] TransferRequestActionDto dto)
        {
            var result = await _mediator.Send(new TakeActionTransferRequestCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Where this transfer sits in its configured workflow, and what the caller may do about
        // it. Same response shape as the engineer-request endpoint of the same name.
        // hasWorkflow=false means no workflow is configured for this request type — the client
        // keeps its existing status-based UI.
        [HttpGet("{id:guid}/workflow")]
        public async Task<IActionResult> GetWorkflowState(Guid id)
        {
            var result = await _mediator.Send(new GetTransferRequestWorkflowStateQuery(id));
            return result.Match(state => Ok(state), errors => Problem(errors));
        }

        // Cost Control / Finance review screen data for this transfer request: what was claimed per line,
        // what has been approved, and what is struck off. Same shape for every request type —
        // each row's amountKind says whether the figure is a Quantity, a Value or an Amount.
        [HttpGet("{id:guid}/items/review-context")]
        public async Task<IActionResult> GetLineItemReviewContext(Guid id)
        {
            var result = await _mediator.Send(new GetTransferRequestLineItemReviewContextQuery(id));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Apply a review: cut approved figures and strike off lines that are not supported.
        // Only available while the transfer request sits at a stage configured with canAdjustItems.
        [HttpPost("{id:guid}/items/review")]
        public async Task<IActionResult> ReviewLineItems(Guid id, [FromBody] ReviewLineItemsDto dto)
        {
            var result = await _mediator.Send(new ReviewTransferRequestLineItemsCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }

        // Assign the request to an engineer, or hand it to a different one (status unchanged).
        // Covers the first assignment too: a workflow stage advance clears the assignee, so the
        // receiving team lead needs to be able to distribute the work.
        [HttpPost("{id:guid}/reassign")]
        public async Task<IActionResult> Reassign(Guid id, [FromBody] ReassignTransferRequestDto dto)
        {
            var result = await _mediator.Send(new ReassignTransferRequestCommand(id, dto));
            return result.Match(r => Ok(r), errors => Problem(errors));
        }
    }
}

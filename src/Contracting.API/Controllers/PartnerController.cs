using Contracting.API.Controllers.Shared;
using Contracting.Application.Features.Master.Partner;
using Contracting.Shared.Dtos.MasterDtos.PartnerDtos;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Contracting.API.Controllers
{
    /// <summary>
    /// The shareholder companies that operate inside a branch. Egypt, for example, is run by three
    /// partners who share one set of functional departments but keep their own people and their own
    /// review desks.
    ///
    /// A partner is not a department and not a branch. Its only behavioural use is workflow
    /// routing: a stage set to route "by requester partner" sends the request to whichever
    /// department is mapped to the partner the requester belongs to.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PartnerController : APIBaseController
    {
        private readonly IMediator _mediator;

        public PartnerController(IMediator mediator) => _mediator = mediator;

        [HttpPost]
        [Authorize(Roles = "SuperAdmin,IT")]
        public async Task<IActionResult> Create([FromBody] CreatePartnerDto dto)
        {
            var result = await _mediator.Send(new CreatePartnerCommand(dto));
            return result.Match(partner => Ok(partner), errors => Problem(errors));
        }

        [HttpPut]
        [Authorize(Roles = "SuperAdmin,IT")]
        public async Task<IActionResult> Update([FromBody] UpdatePartnerDto dto)
        {
            var result = await _mediator.Send(new UpdatePartnerCommand(dto));
            return result.Match(partner => Ok(partner), errors => Problem(errors));
        }

        // Refused with 409 while employees or active workflow routes still point at the partner —
        // deactivate it via PUT (IsActive = false) instead when that is what is meant.
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "SuperAdmin,IT")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _mediator.Send(new DeletePartnerCommand(id));
            return result.Match(success => Ok(success), errors => Problem(errors));
        }

        // Every partner of a branch, active first, each with its employee and routed-stage counts
        [HttpGet("branch/{branchId:guid}")]
        public async Task<IActionResult> GetAllForBranch(Guid branchId)
        {
            var result = await _mediator.Send(new GetPartnersForBranchQuery(branchId));
            return result.Match(partners => Ok(partners), errors => Problem(errors));
        }

        // Active partners only — for the engineer form and the stage routing picker
        [HttpGet("dropdown/{branchId:guid}")]
        public async Task<IActionResult> GetDropDown(Guid branchId)
        {
            var result = await _mediator.Send(new GetPartnerDropDownQuery(branchId));
            return result.Match(partners => Ok(partners), errors => Problem(errors));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _mediator.Send(new GetPartnerByIdQuery(id));
            return result.Match(partner => Ok(partner), errors => Problem(errors));
        }
    }
}

using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.BusinessDtos.EngineerRequestDto;
using Contracting.Shared.BusinessDtos.FinancialClearanceDto;
using Contracting.Shared.BusinessDtos.LaborAttendanceDto;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using Contracting.Shared.CurrentUser;
using ErrorOr;
using MediatR;
using Microsoft.EntityFrameworkCore;
using MasterStatus = Contracting.Domain.Entities.master.Status;

namespace Contracting.Application.Features.Business.EngineerRequest.Command.AssignRequestToMe
{
    /// <summary>
    /// "Assign to me": the caller takes a request themselves. The client's case is a Team Leader
    /// who sometimes does the work personally instead of delegating it.
    ///
    /// This is deliberately <b>not</b> a new permission. It resolves the caller's own engineer id
    /// and runs the request type's existing reassign, so exactly the same rules apply:
    /// <list type="bullet">
    /// <item>department with a Team Leader → only that lead may take it (or, for transfer / labor /
    ///       financial requests, the current assignee — for whom it is already theirs);</item>
    /// <item>department with no Team Leader → any member may take an <b>unassigned</b> request;</item>
    /// <item>the assignee must belong to the department holding the request — a lead always does.</item>
    /// </list>
    /// One endpoint covers every request type so the unified task list can call it straight from a
    /// row, using the row's <c>requestType</c>.
    /// </summary>
    public record AssignRequestToMeCommand(Guid RequestId, string? RequestType, string? Comments)
        : IRequest<ErrorOr<AssignToMeResponseDto>>;

    public class AssignRequestToMeCommandHandler
        : IRequestHandler<AssignRequestToMeCommand, ErrorOr<AssignToMeResponseDto>>
    {
        private readonly ApplicationDbContext _db;
        private readonly IEngineerRequestService _engineerRequests;
        private readonly ITransferRequestService _transferRequests;
        private readonly ILaborAttendanceService _laborAttendance;
        private readonly IFinancialClearanceService _financialClearances;

        public AssignRequestToMeCommandHandler(
            ApplicationDbContext db,
            IEngineerRequestService engineerRequests,
            ITransferRequestService transferRequests,
            ILaborAttendanceService laborAttendance,
            IFinancialClearanceService financialClearances)
        {
            _db = db;
            _engineerRequests = engineerRequests;
            _transferRequests = transferRequests;
            _laborAttendance = laborAttendance;
            _financialClearances = financialClearances;
        }

        private sealed record Snapshot(Guid? DepartmentId, Guid? AssignedToId, MasterStatus? Status);

        public async Task<ErrorOr<AssignToMeResponseDto>> Handle(
            AssignRequestToMeCommand request, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(CurrentUser.UserId, out var userId))
                return Error.Unauthorized("Auth.Unauthorized", "You are not signed in.");

            var type = NormalizeType(request.RequestType);
            if (type is null)
                return Error.Validation("Request.InvalidRequestType",
                    "requestType must be one of: EngineerRequest, InternalRequest, TransferRequest, LaborAttendance, FinancialClearance.");

            // Admins have no engineer record and so cannot hold a request.
            var engineerId = await _db.Engineers.AsNoTracking()
                .Where(e => e.ApplicationUserId == userId && !e.IsDeleted)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (engineerId is null)
                return Error.Forbidden("Request.NotAnEngineer",
                    "Your account has no engineer profile, so a request cannot be assigned to you.");

            var snapshot = await LoadSnapshotAsync(type, request.RequestId, cancellationToken);
            if (snapshot is null)
                return Error.NotFound("Request.NotFound", "Request not found.");

            // The transfer / labor / financial reassigns skip their permission checks entirely when
            // the request has no department. That is tolerable for a lead picking a named engineer,
            // but "assign to me" would let anyone claim such a request, so it is refused here.
            if (!snapshot.DepartmentId.HasValue)
                return Error.Validation("Request.NoDepartment",
                    "This request is not with any department, so it cannot be taken.");

            if (snapshot.Status.IsTerminal())
                return Error.Validation("Request.Closed",
                    "This request was rejected or cancelled, so it cannot be assigned.");

            if (snapshot.AssignedToId == engineerId)
                return Error.Conflict("Request.AlreadyAssignedToYou",
                    "This request is already assigned to you.");

            var wasReassigned = snapshot.AssignedToId.HasValue && snapshot.AssignedToId.Value != Guid.Empty;

            ErrorOr<Success> outcome = type switch
            {
                "TransferRequest" => Discard(await _transferRequests.ReassignAsync(request.RequestId,
                    new ReassignTransferRequestDto { AssignedToId = engineerId.Value, Comments = request.Comments })),

                "LaborAttendance" => Discard(await _laborAttendance.ReassignAsync(request.RequestId,
                    new ReassignLaborAttendanceDto { AssignedToId = engineerId.Value, Comments = request.Comments })),

                "FinancialClearance" => Discard(await _financialClearances.ReassignAsync(request.RequestId,
                    new ReassignFinancialClearanceDto { AssignedToId = engineerId.Value, Comments = request.Comments })),

                // EngineerRequest and InternalRequest live in the same table and share one reassign.
                _ => Discard(await _engineerRequests.ReassignEngineerRequestAsync(request.RequestId, userId,
                    new ReassignEngineerRequestDto { assignToId = engineerId.Value }))
            };

            if (outcome.IsError)
                return outcome.Errors;

            return new AssignToMeResponseDto
            {
                RequestId     = request.RequestId,
                RequestType   = type,
                AssignedToId  = engineerId.Value,
                WasReassigned = wasReassigned,
                Message       = "The request is now assigned to you."
            };
        }

        private static ErrorOr<Success> Discard<T>(ErrorOr<T> result)
            => result.IsError ? result.Errors : Result.Success;

        private async Task<Snapshot?> LoadSnapshotAsync(string type, Guid id, CancellationToken ct) => type switch
        {
            "TransferRequest" => await _db.TransferRequests.AsNoTracking()
                .Where(r => r.Id == id && !r.IsDeleted)
                .Select(r => new Snapshot(r.DepartmentId, r.AssignedToId, r.Status))
                .FirstOrDefaultAsync(ct),

            "LaborAttendance" => await _db.LaborAttendanceRequests.AsNoTracking()
                .Where(r => r.Id == id && !r.IsDeleted)
                .Select(r => new Snapshot(r.DepartmentId, r.AssignedToId, r.Status))
                .FirstOrDefaultAsync(ct),

            "FinancialClearance" => await _db.FinancialClearances.AsNoTracking()
                .Where(r => r.Id == id && !r.IsDeleted)
                .Select(r => new Snapshot(r.DepartmentId, r.AssignedToId, r.Status))
                .FirstOrDefaultAsync(ct),

            _ => await _db.EngineerRequests.AsNoTracking()
                .Where(r => r.Id == id && !r.IsDeleted)
                .Select(r => new Snapshot(r.DepartmentId, r.assignToId, r.Status))
                .FirstOrDefaultAsync(ct)
        };

        /// <summary>Accepts the feed's <c>requestType</c> values, case- and separator-insensitively. Null means EngineerRequest.</summary>
        private static string? NormalizeType(string? requestType)
        {
            if (string.IsNullOrWhiteSpace(requestType)) return "EngineerRequest";

            var key = new string(requestType.Where(char.IsLetter).ToArray()).ToLowerInvariant();
            return key switch
            {
                "engineerrequest"    => "EngineerRequest",
                "internalrequest"    => "InternalRequest",
                "transferrequest"    => "TransferRequest",
                "laborattendance"    => "LaborAttendance",
                "financialclearance" => "FinancialClearance",
                _ => null
            };
        }
    }
}

using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Inteface;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Common;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.MasterDtos.PartnerDtos;
using ErrorOr;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Infrustructure.Features
{
    /// <inheritdoc cref="IPartnerService"/>
    public class PartnerService : IPartnerService
    {
        private readonly ApplicationDbContext _db;

        public PartnerService(ApplicationDbContext db) => _db = db;

        // ---------------- CREATE ----------------

        public async Task<ErrorOr<GetPartnerDto>> CreateAsync(
            CreatePartnerDto dto, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(dto.nameEn) && string.IsNullOrWhiteSpace(dto.nameAr))
                return Error.Validation("Partner.NameRequired",
                    "A partner needs a name in at least one language.");

            var branchExists = await _db.Branches.AsNoTracking()
                .AnyAsync(b => b.Id == dto.BranchId, cancellationToken);
            if (!branchExists)
                return Error.NotFound("Partner.BranchNotFound", "Branch not found.");

            var code = Normalize(dto.Code);

            var codeError = await EnsureCodeIsFreeAsync(dto.BranchId, code, null, cancellationToken);
            if (codeError is not null) return codeError.Value;

            var partner = new Partner
            {
                BranchId = dto.BranchId,
                nameEn = dto.nameEn?.Trim(),
                nameAr = dto.nameAr?.Trim(),
                Code = code,
                IsActive = true
            };

            await _db.Partners.AddAsync(partner, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            return await GetByIdAsync(partner.Id, cancellationToken);
        }

        // ---------------- UPDATE ----------------

        public async Task<ErrorOr<GetPartnerDto>> UpdateAsync(
            UpdatePartnerDto dto, CancellationToken cancellationToken = default)
        {
            var partner = await _db.Partners.FirstOrDefaultAsync(p => p.Id == dto.Id, cancellationToken);
            if (partner is null)
                return Error.NotFound("Partner.NotFound", "Partner not found.");

            if (string.IsNullOrWhiteSpace(dto.nameEn) && string.IsNullOrWhiteSpace(dto.nameAr))
                return Error.Validation("Partner.NameRequired",
                    "A partner needs a name in at least one language.");

            var code = Normalize(dto.Code);

            var codeError = await EnsureCodeIsFreeAsync(partner.BranchId, code, partner.Id, cancellationToken);
            if (codeError is not null) return codeError.Value;

            partner.nameEn = dto.nameEn?.Trim();
            partner.nameAr = dto.nameAr?.Trim();
            partner.Code = code;
            partner.IsActive = dto.IsActive;

            await _db.SaveChangesAsync(cancellationToken);

            return await GetByIdAsync(partner.Id, cancellationToken);
        }

        // ---------------- DELETE ----------------

        public async Task<ErrorOr<GenericResponse>> DeleteAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var partner = await _db.Partners.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (partner is null)
                return Error.NotFound("Partner.NotFound", "Partner not found.");

            // Deleting a partner that employees still belong to would re-route every request they
            // raise to stage fallbacks, with no sign on any screen that it had happened. Make the
            // admin move the people first, or retire the partner instead.
            var engineerCount = await _db.Engineers.AsNoTracking()
                .CountAsync(e => e.PartnerId == id, cancellationToken);
            if (engineerCount > 0)
                return Error.Conflict("Partner.InUseByEngineers",
                    $"{engineerCount} employee(s) still belong to this partner. Move them to another " +
                    "partner first, or deactivate this one instead of deleting it.");

            var routeCount = await _db.RequestWorkflowStagePartnerRoutes.AsNoTracking()
                .CountAsync(r => r.PartnerId == id, cancellationToken);
            if (routeCount > 0)
                return Error.Conflict("Partner.InUseByWorkflows",
                    $"This partner is used by {routeCount} workflow stage route(s). Remove those " +
                    "routes first, or deactivate the partner instead of deleting it.");

            _db.Partners.Remove(partner);
            await _db.SaveChangesAsync(cancellationToken);

            return GenericResponse.SuccessResult("Partner deleted.");
        }

        // ---------------- READ ----------------

        public async Task<ErrorOr<List<GetPartnerDto>>> GetAllForBranchAsync(
            Guid branchId, CancellationToken cancellationToken = default)
        {
            var branchExists = await _db.Branches.AsNoTracking()
                .AnyAsync(b => b.Id == branchId, cancellationToken);
            if (!branchExists)
                return Error.NotFound("Partner.BranchNotFound", "Branch not found.");

            var partners = await _db.Partners.AsNoTracking()
                .Include(p => p.Branch)
                .Where(p => p.BranchId == branchId)
                .OrderByDescending(p => p.IsActive)
                .ThenBy(p => p.nameEn)
                .ToListAsync(cancellationToken);

            if (partners.Count == 0) return new List<GetPartnerDto>();

            var ids = partners.Select(p => p.Id).ToList();
            var counts = await GetUsageCountsAsync(ids, cancellationToken);

            return partners.Select(p => Map(p, counts)).ToList();
        }

        public async Task<ErrorOr<List<GetDropDownPartnerDto>>> GetDropDownAsync(
            Guid branchId, CancellationToken cancellationToken = default)
            => await _db.Partners.AsNoTracking()
                .Where(p => p.BranchId == branchId && p.IsActive)
                .OrderBy(p => p.nameEn)
                .Select(p => new GetDropDownPartnerDto
                {
                    Id = p.Id,
                    nameEn = p.nameEn,
                    nameAr = p.nameAr,
                    Code = p.Code
                })
                .ToListAsync(cancellationToken);

        public async Task<ErrorOr<GetPartnerDto>> GetByIdAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var partner = await _db.Partners.AsNoTracking()
                .Include(p => p.Branch)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (partner is null)
                return Error.NotFound("Partner.NotFound", "Partner not found.");

            var counts = await GetUsageCountsAsync(new List<Guid> { id }, cancellationToken);
            return Map(partner, counts);
        }

        // ---------------- CROSS-ENTITY VALIDATION ----------------

        public async Task<Error?> ValidateForDepartmentAsync(
            Guid? partnerId, Guid? departmentId, CancellationToken cancellationToken = default)
        {
            if (partnerId is null || partnerId == Guid.Empty) return null;

            var partner = await _db.Partners.AsNoTracking()
                .Where(p => p.Id == partnerId.Value)
                .Select(p => new { p.BranchId, p.IsActive })
                .FirstOrDefaultAsync(cancellationToken);

            if (partner is null)
                return Error.NotFound("Partner.NotFound", "The selected partner does not exist.");

            if (!partner.IsActive)
                return Error.Validation("Partner.Inactive",
                    "The selected partner is no longer active.");

            // With no department there is no branch to check against, so the partner is accepted
            // as-is rather than refused: an engineer may legitimately have no department yet.
            if (departmentId is null || departmentId == Guid.Empty) return null;

            var departmentBranchId = await _db.Departmentes.AsNoTracking()
                .Where(d => d.Id == departmentId.Value)
                .Select(d => (Guid?)d.BranchId)
                .FirstOrDefaultAsync(cancellationToken);

            if (departmentBranchId is null) return null;   // the department check belongs elsewhere

            if (departmentBranchId.Value != partner.BranchId)
                return Error.Validation("Partner.NotInBranch",
                    "That partner is a shareholder in a different branch than the selected department.");

            return null;
        }

        // ---------------- HELPERS ----------------

        private static string? Normalize(string? code)
            => string.IsNullOrWhiteSpace(code) ? null : code.Trim();

        /// <summary>
        /// Codes end up in reports people read, so two partners of one branch must not share one.
        /// Checked here as well as by the filtered unique index, so the admin gets a sentence
        /// rather than a database error.
        /// </summary>
        private async Task<Error?> EnsureCodeIsFreeAsync(
            Guid branchId, string? code, Guid? excludingId, CancellationToken cancellationToken)
        {
            if (code is null) return null;

            var taken = await _db.Partners.AsNoTracking()
                .AnyAsync(p => p.BranchId == branchId
                            && p.Code == code
                            && (excludingId == null || p.Id != excludingId.Value),
                          cancellationToken);

            return taken
                ? Error.Conflict("Partner.CodeTaken",
                    $"Another partner in this branch already uses the code '{code}'.")
                : null;
        }

        /// <summary>
        /// Employee count and the number of live routing rows per partner. Both are warnings the
        /// config screen shows rather than rules — a partner with no employees is legal, it just
        /// means its routes will never fire.
        /// </summary>
        private async Task<Dictionary<Guid, (int Engineers, int Routes)>> GetUsageCountsAsync(
            List<Guid> partnerIds, CancellationToken cancellationToken)
        {
            var engineerCounts = await _db.Engineers.AsNoTracking()
                .Where(e => e.PartnerId.HasValue && partnerIds.Contains(e.PartnerId.Value))
                .GroupBy(e => e.PartnerId!.Value)
                .Select(g => new { PartnerId = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            // Only routes on stages of a workflow that is still active: a route on a retired
            // version is history, and counting it would overstate the impact of a change.
            var routeCounts = await (
                    from route in _db.RequestWorkflowStagePartnerRoutes
                    join stage in _db.RequestWorkflowStages
                        on route.RequestWorkflowStageId equals stage.Id
                    join workflow in _db.RequestWorkflows
                        on stage.RequestWorkflowId equals workflow.Id
                    where partnerIds.Contains(route.PartnerId)
                          && workflow.IsActive
                          && stage.RoutingMode == StageRoutingModes.ByRequesterPartner
                    group route by route.PartnerId into g
                    select new { PartnerId = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            return partnerIds.ToDictionary(
                id => id,
                id => (
                    engineerCounts.FirstOrDefault(c => c.PartnerId == id)?.Count ?? 0,
                    routeCounts.FirstOrDefault(c => c.PartnerId == id)?.Count ?? 0));
        }

        private static GetPartnerDto Map(
            Partner partner, Dictionary<Guid, (int Engineers, int Routes)> counts)
        {
            counts.TryGetValue(partner.Id, out var usage);
            return new GetPartnerDto
            {
                Id = partner.Id,
                BranchId = partner.BranchId,
                BranchNameEn = partner.Branch?.nameEn,
                BranchNameAr = partner.Branch?.nameAr,
                nameEn = partner.nameEn,
                nameAr = partner.nameAr,
                Code = partner.Code,
                IsActive = partner.IsActive,
                EngineerCount = usage.Engineers,
                RoutedStageCount = usage.Routes
            };
        }
    }
}

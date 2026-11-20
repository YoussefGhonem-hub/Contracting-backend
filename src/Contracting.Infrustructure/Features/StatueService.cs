using Contracting.Shared.Resources;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Inteface;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Common;
using MapsterMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Contracting.Shared.Dtos.MasterDtos.StatusDtos;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Shared.Dtos;
using Contracting.Infrustructure.Extensions;

namespace Contracting.Infrustructure.Features
{
    public class StatueService : IStatueService
    {
        private readonly ApplicationDbContext _db;
        private readonly IMapper _mapper;
        private readonly IStringLocalizer<SharedResources> _localizer;

        public StatueService(ApplicationDbContext db, IMapper mapper, IStringLocalizer<SharedResources> localizer)
        {
            _db = db;
            _mapper = mapper;
            _localizer = localizer;
        }

        // ---------------- CREATE ----------------
        public async Task<GetDropDownStatusDto> CreateStatusAsync(CreateStatusDto dto)
        {
            var Status = _mapper.Map<Status>(dto);

            // No kind supplied (older clients): derive the one the old name matching would have
            // produced, so a status created today behaves exactly as it did before Kind existed.
            Status.Kind = StatusKindResolver.ResolveKind(dto.Kind, dto.Code, dto.nameEn, dto.nameAr);

            await _db.Statuses.AddAsync(Status);
            await _db.SaveChangesAsync();

            return _mapper.Map<GetDropDownStatusDto>(Status);
        }

        // ---------------- UPDATE ----------------
        public async Task<GetDropDownStatusDto> UpdateStatusAsync(UpdateStatusDto dto)
        {
            var Status = await _db.Statuses
                .FirstOrDefaultAsync(p => p.Id == dto.Id);

            if (Status is null)
                return null!;

            // Update fields
            Status.nameEn = dto.nameEn;
            Status.nameAr = dto.nameAr;
            Status.Code = dto.Code;
            Status.orderNumber = dto.orderNumber;
            Status.showInDropdown = dto.showInDropdown;
            Status.iconName = dto.iconName;

            // Only overwrite the kind when the caller actually sent one — a client that does not
            // know about this field must not blank it out.
            if (!string.IsNullOrWhiteSpace(dto.Kind))
                Status.Kind = dto.Kind.Trim();

            await _db.SaveChangesAsync();

            return _mapper.Map<GetDropDownStatusDto>(Status);
        }

        // ---------------- DELETE ----------------
        public async Task<GenericResponse> DeleteStatusAsync(Guid StatusId)
        {
            var Status = await _db.Statuses.FindAsync(StatusId);
            if (Status is null)
                return GenericResponse.FailureResult(_localizer[SharedResourcesKeys.StatusNotFound]);

            _db.Statuses.Remove(Status);
            await _db.SaveChangesAsync();
            return GenericResponse.SuccessResult(_localizer[SharedResourcesKeys.StatusDeleteSuccess]);
        }

        // ---------------- GET ALL WITH PAGINATION ----------------
        public async Task<PaginatedList<GetDropDownStatusDto>> GetAllStatusesAsync(BaseFilterDto filter, CancellationToken cancellationToken = default)
        {
            try
            {
                var query = _db.Statuses.AsNoTracking();

                if (string.IsNullOrWhiteSpace(filter.Sort))
                {
                    query = query.OrderBy(s => s.orderNumber);
                }
                else
                {
                    query = query.OrderByDynamic(filter.Sort, filter.Descending);
                }

                var totalCount = await query.CountAsync(cancellationToken);

                if (totalCount == 0)
                {
                    return new PaginatedList<GetDropDownStatusDto>(
                        new List<GetDropDownStatusDto>(),
                        0,
                        filter.PageIndex,
                        filter.PageSize);
                }

                var statuses = await query
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToListAsync(cancellationToken);

                var statusDtos = _mapper.Map<List<GetDropDownStatusDto>>(statuses);

                return new PaginatedList<GetDropDownStatusDto>(
                    statusDtos,
                    totalCount,
                    filter.PageIndex,
                    filter.PageSize);
            }
            catch (Exception)
            {
                return new PaginatedList<GetDropDownStatusDto>(
                    new List<GetDropDownStatusDto>(),
                    0,
                    filter.PageIndex,
                    filter.PageSize);
            }
        }

        // ---------------- DROPDOWN ----------------
        public async Task<List<GetDropDownStatusDto>> GetStatusDropdownAsync()
        {
            var statues = await _db.Statuses
                .AsNoTracking()
                .OrderBy(s => s.orderNumber)
                .ToListAsync();

            return _mapper.Map<List<GetDropDownStatusDto>>(statues);
        }
    }
}
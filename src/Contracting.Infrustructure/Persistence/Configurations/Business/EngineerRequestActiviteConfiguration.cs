using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class EngineerRequestActiviteConfiguration : IEntityTypeConfiguration<EngineerRequestActivite>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestActivite> builder)
        {
            builder.ToTable("EngineerRequestActivites", "business");
            builder.Property(a => a.ActionType).HasMaxLength(2000);
            // Free text: the reason someone returned, rejected or reopened a request.
            builder.Property(a => a.Comments).HasColumnType("nvarchar(max)");
        }
    }
}

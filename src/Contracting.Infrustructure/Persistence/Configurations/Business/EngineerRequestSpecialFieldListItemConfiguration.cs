using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class EngineerRequestSpecialFieldListItemConfiguration : IEntityTypeConfiguration<EngineerRequestSpecialFieldListItem>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestSpecialFieldListItem> builder)
        {
            builder.ToTable("EngineerRequestSpecialFieldListItems", "business");

            builder.HasKey(x => x.Id);

            // A list row's cell can hold a long description, so no length cap.
            builder.Property(x => x.value)
                .HasColumnType("nvarchar(max)");

            builder.HasOne(x => x.EngineerRequest)
                .WithMany(r => r.SpecialFieldListItems)
                .HasForeignKey(x => x.EngineerRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(x => x.DepartmentSpecialField)
                .WithMany()
                .HasForeignKey(x => x.DepartmentSpecialFieldId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}

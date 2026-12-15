using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class EngineerRequestSpecialFieldValueConfiguration : IEntityTypeConfiguration<EngineerRequestSpecialFieldValue>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestSpecialFieldValue> builder)
        {
            builder.ToTable("EngineerRequestSpecialFieldValues", "business");

            builder.HasKey(x => x.Id);

            // A special field can be a long-text field, so this must not be length-capped.
            builder.Property(x => x.value)
                .HasColumnType("nvarchar(max)");

            builder.HasOne(x => x.EngineerRequest)
                .WithMany(r => r.SpecialFieldValues)
                .HasForeignKey(x => x.EngineerRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(x => x.DepartmentSpecialField)
                .WithMany()
                .HasForeignKey(x => x.DepartmentSpecialFieldId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}

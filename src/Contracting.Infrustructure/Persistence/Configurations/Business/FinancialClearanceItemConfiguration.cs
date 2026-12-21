using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class FinancialClearanceItemConfiguration : IEntityTypeConfiguration<FinancialClearanceItem>
    {
        public void Configure(EntityTypeBuilder<FinancialClearanceItem> builder)
        {
            builder.ToTable("FinancialClearanceItems", "business");
            builder.Property(i => i.Code).HasMaxLength(100);
            builder.Property(i => i.ApprovedCode).HasMaxLength(100);
            builder.Property(i => i.ItemName).HasMaxLength(500).IsRequired();
            builder.Property(i => i.Description).HasMaxLength(1000);
            builder.Property(i => i.Value).HasColumnType("decimal(18,2)");

            // Review columns. ApprovedValue mirrors Value's precision exactly, or a cut amount
            // would be silently truncated.
            builder.Property(i => i.ApprovedValue).HasColumnType("decimal(18,2)");
            builder.Property(i => i.ExclusionReason).HasMaxLength(500);
            builder.HasOne(i => i.AdjustedBy)
                   .WithMany()
                   .HasForeignKey(i => i.AdjustedById)
                   .OnDelete(DeleteBehavior.NoAction);

            builder.HasOne(i => i.FinancialClearance)
                   .WithMany(c => c.Items)
                   .HasForeignKey(i => i.FinancialClearanceId)
                   .OnDelete(DeleteBehavior.Cascade);
        }
    }
}

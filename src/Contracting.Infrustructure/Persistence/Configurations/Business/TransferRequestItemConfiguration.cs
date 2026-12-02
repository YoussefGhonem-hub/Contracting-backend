using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class TransferRequestItemConfiguration : IEntityTypeConfiguration<TransferRequestItem>
    {
        public void Configure(EntityTypeBuilder<TransferRequestItem> builder)
        {
            builder.ToTable("TransferRequestItems", "business");
            builder.Property(i => i.ItemCode).HasMaxLength(100);
            builder.Property(i => i.ItemName).HasMaxLength(500);
            builder.Property(i => i.Unit).HasMaxLength(100);
            builder.Property(i => i.Quantity).HasColumnType("decimal(18,4)");
            builder.Property(i => i.ReceivedQuantity).HasColumnType("decimal(18,4)");

            // Review columns. ApprovedQuantity mirrors Quantity's precision exactly, or a cut
            // quantity would be silently truncated.
            builder.Property(i => i.ApprovedQuantity).HasColumnType("decimal(18,4)");
            builder.Property(i => i.ExclusionReason).HasMaxLength(500);
            builder.HasOne(i => i.AdjustedBy)
                   .WithMany()
                   .HasForeignKey(i => i.AdjustedById)
                   .OnDelete(DeleteBehavior.NoAction);
            builder.Property(i => i.Notes).HasMaxLength(1000);
        }
    }
}

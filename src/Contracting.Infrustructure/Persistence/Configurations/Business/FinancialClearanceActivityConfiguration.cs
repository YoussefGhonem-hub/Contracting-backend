using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class FinancialClearanceActivityConfiguration : IEntityTypeConfiguration<FinancialClearanceActivity>
    {
        public void Configure(EntityTypeBuilder<FinancialClearanceActivity> builder)
        {
            builder.ToTable("FinancialClearanceActivities", "business");
            builder.Property(a => a.ActionType).HasMaxLength(100);
            // Free text: the reason someone returned, rejected or reopened a request.
            builder.Property(a => a.Comments).HasColumnType("nvarchar(max)");

            builder.HasOne(a => a.FromStatus)
                   .WithMany()
                   .HasForeignKey(a => a.FromStatusId)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(a => a.ToStatus)
                   .WithMany()
                   .HasForeignKey(a => a.ToStatusId)
                   .OnDelete(DeleteBehavior.Restrict);
        }
    }
}

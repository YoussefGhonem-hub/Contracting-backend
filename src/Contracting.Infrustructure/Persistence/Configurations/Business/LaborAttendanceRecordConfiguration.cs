using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class LaborAttendanceRecordConfiguration : IEntityTypeConfiguration<LaborAttendanceRecord>
    {
        public void Configure(EntityTypeBuilder<LaborAttendanceRecord> builder)
        {
            builder.ToTable("LaborAttendanceRecords", "business");
            builder.Property(r => r.Name).HasMaxLength(300);
            // 100, matching TransferRequestItem.ItemCode and FinancialClearanceItem.Code.
            builder.Property(r => r.ItemCode).HasMaxLength(100);
            builder.Property(r => r.ApprovedItemCode).HasMaxLength(100);
            builder.Property(r => r.JobTitle).HasMaxLength(300);
            builder.Property(r => r.AttendanceStatus).HasConversion<string>();
            builder.Property(r => r.DailyRate).HasColumnType("decimal(18,2)");
            builder.Property(r => r.OvertimeHours).HasColumnType("decimal(18,2)");
            builder.Property(r => r.TotalAmount).HasColumnType("decimal(18,2)");

            // Review columns. ApprovedAmount mirrors TotalAmount's precision exactly, or a cut
            // amount would be silently truncated.
            builder.Property(r => r.ApprovedAmount).HasColumnType("decimal(18,2)");
            builder.Property(r => r.ExclusionReason).HasMaxLength(500);
            builder.HasOne(r => r.AdjustedBy)
                   .WithMany()
                   .HasForeignKey(r => r.AdjustedById)
                   .OnDelete(DeleteBehavior.NoAction);
            builder.Property(r => r.Notes).HasMaxLength(1000);
        }
    }
}

using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class FinancialClearanceConfiguration : IEntityTypeConfiguration<FinancialClearance>
    {
        public void Configure(EntityTypeBuilder<FinancialClearance> builder)
        {
            builder.ToTable("FinancialClearances", "business");
            builder.Property(r => r.ClearanceNumber).HasMaxLength(50);
            builder.Property(r => r.EmployeeName).HasMaxLength(300);
            // Free text, same reasoning as EngineerRequest.Descreption.
            builder.Property(r => r.Notes).HasColumnType("nvarchar(max)");
            builder.Property(r => r.AdvanceAmount).HasColumnType("decimal(18,2)");
            builder.Property(r => r.SpentAmount).HasColumnType("decimal(18,2)");
            builder.Property(r => r.RemainingAmount).HasColumnType("decimal(18,2)");

            builder.HasOne(r => r.Status)
                   .WithMany()
                   .HasForeignKey(r => r.StatusId)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.RequestedBy)
                   .WithMany()
                   .HasForeignKey(r => r.RequestedById)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.AssignedTo)
                   .WithMany()
                   .HasForeignKey(r => r.AssignedToId)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.Department)
                   .WithMany()
                   .HasForeignKey(r => r.DepartmentId)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.Project)
                   .WithMany()
                   .HasForeignKey(r => r.ProjectId)
                   .OnDelete(DeleteBehavior.Restrict);
        }
    }
}

using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class EngineerRequestConfiguration : IEntityTypeConfiguration<EngineerRequest>
    {
        public void Configure(EntityTypeBuilder<EngineerRequest> builder)
        {
            builder.ToTable("EngineerRequests", "business");
            builder.Property(r => r.RequestTitle).HasMaxLength(500);
            builder.Property(r => r.Descreption).HasMaxLength(500);

            // Workflow routing. All Restrict: a workflow version or stage that in-flight requests
            // still point at must not be deletable out from under them — superseded versions are
            // deactivated, never removed. OriginDepartment is a second FK to Department alongside
            // the existing (current) one.
            builder.HasOne(r => r.OriginDepartment).WithMany()
                .HasForeignKey(r => r.OriginDepartmentId).OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.Workflow).WithMany()
                .HasForeignKey(r => r.WorkflowId).OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.CurrentStage).WithMany()
                .HasForeignKey(r => r.CurrentStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}

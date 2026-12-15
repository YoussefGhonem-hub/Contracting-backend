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

            // Free text: people paste whole meeting notes in here, so it is nvarchar(max).
            // It used to be nvarchar(500) while the create validator allowed 10,000 characters —
            // anything in between passed validation and then died in SQL with
            // "String or binary data would be truncated", which the caller saw as a 500.
            // The validators still cap it, so an absurd paste fails with a readable message
            // instead of filling the row. Nothing indexes or sorts on this column.
            builder.Property(r => r.Descreption).HasColumnType("nvarchar(max)");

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

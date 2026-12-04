using Contracting.Domain.Entities.master;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Master
{
    public class RequestWorkflowConfiguration : IEntityTypeConfiguration<RequestWorkflow>
    {
        public void Configure(EntityTypeBuilder<RequestWorkflow> builder)
        {
            builder.ToTable("RequestWorkflows", "master");

            builder.Property(x => x.RequestType).HasMaxLength(50).IsRequired();
            builder.Property(x => x.NameEn).HasMaxLength(200);
            builder.Property(x => x.NameAr).HasMaxLength(200);
            builder.Property(x => x.Version).HasDefaultValue(1);
            builder.Property(x => x.IsActive).HasDefaultValue(true);

            // At most one active version per (branch, request type, department). Filtered so
            // superseded versions and soft-deleted rows do not block creating the next one.
            //
            // DepartmentId is part of the key so a department override and the branch default can
            // both be active at once. SQL Server treats NULLs as equal in a unique index, so the
            // single branch-wide default (DepartmentId IS NULL) is still enforced as before.
            builder.HasIndex(x => new { x.BranchId, x.RequestType, x.DepartmentId })
                .IsUnique()
                .HasFilter("[IsActive] = 1 AND [IsDeleted] = 0");

            builder.HasIndex(x => new { x.BranchId, x.RequestType, x.DepartmentId, x.Version });

            builder.HasOne(x => x.Branch).WithMany()
                .HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);

            // Restrict: a department must not be deletable while a workflow is scoped to it.
            builder.HasOne(x => x.Department).WithMany()
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.Stages).WithOne(s => s.RequestWorkflow)
                .HasForeignKey(s => s.RequestWorkflowId).OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class RequestWorkflowStageConfiguration : IEntityTypeConfiguration<RequestWorkflowStage>
    {
        public void Configure(EntityTypeBuilder<RequestWorkflowStage> builder)
        {
            builder.ToTable("RequestWorkflowStages", "master");

            builder.Property(x => x.NameEn).HasMaxLength(200);
            builder.Property(x => x.NameAr).HasMaxLength(200);

            builder.HasIndex(x => new { x.RequestWorkflowId, x.Sequence })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0");

            // Restrict: a stage's department or status must not be deletable out from under a
            // request that is currently sitting on that stage.
            builder.HasOne(x => x.Department).WithMany()
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Status).WithMany()
                .HasForeignKey(x => x.StatusId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}

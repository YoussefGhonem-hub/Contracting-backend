using Contracting.Domain.Entities.master;
using Contracting.Shared.Constants;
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

            // Defaulted in SQL as well as in the entity so the migration can backfill every
            // pre-existing stage to "Fixed" — i.e. exactly the behaviour it has today.
            builder.Property(x => x.RoutingMode)
                .HasMaxLength(30)
                .IsRequired()
                .HasDefaultValue(StageRoutingModes.Fixed);

            builder.HasMany(x => x.PartnerRoutes).WithOne(r => r.RequestWorkflowStage)
                .HasForeignKey(r => r.RequestWorkflowStageId).OnDelete(DeleteBehavior.Cascade);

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

    public class RequestWorkflowStagePartnerRouteConfiguration
        : IEntityTypeConfiguration<RequestWorkflowStagePartnerRoute>
    {
        public void Configure(EntityTypeBuilder<RequestWorkflowStagePartnerRoute> builder)
        {
            builder.ToTable("RequestWorkflowStagePartnerRoutes", "master");

            // One destination per partner per stage. Two rows for the same partner would make the
            // routing non-deterministic, so the database refuses it rather than trusting the
            // service's own check.
            builder.HasIndex(x => new { x.RequestWorkflowStageId, x.PartnerId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0");

            builder.HasOne(x => x.Partner).WithMany()
                .HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Department).WithMany()
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class PartnerConfiguration : IEntityTypeConfiguration<Partner>
    {
        public void Configure(EntityTypeBuilder<Partner> builder)
        {
            builder.ToTable("Partners", "master");

            builder.Property(x => x.nameEn).HasMaxLength(200);
            builder.Property(x => x.nameAr).HasMaxLength(200);
            builder.Property(x => x.Code).HasMaxLength(30);
            builder.Property(x => x.IsActive).HasDefaultValue(true);

            // Codes are what people type into reports, so they must not collide inside a branch.
            // Filtered on Code IS NOT NULL because the code is optional and NULLs count as equal
            // to each other in a SQL Server unique index.
            builder.HasIndex(x => new { x.BranchId, x.Code })
                .IsUnique()
                .HasFilter("[Code] IS NOT NULL AND [IsDeleted] = 0");

            builder.HasIndex(x => x.BranchId);

            builder.HasOne(x => x.Branch).WithMany()
                .HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}

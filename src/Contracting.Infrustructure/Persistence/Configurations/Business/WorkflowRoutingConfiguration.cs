using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    /// <summary>
    /// The workflow-routing relationships, applied identically to every request type that a stage
    /// workflow can drive. All <see cref="DeleteBehavior.Restrict"/>: a workflow version or stage
    /// that in-flight requests still point at must not be deletable out from under them —
    /// superseded versions are deactivated, never removed. <c>OriginDepartment</c> is a second FK
    /// to Department alongside the existing (current) one.
    ///
    /// EngineerRequest configures its own in EngineerRequestConfiguration; these are the other three.
    /// </summary>
    public class FinancialClearanceWorkflowConfiguration : IEntityTypeConfiguration<FinancialClearance>
    {
        public void Configure(EntityTypeBuilder<FinancialClearance> builder)
        {
            builder.HasOne(r => r.OriginDepartment).WithMany()
                .HasForeignKey(r => r.OriginDepartmentId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.Workflow).WithMany()
                .HasForeignKey(r => r.WorkflowId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.CurrentStage).WithMany()
                .HasForeignKey(r => r.CurrentStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LaborAttendanceRequestWorkflowConfiguration : IEntityTypeConfiguration<LaborAttendanceRequest>
    {
        public void Configure(EntityTypeBuilder<LaborAttendanceRequest> builder)
        {
            builder.HasOne(r => r.OriginDepartment).WithMany()
                .HasForeignKey(r => r.OriginDepartmentId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.Workflow).WithMany()
                .HasForeignKey(r => r.WorkflowId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.CurrentStage).WithMany()
                .HasForeignKey(r => r.CurrentStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class TransferRequestWorkflowConfiguration : IEntityTypeConfiguration<TransferRequest>
    {
        public void Configure(EntityTypeBuilder<TransferRequest> builder)
        {
            // TransferRequest gains a department of its own here — it previously had none and the
            // department was inferred from RequestedBy.Department.
            builder.HasOne(r => r.Department).WithMany()
                .HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.OriginDepartment).WithMany()
                .HasForeignKey(r => r.OriginDepartmentId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.Workflow).WithMany()
                .HasForeignKey(r => r.WorkflowId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(r => r.CurrentStage).WithMany()
                .HasForeignKey(r => r.CurrentStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    // ── Activity tables: the stage a transition moved the request from / to ──

    public class EngineerRequestActiviteStageConfiguration : IEntityTypeConfiguration<EngineerRequestActivite>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestActivite> builder)
        {
            builder.HasOne(a => a.FromStatus).WithMany()
                .HasForeignKey(a => a.FromStatusId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(a => a.FromStage).WithMany()
                .HasForeignKey(a => a.FromStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(a => a.ToStage).WithMany()
                .HasForeignKey(a => a.ToStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class FinancialClearanceActivityStageConfiguration : IEntityTypeConfiguration<FinancialClearanceActivity>
    {
        public void Configure(EntityTypeBuilder<FinancialClearanceActivity> builder)
        {
            builder.HasOne(a => a.FromStage).WithMany()
                .HasForeignKey(a => a.FromStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(a => a.ToStage).WithMany()
                .HasForeignKey(a => a.ToStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LaborAttendanceActivityStageConfiguration : IEntityTypeConfiguration<LaborAttendanceActivity>
    {
        public void Configure(EntityTypeBuilder<LaborAttendanceActivity> builder)
        {
            builder.HasOne(a => a.FromStage).WithMany()
                .HasForeignKey(a => a.FromStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(a => a.ToStage).WithMany()
                .HasForeignKey(a => a.ToStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class TransferRequestActivityStageConfiguration : IEntityTypeConfiguration<TransferRequestActivity>
    {
        public void Configure(EntityTypeBuilder<TransferRequestActivity> builder)
        {
            builder.HasOne(a => a.FromStage).WithMany()
                .HasForeignKey(a => a.FromStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(a => a.ToStage).WithMany()
                .HasForeignKey(a => a.ToStageId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    // ── Line items: who adjusted a quantity during a review stage ──

    public class EngineerRequestSpecialFieldItemReviewConfiguration : IEntityTypeConfiguration<EngineerRequestSpecialFieldItem>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestSpecialFieldItem> builder)
        {
            builder.Property(i => i.ExclusionReason).HasMaxLength(500);
            builder.Property(i => i.SubstitutionReason).HasMaxLength(500);
            builder.Ignore(i => i.EffectiveQuantity);
            builder.Ignore(i => i.EffectiveConstructionItemId);
            builder.HasOne(i => i.AdjustedBy).WithMany()
                .HasForeignKey(i => i.AdjustedById).OnDelete(DeleteBehavior.Restrict);

            // The substitute a review named. Restrict: a catalogue item that some request's review
            // has already settled on must not vanish from under it.
            builder.HasOne(i => i.ApprovedConstructionItem).WithMany()
                .HasForeignKey(i => i.ApprovedConstructionItemId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class EngineerRequestSpecialFieldListItemReviewConfiguration : IEntityTypeConfiguration<EngineerRequestSpecialFieldListItem>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestSpecialFieldListItem> builder)
        {
            builder.Property(i => i.ExclusionReason).HasMaxLength(500);
            builder.Property(i => i.SubstitutionReason).HasMaxLength(500);
            builder.Ignore(i => i.EffectiveQuantity);
            builder.Ignore(i => i.EffectiveValue);
            builder.HasOne(i => i.AdjustedBy).WithMany()
                .HasForeignKey(i => i.AdjustedById).OnDelete(DeleteBehavior.Restrict);
        }
    }
}

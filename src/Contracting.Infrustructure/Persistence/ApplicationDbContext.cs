using Contracting.Domain.Common;
using Contracting.Domain.Entities;
using Contracting.Domain.Entities.business;
using Contracting.Domain.Entities.client;
using Contracting.Domain.Entities.helper;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Extensions;
using Contracting.Shared.CurrentUser;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Reflection;

namespace Contracting.Infrustructure.Persistence;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserBranchAccess> UserBranchAccess => Set<UserBranchAccess>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Department> Departmentes => Set<Department>();
    public DbSet<Engineer> Engineers => Set<Engineer>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<EngineerProject> EngineerProjects => Set<EngineerProject>();
    public DbSet<EngineerProjectFeature> EngineerProjectFeatures => Set<EngineerProjectFeature>();
    public DbSet<EngineerDepartment> EngineerDepartments => Set<EngineerDepartment>();
    public DbSet<SpecialField> SpecialFields => Set<SpecialField>();
    public DbSet<DepartmentSpecialField> DepartmentSpecialFields => Set<DepartmentSpecialField>();
    public DbSet<Priority> Priorities => Set<Priority>();
    public DbSet<RequestTypeDefaultDepartment> RequestTypeDefaultDepartments => Set<RequestTypeDefaultDepartment>();
    public DbSet<RequestWorkflow> RequestWorkflows => Set<RequestWorkflow>();
    public DbSet<RequestWorkflowStage> RequestWorkflowStages => Set<RequestWorkflowStage>();
    public DbSet<RequestWorkflowStagePartnerRoute> RequestWorkflowStagePartnerRoutes => Set<RequestWorkflowStagePartnerRoute>();
    public DbSet<Partner> Partners => Set<Partner>();
    public DbSet<Status> Statuses => Set<Status>();
    public DbSet<EngineerRequest> EngineerRequests => Set<EngineerRequest>();
    public DbSet<EngineerRequestNotes> EngineerRequestNotes => Set<EngineerRequestNotes>();
    public DbSet<EngineerRequestActivite> EngineerRequestActivites => Set<EngineerRequestActivite>();
    public DbSet<EngineerRequestAttachment> EngineerRequestAttachments => Set<EngineerRequestAttachment>();
    public DbSet<EngineerRequestSpecialFieldValue> EngineerRequestSpecialFieldValues => Set<EngineerRequestSpecialFieldValue>();
    public DbSet<EngineerRequestSpecialFieldItem> EngineerRequestSpecialFieldItems => Set<EngineerRequestSpecialFieldItem>();
    public DbSet<EngineerRequestSpecialFieldListItem> EngineerRequestSpecialFieldListItems => Set<EngineerRequestSpecialFieldListItem>();
    public DbSet<PurchaseRequestReceipt> PurchaseRequestReceipts => Set<PurchaseRequestReceipt>();
    public DbSet<EngineerSiteReport> EngineerSiteReports => Set<EngineerSiteReport>();
    public DbSet<EngineerSiteWorkLog> EngineerSiteWorkLogs => Set<EngineerSiteWorkLog>();
    public DbSet<EngineerSiteWorkLogAttachment> EngineerSiteWorkLogAttachments => Set<EngineerSiteWorkLogAttachment>();
    public DbSet<EngineerSiteMaterial> EngineerSiteMaterials => Set<EngineerSiteMaterial>();
    public DbSet<EngineerSiteEquipment> EngineerSiteEquipments => Set<EngineerSiteEquipment>();
    public DbSet<EngineerSiteSurveyQuestion> EngineerSiteSurveyQuestions => Set<EngineerSiteSurveyQuestion>();
    public DbSet<EngineerSiteSurveyQuestionTemplate> EngineerSiteSurveyQuestionTemplates => Set<EngineerSiteSurveyQuestionTemplate>();
    public DbSet<ConstructionItem> ConstructionItems => Set<ConstructionItem>();
    public DbSet<ConstructionItemUnit> ConstructionItemUnits => Set<ConstructionItemUnit>();
    public DbSet<ReportConstructionItemWorker> ReportConstructionItemWorkers => Set<ReportConstructionItemWorker>();
    public DbSet<EngineerSiteReportAttachment> EngineerSiteReportAttachments => Set<EngineerSiteReportAttachment>();
    public DbSet<UserDeviceToken> userDeviceTokens => Set<UserDeviceToken>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<ExceptionLog> ExceptionLogs => Set<ExceptionLog>();
    public DbSet<PasswordResetCode> PasswordResetCodes => Set<PasswordResetCode>();
    public DbSet<UserSignature> UserSignatures => Set<UserSignature>();

    // Client portal
    public DbSet<Contracting.Domain.Entities.client.Client> Clients => Set<Contracting.Domain.Entities.client.Client>();
    public DbSet<ClientProject> ClientProjects => Set<ClientProject>();
    public DbSet<ChatGroup> ChatGroups => Set<ChatGroup>();
    public DbSet<ChatGroupMember> ChatGroupMembers => Set<ChatGroupMember>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatMessageAttachment> ChatMessageAttachments => Set<ChatMessageAttachment>();
    public DbSet<ClientMonthlyReport> ClientMonthlyReports => Set<ClientMonthlyReport>();
    public DbSet<ClientMonthlyReportAttachment> ClientMonthlyReportAttachments => Set<ClientMonthlyReportAttachment>();
    public DbSet<ProjectInvoice> ProjectInvoices => Set<ProjectInvoice>();
    public DbSet<InvoiceAttachment> InvoiceAttachments => Set<InvoiceAttachment>();
    public DbSet<InvoicePayment> InvoicePayments => Set<InvoicePayment>();
    public DbSet<VariationOrder> VariationOrders => Set<VariationOrder>();
    public DbSet<VariationOrderAttachment> VariationOrderAttachments => Set<VariationOrderAttachment>();
    public DbSet<TenderDocument> TenderDocuments => Set<TenderDocument>();
    public DbSet<ProjectSchedule> ProjectSchedules => Set<ProjectSchedule>();
    public DbSet<ProjectDrawing> ProjectDrawings => Set<ProjectDrawing>();
    public DbSet<ThreeDFolder>   ThreeDFolders   => Set<ThreeDFolder>();
    public DbSet<ThreeDImage>    ThreeDImages    => Set<ThreeDImage>();
    public DbSet<TwoDFolder>     TwoDFolders     => Set<TwoDFolder>();
    public DbSet<TwoDImage>      TwoDImages      => Set<TwoDImage>();

    // Transfer Request
    public DbSet<TransferRequest> TransferRequests => Set<TransferRequest>();
    public DbSet<TransferRequestItem> TransferRequestItems => Set<TransferRequestItem>();
    public DbSet<TransferRequestAttachment> TransferRequestAttachments => Set<TransferRequestAttachment>();
    public DbSet<TransferRequestActivity> TransferRequestActivities => Set<TransferRequestActivity>();

    // Financial Clearance
    public DbSet<FinancialClearance> FinancialClearances => Set<FinancialClearance>();
    public DbSet<FinancialClearanceItem> FinancialClearanceItems => Set<FinancialClearanceItem>();
    public DbSet<FinancialClearanceAttachment> FinancialClearanceAttachments => Set<FinancialClearanceAttachment>();
    public DbSet<FinancialClearanceActivity> FinancialClearanceActivities => Set<FinancialClearanceActivity>();

    // Labor Attendance
    public DbSet<LaborAttendanceRequest> LaborAttendanceRequests => Set<LaborAttendanceRequest>();
    public DbSet<LaborAttendanceRecord> LaborAttendanceRecords => Set<LaborAttendanceRecord>();
    public DbSet<LaborAttendanceAttachment> LaborAttendanceAttachments => Set<LaborAttendanceAttachment>();
    public DbSet<LaborAttendanceActivity> LaborAttendanceActivities => Set<LaborAttendanceActivity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Configure Identity tables to use security schema without AspNet prefix
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("UserRoles", "security");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims", "security");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins", "security");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens", "security");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("RoleClaims", "security");

        modelBuilder.Entity<Engineer>()
        .HasOne(e => e.ApplicationUser) 
        .WithMany()
        .HasForeignKey(e => e.ApplicationUserId)
        .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Every branch-scoped record (the four request types) points at its branch. Restrict, so a
        // branch that still owns records cannot be hard-deleted; indexed, because every
        // country-scoped list filters on it.
        foreach (var clrType in modelBuilder.Model.GetEntityTypes()
                     .Select(t => t.ClrType)
                     .Where(t => typeof(IBranchScoped).IsAssignableFrom(t))
                     .ToList())
        {
            modelBuilder.Entity(clrType)
                .HasOne(typeof(Branch))
                .WithMany()
                .HasForeignKey(nameof(IBranchScoped.BranchId))
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity(clrType).HasIndex(nameof(IBranchScoped.BranchId));
        }

        modelBuilder.GetOnlyNotDeletedEntities();
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditing();
        await StampBranchesAsync(cancellationToken);
        return await base.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Fills <see cref="IBranchScoped.BranchId"/> so no create path has to remember it: on a new row
    /// without one, and on a row whose department just moved (it now belongs to wherever it is
    /// held). Source order: the department, the project, the requester's department. Rows that
    /// match none keep a null branch — visible only to all-countries users — rather than a guess.
    /// </summary>
    private async Task StampBranchesAsync(CancellationToken cancellationToken)
    {
        var pending = ChangeTracker.Entries()
            .Where(e => e.Entity is IBranchScoped
                     && (e.State == EntityState.Added || e.State == EntityState.Modified))
            .Where(e =>
            {
                var scoped = (IBranchScoped)e.Entity;
                if (e.State == EntityState.Added) return scoped.BranchId is null;
                var department = e.Property(nameof(IBranchScoped.DepartmentId));
                return scoped.BranchId is null || (department.IsModified && scoped.DepartmentId.HasValue);
            })
            .Select(e => (IBranchScoped)e.Entity)
            .ToList();

        if (pending.Count == 0) return;

        var departmentIds = pending.Where(p => p.DepartmentId.HasValue).Select(p => p.DepartmentId!.Value).ToHashSet();
        var projectIds    = pending.Where(p => p.BranchSourceProjectId.HasValue).Select(p => p.BranchSourceProjectId!.Value).ToHashSet();
        var requesterIds  = pending.Where(p => p.BranchSourceRequesterId.HasValue).Select(p => p.BranchSourceRequesterId!.Value).ToHashSet();

        // IgnoreQueryFilters: a soft-deleted department or project still says which country the
        // record came from.
        var departmentBranch = departmentIds.Count == 0 ? new Dictionary<Guid, Guid>()
            : await Departmentes.IgnoreQueryFilters().AsNoTracking()
                .Where(d => departmentIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.BranchId, cancellationToken);

        var projectBranch = projectIds.Count == 0 ? new Dictionary<Guid, Guid?>()
            : await Projects.IgnoreQueryFilters().AsNoTracking()
                .Where(p => projectIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.BranchId, cancellationToken);

        var requesterBranch = requesterIds.Count == 0 ? new Dictionary<Guid, Guid?>()
            : await Engineers.IgnoreQueryFilters().AsNoTracking()
                .Where(e => requesterIds.Contains(e.Id))
                .Select(e => new { e.Id, BranchId = e.Department != null ? (Guid?)e.Department.BranchId : null })
                .ToDictionaryAsync(e => e.Id, e => e.BranchId, cancellationToken);

        foreach (var record in pending)
        {
            Guid? branchId = null;

            if (record.DepartmentId is { } d && departmentBranch.TryGetValue(d, out var fromDepartment))
                branchId = fromDepartment;
            else if (record.BranchSourceProjectId is { } p && projectBranch.TryGetValue(p, out var fromProject))
                branchId = fromProject;

            if (branchId is null && record.BranchSourceRequesterId is { } r
                && requesterBranch.TryGetValue(r, out var fromRequester))
                branchId = fromRequester;

            if (branchId.HasValue)
                record.BranchId = branchId;
        }
    }

    private void ApplyAuditing()
    {
        var now = Contracting.Shared.Common.DateTimeHelper.Now;
        var userId = CurrentUser.Id;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is not BaseAuditableEntity auditable) continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    auditable.CreatedDate = now;
                    if (auditable.CreatedBy == Guid.Empty && userId.HasValue) auditable.CreatedBy = userId.Value;
                    auditable.IsDeleted = false;
                    break;

                case EntityState.Modified:
                    auditable.ModifiedDate = now;
                    if (userId.HasValue) auditable.ModifiedBy = userId.Value;
                    entry.Property(nameof(BaseAuditableEntity.CreatedDate)).IsModified = false;
                    entry.Property(nameof(BaseAuditableEntity.CreatedBy)).IsModified = false;
                    break;

                case EntityState.Deleted:
                    entry.State = EntityState.Modified;
                    auditable.IsDeleted = true;
                    auditable.DeletedDate = now;
                    if (userId.HasValue) auditable.DeletedBy = userId.Value;
                    break;
            }
        }
    }


}

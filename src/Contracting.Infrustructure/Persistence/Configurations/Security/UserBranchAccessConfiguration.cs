using Contracting.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Security
{
    public class UserBranchAccessConfiguration : IEntityTypeConfiguration<UserBranchAccess>
    {
        public void Configure(EntityTypeBuilder<UserBranchAccess> builder)
        {
            builder.ToTable("UserBranchAccess", "security");
            builder.HasKey(a => new { a.UserId, a.BranchId });

            builder.HasOne(a => a.User)
                   .WithMany(u => u.BranchAccess)
                   .HasForeignKey(a => a.UserId)
                   .OnDelete(DeleteBehavior.Cascade);

            // Restrict: a branch someone is granted cannot be hard-deleted out from under them.
            builder.HasOne(a => a.Branch)
                   .WithMany()
                   .HasForeignKey(a => a.BranchId)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(a => a.BranchId);
        }
    }
}

using Contracting.Domain.Entities.business;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Contracting.Infrustructure.Persistence.Configurations.Business
{
    public class EngineerRequestNotesConfiguration : IEntityTypeConfiguration<EngineerRequestNotes>
    {
        public void Configure(EntityTypeBuilder<EngineerRequestNotes> builder)
        {
            builder.ToTable("EngineerRequestNotes", "business");
            // Free text, same reasoning as EngineerRequest.Descreption: a long pasted note
            // must not come back as a truncation error.
            builder.Property(n => n.note).HasColumnType("nvarchar(max)");
        }
    }
}

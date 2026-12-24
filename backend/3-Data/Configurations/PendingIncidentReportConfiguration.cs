using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Data.Configurations;

public class PendingIncidentReportConfiguration : IEntityTypeConfiguration<PendingIncidentReport>
{
    public void Configure(EntityTypeBuilder<PendingIncidentReport> builder)
    {
        builder.ToTable("PendingIncidentReports");

        // אין אינדקס נוסף: הטבלה כמעט תמיד ריקה, והשליפה היא לפי סדר המפתח
        builder.HasKey(p => p.Id);

        builder.Property(p => p.DtoJson).IsRequired();
    }
}

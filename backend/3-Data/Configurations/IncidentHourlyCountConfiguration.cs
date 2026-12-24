using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Data.Configurations;

public class IncidentHourlyCountConfiguration : IEntityTypeConfiguration<IncidentHourlyCount>
{
    public void Configure(EntityTypeBuilder<IncidentHourlyCount> builder)
    {
        builder.ToTable("IncidentHourlyCounts");
        builder.HasKey(c => new { c.IncidentId, c.HourStart });
        builder.HasOne(c => c.Incident).WithMany().HasForeignKey(c => c.IncidentId).OnDelete(DeleteBehavior.Cascade);
    }
}

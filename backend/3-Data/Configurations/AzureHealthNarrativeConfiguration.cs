using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Data.Configurations;

public class AzureHealthNarrativeConfiguration : IEntityTypeConfiguration<AzureHealthNarrative>
{
    public void Configure(EntityTypeBuilder<AzureHealthNarrative> builder)
    {
        builder.ToTable("AzureHealthNarratives");

        builder.HasKey(n => new { n.Year, n.Month });

        builder.Property(n => n.Narrative);
    }
}

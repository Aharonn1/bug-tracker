using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Data.Configurations;

public class InternetCheckConfiguration : IEntityTypeConfiguration<InternetCheck>
{
    public void Configure(EntityTypeBuilder<InternetCheck> builder)
    {
        builder.ToTable("InternetChecks");
        builder.Property(c => c.TenantId).IsRequired().HasMaxLength(64);
        builder.Property(c => c.Provider).HasMaxLength(200);
        builder.Property(c => c.Verdict).HasMaxLength(200);
        builder.Property(c => c.GatewayStatus).HasMaxLength(20);

        builder.HasIndex(c => new { c.TenantId, c.CheckedAt });
        // זיהוי תקלה אצל ספק
        builder.HasIndex(c => new { c.Provider, c.CheckedAt });
        // המחיקה היומית
        builder.HasIndex(c => c.CheckedAt);
    }
}

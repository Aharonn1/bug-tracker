using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Data.Configurations;

public class ClaudeCodeDigestConfiguration : IEntityTypeConfiguration<ClaudeCodeDigest>
{
    public void Configure(EntityTypeBuilder<ClaudeCodeDigest> builder)
    {
        builder.ToTable("ClaudeCodeDigests");

        builder.HasKey(d => d.WeekSlug);
        builder.Property(d => d.WeekSlug).HasMaxLength(32);
    }
}

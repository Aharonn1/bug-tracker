using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Data.Configurations;

public class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("Invitations");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.TenantId).IsRequired().HasMaxLength(64);
        builder.Property(i => i.Email).IsRequired().HasMaxLength(256);
        builder.Property(i => i.TokenHash).IsRequired().HasMaxLength(128);

        builder.HasIndex(i => i.TokenHash).IsUnique();
        // הזמנה אחת פתוחה לכל אימייל במשרד - הזמנה חוזרת מחליפה את הקודמת
        builder.HasIndex(i => new { i.TenantId, i.Email }).IsUnique().HasFilter("[AcceptedAt] IS NULL");

        builder.HasOne(i => i.InvitedByUser)
            .WithMany()
            .HasForeignKey(i => i.InvitedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

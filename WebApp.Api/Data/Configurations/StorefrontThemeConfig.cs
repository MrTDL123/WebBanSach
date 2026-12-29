using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WebApp.Api.Entities;

namespace WebApp.Api.Data.Configurations
{
    public class StorefrontThemeConfig : IEntityTypeConfiguration<StorefrontTheme>
    {
        public void Configure(EntityTypeBuilder<StorefrontTheme> builder)
        {
            builder.ToTable("StorefrontThemes");

            builder.HasKey(e => e.ThemeId);

            builder.Property(e => e.Name)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(e => e.TokensJson)
                .IsRequired()
                .HasColumnType("nvarchar(max)")
                .HasDefaultValue("{}");

            builder.Property(e => e.IsActive)
                .HasDefaultValue(true);

            builder.Property(e => e.Priority)
                .HasDefaultValue(0);

            builder.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getutcdate())");

            builder.Property(e => e.UpdatedAt)
                .HasDefaultValueSql("(getutcdate())");

            // Truy vấn theme đang áp dụng: lọc IsActive + thời gian, sắp xếp Priority/UpdatedAt
            builder.HasIndex(e => new { e.IsActive, e.Priority, e.UpdatedAt })
                .HasDatabaseName("IX_StorefrontThemes_IsActive_Priority_UpdatedAt");
        }
    }
}

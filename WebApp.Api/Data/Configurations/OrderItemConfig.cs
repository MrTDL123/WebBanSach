using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WebApp.Api.Entities;

namespace WebApp.Api.Data.Configurations
{
    public class OrderItemConfig : IEntityTypeConfiguration<OrderItem>
    {
        public void Configure(EntityTypeBuilder<OrderItem> builder)
        {
            builder.HasKey(e => e.OrderItemId).HasName("PK__OrderIte__57ED068135DE7BF8");

            builder.Property(e => e.UnitPrice).HasColumnType("decimal(18, 2)");

            // Tra cứu item theo đơn hàng và theo sản phẩm
            builder.HasIndex(e => e.OrderId)
                .HasDatabaseName("IX_OrderItems_OrderId");

            builder.HasIndex(e => e.ProductId)
                .HasDatabaseName("IX_OrderItems_ProductId");

            builder.HasOne(d => d.Order).WithMany(p => p.OrderItems)
                .HasForeignKey(d => d.OrderId)
                .HasConstraintName("FK_OrderItems_Orders");

            builder.HasOne(d => d.Product).WithMany(p => p.OrderItems)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderItems_Products");
        }
    }
}

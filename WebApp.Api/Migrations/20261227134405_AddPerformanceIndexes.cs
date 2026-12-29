using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebApp.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // [IDEMPOTENT] Dùng IF EXISTS/IF NOT EXISTS theo sys.indexes để chạy an toàn
            // trên cả DB đã có index (từ InitialCreate) lẫn DB lệch trạng thái.

            // Bỏ 2 index đơn dư thừa (nếu tồn tại) vì đã được composite index cùng prefix phủ
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductReviews_ProductId' AND object_id = OBJECT_ID(N'[dbo].[ProductReviews]'))
    DROP INDEX [IX_ProductReviews_ProductId] ON [dbo].[ProductReviews];
");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_UserId' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    DROP INDEX [IX_Orders_UserId] ON [dbo].[Orders];
");

            // Tạo các index mới nếu chưa tồn tại
            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RefreshTokens_ExpiresAt' AND object_id = OBJECT_ID(N'[dbo].[RefreshTokens]'))
    CREATE NONCLUSTERED INDEX [IX_RefreshTokens_ExpiresAt] ON [dbo].[RefreshTokens] ([ExpiresAt]);
");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Products_IsActive_DiscountPercent_ProductId' AND object_id = OBJECT_ID(N'[dbo].[Products]'))
    CREATE NONCLUSTERED INDEX [IX_Products_IsActive_DiscountPercent_ProductId] ON [dbo].[Products] ([IsActive], [DiscountPercent], [ProductId]);
");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductReviews_ProductId_CreatedAt' AND object_id = OBJECT_ID(N'[dbo].[ProductReviews]'))
    CREATE NONCLUSTERED INDEX [IX_ProductReviews_ProductId_CreatedAt] ON [dbo].[ProductReviews] ([ProductId], [CreatedAt]);
");

            // Lưu ý: kiểm tra bản ghi trùng (ProductId, CustomerId) trong ProductReviews trước khi chạy;
            // migration không tự xóa dữ liệu. Nếu có duplicate, CREATE UNIQUE INDEX bên dưới sẽ fail và cần dọn thủ công.
            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ProductReviews_ProductId_CustomerId' AND object_id = OBJECT_ID(N'[dbo].[ProductReviews]'))
    CREATE UNIQUE NONCLUSTERED INDEX [UX_ProductReviews_ProductId_CustomerId] ON [dbo].[ProductReviews] ([ProductId], [CustomerId]);
");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_Status_OrderDate' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    CREATE NONCLUSTERED INDEX [IX_Orders_Status_OrderDate] ON [dbo].[Orders] ([Status], [OrderDate]);
");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_UserId_OrderDate' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    CREATE NONCLUSTERED INDEX [IX_Orders_UserId_OrderDate] ON [dbo].[Orders] ([UserId], [OrderDate]);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // [IDEMPOTENT] Drop các index mới nếu tồn tại
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_UserId_OrderDate' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    DROP INDEX [IX_Orders_UserId_OrderDate] ON [dbo].[Orders];
");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_Status_OrderDate' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    DROP INDEX [IX_Orders_Status_OrderDate] ON [dbo].[Orders];
");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ProductReviews_ProductId_CustomerId' AND object_id = OBJECT_ID(N'[dbo].[ProductReviews]'))
    DROP INDEX [UX_ProductReviews_ProductId_CustomerId] ON [dbo].[ProductReviews];
");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductReviews_ProductId_CreatedAt' AND object_id = OBJECT_ID(N'[dbo].[ProductReviews]'))
    DROP INDEX [IX_ProductReviews_ProductId_CreatedAt] ON [dbo].[ProductReviews];
");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Products_IsActive_DiscountPercent_ProductId' AND object_id = OBJECT_ID(N'[dbo].[Products]'))
    DROP INDEX [IX_Products_IsActive_DiscountPercent_ProductId] ON [dbo].[Products];
");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RefreshTokens_ExpiresAt' AND object_id = OBJECT_ID(N'[dbo].[RefreshTokens]'))
    DROP INDEX [IX_RefreshTokens_ExpiresAt] ON [dbo].[RefreshTokens];
");

            // Tạo lại 2 index đơn cũ nếu chưa tồn tại (khôi phục trạng thái trước migration)
            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductReviews_ProductId' AND object_id = OBJECT_ID(N'[dbo].[ProductReviews]'))
    CREATE NONCLUSTERED INDEX [IX_ProductReviews_ProductId] ON [dbo].[ProductReviews] ([ProductId]);
");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_UserId' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    CREATE NONCLUSTERED INDEX [IX_Orders_UserId] ON [dbo].[Orders] ([UserId]);
");
        }
    }
}

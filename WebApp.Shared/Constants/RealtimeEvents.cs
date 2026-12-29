namespace WebApp.Shared.Constants
{
    /// <summary>
    /// Tên group & event dùng chung cho SignalR UpdateBroadcastHub.
    /// Không broadcast toàn bộ client cho dữ liệu cá nhân (order status, ...).
    /// </summary>
    public static class RealtimeEvents
    {
        /// <summary>Group công khai: mọi kết nối đều được thêm vào (chỉ nhận dữ liệu công khai như theme, catalog, tồn kho).</summary>
        public const string StorefrontGroup = "storefront";

        /// <summary>Group riêng theo user đã xác thực: user:{userId}.</summary>
        public static string UserGroup(string userId) => $"user:{userId}";

        public const string ReceiveThemeUpdated = "ReceiveThemeUpdated";
        public const string ReceiveCatalogUpdated = "ReceiveCatalogUpdated";
        public const string ReceiveStockUpdated = "ReceiveStockUpdated";
        public const string ReceiveOrderStatusUpdated = "ReceiveOrderStatusUpdated";
    }
}

namespace WebApp.Shared.Constants
{
    /// <summary>
    /// Danh sách role chuẩn của hệ thống, dùng chung giữa API và các ứng dụng Blazor.
    /// </summary>
    public static class AppRoles
    {
        public const string Admin = "Admin";
        public const string ContentManager = "ContentManager";
        public const string Staff = "Staff";
        public const string Customer = "Customer";

        /// <summary>Các role được phép truy cập khu vực quản trị (dùng cho [Authorize(Roles = ...)]).</summary>
        public const string ManagementRoles = "Admin,ContentManager,Staff";
    }
}

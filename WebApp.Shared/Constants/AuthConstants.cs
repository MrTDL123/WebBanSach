namespace WebApp.Shared.Constants
{
    /// <summary>
    /// Hằng số dùng chung cho xác thực Cookie giữa WebApp.Api, WebApp.Admin và WebApp.Customer.
    /// Phải giữ đồng bộ tên scheme / tên cookie / tên Data Protection ở cả 3 ứng dụng.
    /// </summary>
    public static class AuthConstants
    {
        /// <summary>Tên application dùng chung cho Data Protection (bắt buộc trùng ở mọi app để đọc được cookie của nhau).</summary>
        public const string DataProtectionAppName = "SharedCookieWebBanSach";

        /// <summary>Scheme xác thực Cookie dành riêng cho khu vực quản trị (Admin).</summary>
        public const string AdminScheme = "AdminAuth";

        /// <summary>Tên cookie xác thực của khu vực quản trị.</summary>
        public const string AdminCookieName = ".WebBanSach.Admin.Auth";

        /// <summary>Tên cookie xác thực của khu vực khách hàng.</summary>
        public const string CustomerCookieName = ".WebBanSach.Customer.Auth";
    }
}

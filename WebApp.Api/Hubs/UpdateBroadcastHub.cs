using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using WebApp.Shared.Constants;

namespace WebApp.Api.Hubs
{
    // Hub một chiều từ API gửi dữ liệu xuống Client (Storefront)
    public class UpdateBroadcastHub : Hub
    {
        public override async Task OnConnectedAsync()
        {
            // Mọi kết nối (kể cả ẩn danh) chỉ được vào group công khai "storefront"
            await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeEvents.StorefrontGroup);

            // Chỉ thêm vào group riêng user:{userId} khi đã xác thực thật và có định danh user
            if (Context.User?.Identity?.IsAuthenticated == true)
            {
                var userId = Context.User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!string.IsNullOrWhiteSpace(userId))
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeEvents.UserGroup(userId));
                }
            }

            await base.OnConnectedAsync();
        }
    }
}

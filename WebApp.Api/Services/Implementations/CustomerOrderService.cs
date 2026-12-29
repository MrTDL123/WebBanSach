using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WebApp.Api.Data;
using WebApp.Api.Entities;
using WebApp.Api.Hubs;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Constants;
using WebApp.Shared.Dtos.Common;
using WebApp.Shared.Dtos.CustomerDtos.Order;
using WebApp.Shared.Enums;

namespace WebApp.Api.Services.Implementations
{
    public class CustomerOrderService : ICustomerOrderService
    {
        private readonly AppDbContext _context;
        private readonly IHubContext<UpdateBroadcastHub> _hubContext;
        private readonly ILogger<CustomerOrderService> _logger;

        public CustomerOrderService(
            AppDbContext context,
            IHubContext<UpdateBroadcastHub> hubContext,
            ILogger<CustomerOrderService> logger)
        {
            _context = context;
            _hubContext = hubContext;
            _logger = logger;
        }

        // Tồn kho công khai → chỉ group "storefront"; trạng thái đơn → chỉ group riêng user:{userId}
        private async Task BroadcastStockUpdatedAsync()
        {
            try
            {
                await _hubContext.Clients
                    .Group(RealtimeEvents.StorefrontGroup)
                    .SendAsync(RealtimeEvents.ReceiveStockUpdated);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể broadcast {Event}", RealtimeEvents.ReceiveStockUpdated);
            }
        }

        private async Task BroadcastOrderStatusUpdatedAsync(string userId, int orderId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return;
            try
            {
                await _hubContext.Clients
                    .Group(RealtimeEvents.UserGroup(userId))
                    .SendAsync(RealtimeEvents.ReceiveOrderStatusUpdated, orderId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể broadcast {Event} cho user", RealtimeEvents.ReceiveOrderStatusUpdated);
            }
        }

        public async Task<ApiResponse<VoucherApplyResultDto>> ApplyVoucherAsync(ApplyVoucherDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Code))
            {
                return ApiResponse<VoucherApplyResultDto>.FailureResult("Mã giảm giá không được để trống.");
            }

            var cleanCode = dto.Code.Trim().ToUpperInvariant();
            var now = DateTime.UtcNow;

            var coupon = await _context.Coupons
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Code == cleanCode && c.IsActive);

            if (coupon == null || !coupon.IsActive)
            {
                var failure = new VoucherApplyResultDto(false, "Mã giảm giá không tồn tại hoặc đã hết hiệu lực.", 0, dto.CurrentOrderAmount);
                return ApiResponse<VoucherApplyResultDto>.SuccessResult(failure);
            }

            if (now < coupon.StartDate || now > coupon.EndDate)
            {
                var failure = new VoucherApplyResultDto(false, "Mã giảm giá chưa đến ngày áp dụng hoặc đã hết hạn.", 0, dto.CurrentOrderAmount);
                return ApiResponse<VoucherApplyResultDto>.SuccessResult(failure);
            }

            if (coupon.UsageLimit > 0 && coupon.TimesUsed >= coupon.UsageLimit)
            {
                var failure = new VoucherApplyResultDto(false, "Mã giảm giá đã đạt số lượt sử dụng tối đa.", 0, dto.CurrentOrderAmount);
                return ApiResponse<VoucherApplyResultDto>.SuccessResult(failure);
            }

            if (dto.CurrentOrderAmount < coupon.MinOrderAmount)
            {
                var failure = new VoucherApplyResultDto(
                    false,
                    $"Đơn hàng tối thiểu phải từ {coupon.MinOrderAmount:N0}đ để sử dụng mã này.",
                    0,
                    dto.CurrentOrderAmount
                );
                return ApiResponse<VoucherApplyResultDto>.SuccessResult(failure);
            }

            var discount = Math.Min(coupon.DiscountAmount, dto.CurrentOrderAmount);
            var finalAmount = Math.Max(0, dto.CurrentOrderAmount - discount);

            var result = new VoucherApplyResultDto(true, null, discount, finalAmount);
            return ApiResponse<VoucherApplyResultDto>.SuccessResult(result, "Áp dụng mã giảm giá thành công.");
        }

        public async Task<ApiResponse<OrderDto>> CheckoutAsync(string userId, CreateOrderDto dto)
        {
            // 1. Kiểm tra giỏ hàng của User trong DB
            var cart = await _context.Carts
                .Include(c => c.CartItems)
                .FirstOrDefaultAsync(c => c.UserId == userId);

            if (cart == null || !cart.CartItems.Any())
            {
                return ApiResponse<OrderDto>.FailureResult("Giỏ hàng của bạn đang trống, không thể tiến hành đặt hàng.");
            }

            // 2. Xác thực địa chỉ giao hàng
            string shippingAddress;
            string receiverName = dto.ReceiverName?.Trim() ?? string.Empty;
            string receiverPhone = dto.ReceiverPhone?.Trim() ?? string.Empty;

            if (dto.SavedAddressId.HasValue && dto.SavedAddressId.Value > 0)
            {
                var savedAddress = await _context.CustomerAddresses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.AddressId == dto.SavedAddressId.Value && a.UserId == userId);

                // Không fallback im lặng: địa chỉ đã chọn phải tồn tại và thuộc đúng userId
                if (savedAddress == null)
                {
                    return ApiResponse<OrderDto>.FailureResult("Địa chỉ giao hàng đã chọn không hợp lệ.");
                }

                receiverName = string.IsNullOrWhiteSpace(receiverName) ? savedAddress.ReceiverName : receiverName;
                receiverPhone = string.IsNullOrWhiteSpace(receiverPhone) ? savedAddress.ReceiverPhone : receiverPhone;
                shippingAddress = string.Join(", ", new[] { savedAddress.DetailAddress, savedAddress.Ward, savedAddress.District, savedAddress.Province }.Where(s => !string.IsNullOrWhiteSpace(s)));
            }
            else
            {
                shippingAddress = BuildShippingAddress(dto.DetailAddress, dto.Ward, dto.District, dto.Province);
            }

            if (string.IsNullOrWhiteSpace(shippingAddress))
            {
                return ApiResponse<OrderDto>.FailureResult("Địa chỉ giao hàng không hợp lệ.");
            }

            // Sử dụng Transaction để đảm bảo tính toàn vẹn giữa Tạo Order, Trừ Stock, Cập nhật Voucher và Xóa CartItems
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Nạp 1 lần danh sách sản phẩm trong giỏ (không query lại từng dòng)
                var productIds = cart.CartItems.Select(ci => ci.ProductId).Distinct().ToList();
                var products = await _context.Products
                    .AsNoTracking()
                    .Where(p => productIds.Contains(p.ProductId))
                    .ToDictionaryAsync(p => p.ProductId);

                // 3. Kiểm tra sản phẩm, trừ tồn kho nguyên tử và tính tiền SubTotal
                decimal subTotal = 0;
                var orderItemsToCreate = new List<OrderItem>();
                var responseItems = new List<OrderItemDto>();

                
                foreach (var cartItem in cart.CartItems)
                {   
                    // Code cũ của Quỷ Donk 666 query từng product nên t sửa lại load luôn một lần ở phía trên
                    if (!products.TryGetValue(cartItem.ProductId, out var product) || !product.IsActive)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<OrderDto>.FailureResult($"Sản phẩm '{product?.Title ?? cartItem.ProductId.ToString()}' không còn tồn tại hoặc đã ngừng bán.");
                    }

                    // Trừ kho bằng 1 câu UPDATE có điều kiện: chỉ thành công khi còn đủ hàng và đang bán
                    var affectedRows = await _context.Products
                        .Where(p => p.ProductId == cartItem.ProductId && p.IsActive && p.StockQuantity >= cartItem.Quantity)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(
                            p => p.StockQuantity,
                            p => p.StockQuantity - cartItem.Quantity));

                    if (affectedRows != 1)
                    {
                        // Không đủ hàng hoặc sản phẩm vừa thay đổi trạng thái → lấy tồn kho mới nhất để báo rõ
                        await transaction.RollbackAsync();
                        var latestProduct = await _context.Products
                            .AsNoTracking()
                            .FirstOrDefaultAsync(p => p.ProductId == cartItem.ProductId);

                        if (latestProduct == null || !latestProduct.IsActive)
                        {
                            return ApiResponse<OrderDto>.FailureResult($"Sản phẩm '{product.Title}' không còn tồn tại hoặc đã ngừng bán.");
                        }

                        return ApiResponse<OrderDto>.FailureResult($"Sản phẩm '{latestProduct.Title}' chỉ còn lại {latestProduct.StockQuantity} cuốn trong kho, không đủ đáp ứng số lượng bạn đặt ({cartItem.Quantity}).");
                    }

                    // Tính đơn giá sau chiết khấu (nếu có)
                    var unitPrice = product.Price * (1 - product.DiscountPercent / 100m);
                    subTotal += unitPrice * cartItem.Quantity;

                    orderItemsToCreate.Add(new OrderItem
                    {
                        ProductId = product.ProductId,
                        Quantity = cartItem.Quantity,
                        UnitPrice = unitPrice
                    });

                    responseItems.Add(new OrderItemDto(
                        product.ProductId,
                        product.Title,
                        product.MainImageUrl,
                        cartItem.Quantity,
                        unitPrice
                    ));
                }

                // 4. Tính toán phí vận chuyển và mã giảm giá
                decimal shippingFee = subTotal >= 250000 ? 0 : 30000; // Miễn phí vận chuyển cho đơn từ 250k
                decimal discountAmount = 0;

                if (!string.IsNullOrWhiteSpace(dto.CouponCode))
                {
                    // Code cũ của Tiến sử dụng hàm ApplyVoucherAsync nhưng ku em quên rằng trong hàm đó không có Roll Back Transaction nên rất nguy hiểm
                    // Vẫn giữ logic hàm ApplyVoucherAsync nhưng các điều kiện Fail thì Rollback Transaction
                    var couponCode = dto.CouponCode.Trim().ToUpperInvariant();
                    var now = DateTime.UtcNow;
                    var coupon = await _context.Coupons
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c => c.Code == couponCode);

                    if (coupon == null || !coupon.IsActive)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<OrderDto>.FailureResult("Mã giảm giá không tồn tại hoặc đã hết hiệu lực.");
                    }

                    if (now < coupon.StartDate || now > coupon.EndDate)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<OrderDto>.FailureResult("Mã giảm giá chưa đến ngày áp dụng hoặc đã hết hạn.");
                    }

                    if (coupon.UsageLimit > 0 && coupon.TimesUsed >= coupon.UsageLimit)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<OrderDto>.FailureResult("Mã giảm giá đã đạt số lượt sử dụng tối đa.");
                    }

                    if (subTotal < coupon.MinOrderAmount)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<OrderDto>.FailureResult($"Đơn hàng tối thiểu phải từ {coupon.MinOrderAmount:N0}đ để sử dụng mã này.");
                    }

                    // Tăng TimesUsed bằng UPDATE có điều kiện, chống dùng vượt UsageLimit khi nhiều đơn cùng lúc
                    var couponUpdatedRows = await _context.Coupons
                        .Where(c => c.Code == couponCode
                            && (c.UsageLimit == 0 || c.TimesUsed < c.UsageLimit)
                            && c.IsActive
                            && c.StartDate <= now
                            && c.EndDate >= now
                            && subTotal >= c.MinOrderAmount)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(
                            c => c.TimesUsed,
                            c => c.TimesUsed + 1));

                    if (couponUpdatedRows != 1)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<OrderDto>.FailureResult("Mã giảm giá không hợp lệ hoặc đã hết lượt sử dụng.");
                    }

                    discountAmount = Math.Min(coupon.DiscountAmount, subTotal);
                }

                decimal totalAmount = Math.Max(0, subTotal + shippingFee - discountAmount);

                // 5. Sinh mã đơn hàng duy nhất: ORD-yyyyMMdd-XXXX
                var orderCode = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant()}";

                var order = new Order
                {
                    OrderCode = orderCode,
                    UserId = userId,
                    OrderDate = DateTime.UtcNow,
                    Status = (int)OrderStatus.Pending,
                    PaymentMethod = dto.PaymentMethod,
                    IsPaid = false,
                    ReceiverName = receiverName,
                    ReceiverPhone = receiverPhone,
                    ShippingAddress = shippingAddress,
                    SubTotal = subTotal,
                    ShippingFee = shippingFee,
                    DiscountAmount = discountAmount,
                    TotalAmount = totalAmount,
                    Notes = dto.Notes?.Trim(),
                    OrderItems = orderItemsToCreate
                };

                _context.Orders.Add(order);

                // 6. Tự động xóa sạch CartItems của User trong cùng Transaction
                _context.CartItems.RemoveRange(cart.CartItems);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                // Sau khi commit: báo tồn kho cho storefront và trạng thái đơn cho riêng user
                await BroadcastStockUpdatedAsync();
                await BroadcastOrderStatusUpdatedAsync(userId, order.OrderId);

                var orderDto = new OrderDto(
                    order.OrderId,
                    order.OrderCode,
                    order.OrderDate,
                    order.Status,
                    GetOrderStatusText((OrderStatus)order.Status),
                    order.PaymentMethod,
                    GetPaymentMethodText((PaymentMethod)order.PaymentMethod),
                    order.IsPaid,
                    order.ReceiverName,
                    order.ReceiverPhone,
                    order.ShippingAddress,
                    order.SubTotal,
                    order.ShippingFee,
                    order.DiscountAmount,
                    order.TotalAmount,
                    order.Notes,
                    null,
                    null,
                    responseItems
                );

                return ApiResponse<OrderDto>.SuccessResult(orderDto, "Đặt hàng thành công!");
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return ApiResponse<OrderDto>.FailureResult("Quá trình xử lý đặt hàng gặp sự cố. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<List<OrderListItemDto>>> GetMyOrdersAsync(string userId, string? status = null)
        {
            var query = _context.Orders
                .AsNoTracking()
                .Where(o => o.UserId == userId)
                .AsQueryable();

            // Lọc theo trạng thái đơn hàng nếu có truyền vào
            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(status, out int statusInt))
                {
                    query = query.Where(o => o.Status == statusInt);
                }
                else if (Enum.TryParse<OrderStatus>(status, true, out var orderStatus))
                {
                    query = query.Where(o => o.Status == (int)orderStatus);
                }
            }

            // ảnh phụ đầu tiên được chọn theo OrderItemId tăng dần; giới hạn an toàn 100 đơn gần nhất.
            var rows = await query
                .OrderByDescending(o => o.OrderDate)
                .ThenByDescending(o => o.OrderId)
                .Take(100)
                .Select(o => new
                {
                    o.OrderId,
                    o.OrderCode,
                    o.OrderDate,
                    o.Status,
                    o.TotalAmount,
                    o.IsPaid,
                    o.ReceiverName,
                    o.ReceiverPhone,
                    FirstProductTitle = o.OrderItems
                        .OrderBy(oi => oi.OrderItemId)
                        .Select(oi => oi.Product.Title)
                        .FirstOrDefault(),
                    FirstProductImageUrl = o.OrderItems
                        .OrderBy(oi => oi.OrderItemId)
                        .Select(oi => oi.Product.MainImageUrl)
                        .FirstOrDefault(),
                    FirstProductQuantity = o.OrderItems
                        .OrderBy(oi => oi.OrderItemId)
                        .Select(oi => oi.Quantity)
                        .FirstOrDefault(),
                    TotalItemCount = o.OrderItems.Count()
                })
                .ToListAsync();

            var result = rows.Select(o => new OrderListItemDto(
                o.OrderId,
                o.OrderCode,
                o.OrderDate,
                o.Status,
                GetOrderStatusText((OrderStatus)o.Status),
                o.TotalAmount,
                o.IsPaid,
                string.IsNullOrWhiteSpace(o.FirstProductTitle) ? "Sản phẩm" : o.FirstProductTitle,
                o.FirstProductImageUrl,
                o.TotalItemCount == 0 ? 1 : o.FirstProductQuantity,
                Math.Max(0, o.TotalItemCount - 1),
                o.ReceiverName,
                o.ReceiverPhone
            )).ToList();

            return ApiResponse<List<OrderListItemDto>>.SuccessResult(result);
        }

        public async Task<ApiResponse<OrderDto>> GetOrderByIdAsync(string userId, int orderId)
        {
            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems)
                    .ThenInclude(oi => oi.Product)
                .Include(o => o.Shipment!)
                    .ThenInclude(s => s.Provider)
                .FirstOrDefaultAsync(o => o.OrderId == orderId && o.UserId == userId);

            if (order == null)
            {
                return ApiResponse<OrderDto>.FailureResult("Không tìm thấy đơn hàng hoặc đơn hàng không thuộc về bạn.");
            }

            var items = order.OrderItems.Select(oi => new OrderItemDto(
                oi.ProductId,
                oi.Product?.Title ?? "Sản phẩm",
                oi.Product?.MainImageUrl,
                oi.Quantity,
                oi.UnitPrice
            )).ToList();

            var dto = new OrderDto(
                order.OrderId,
                order.OrderCode,
                order.OrderDate,
                order.Status,
                GetOrderStatusText((OrderStatus)order.Status),
                order.PaymentMethod,
                GetPaymentMethodText((PaymentMethod)order.PaymentMethod),
                order.IsPaid,
                order.ReceiverName,
                order.ReceiverPhone,
                order.ShippingAddress,
                order.SubTotal,
                order.ShippingFee,
                order.DiscountAmount,
                order.TotalAmount,
                order.Notes,
                order.Shipment?.TrackingNumber,
                order.Shipment?.Provider?.ProviderName,
                items
            );

            return ApiResponse<OrderDto>.SuccessResult(dto);
        }

        public async Task<ApiResponse<bool>> CancelOrderAsync(string userId, int orderId, string? cancelReason = null)
        {
            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems)
                .FirstOrDefaultAsync(o => o.OrderId == orderId && o.UserId == userId);

            if (order == null)
            {
                return ApiResponse<bool>.FailureResult("Không tìm thấy đơn hàng cần hủy.");
            }

            // Chỉ cho phép hủy khi đơn hàng đang ở trạng thái Pending (Chờ duyệt)
            if (order.Status != (int)OrderStatus.Pending)
            {
                return ApiResponse<bool>.FailureResult("Đơn hàng đã được duyệt hoặc đang trong quá trình đóng gói/giao hàng, không thể tự hủy.");
            }

            var reason = string.IsNullOrWhiteSpace(cancelReason) ? "Khách hàng yêu cầu hủy đơn." : cancelReason.Trim();
            var updatedNotes = string.IsNullOrEmpty(order.Notes) ? $"[Lý do hủy]: {reason}" : $"{order.Notes}\n[Lý do hủy]: {reason}";

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Cập nhật trạng thái: chỉ 1 request thắng khi bấm hủy 2 lần.
                // Điều kiện Status == Pending chống hoàn kho x2 nếu 2 request cùng lúc.
                var statusUpdatedRows = await _context.Orders
                    .Where(o => o.OrderId == orderId
                        && o.UserId == userId
                        && o.Status == (int)OrderStatus.Pending)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(o => o.Status, (int)OrderStatus.Cancelled)
                        .SetProperty(o => o.Notes, updatedNotes));

                if (statusUpdatedRows != 1)
                {
                    await transaction.RollbackAsync();
                    return ApiResponse<bool>.FailureResult("Đơn hàng không còn ở trạng thái chờ duyệt hoặc đã được xử lý trước đó.");
                }

                // Hoàn lại số lượng tồn kho bằng ExecuteUpdateAsync (tránh query lại từng Product trong vòng lặp)
                foreach (var item in order.OrderItems)
                {
                    var restoredRows = await _context.Products
                        .Where(p => p.ProductId == item.ProductId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(
                            p => p.StockQuantity,
                            p => p.StockQuantity + item.Quantity));

                    if (restoredRows != 1)
                    {
                        await transaction.RollbackAsync();
                        return ApiResponse<bool>.FailureResult("Không thể hoàn lại tồn kho. Vui lòng thử lại sau.");
                    }
                }

                await transaction.CommitAsync();

                // Sau khi commit: báo tồn kho cho storefront và trạng thái đơn cho riêng user
                await BroadcastStockUpdatedAsync();
                await BroadcastOrderStatusUpdatedAsync(userId, orderId);

                return ApiResponse<bool>.SuccessResult(true, "Hủy đơn hàng thành công và đã hoàn lại số lượng sản phẩm vào kho.");
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return ApiResponse<bool>.FailureResult("Hủy đơn hàng thất bại. Vui lòng thử lại sau.");
            }
        }

        private static string BuildShippingAddress(string detail, string ward, string district, string province)
        {
            return string.Join(", ", new[] { detail, ward, district, province }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        private static string GetOrderStatusText(OrderStatus status) => status switch
        {
            OrderStatus.Pending => "Chờ duyệt",
            OrderStatus.Processing => "Đang đóng gói",
            OrderStatus.Shipping => "Đang giao hàng",
            OrderStatus.Completed => "Hoàn thành",
            OrderStatus.Cancelled => "Đã hủy",
            OrderStatus.Returned => "Đã trả hàng",
            _ => "Không xác định"
        };

        private static string GetPaymentMethodText(PaymentMethod method) => method switch
        {
            PaymentMethod.COD => "Thanh toán khi nhận hàng (COD)",
            PaymentMethod.VNPAY => "VNPAY QR / Thẻ ngân hàng",
            PaymentMethod.Momo => "Ví điện tử MoMo",
            PaymentMethod.BankTransfer => "Chuyển khoản trực tiếp",
            _ => "Khác"
        };
    }
}

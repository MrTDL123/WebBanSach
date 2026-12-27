using Microsoft.EntityFrameworkCore;
using WebApp.Api.Data;
using WebApp.Api.Entities;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Dtos.Common;
using WebApp.Shared.Dtos.CustomerDtos.Cart;

namespace WebApp.Api.Services.Implementations
{
    public class CustomerCartService : ICustomerCartService
    {
        private readonly AppDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        private const string LoginRequiredMessage = "Vui lòng đăng nhập để sử dụng giỏ hàng.";

        public CustomerCartService(AppDbContext context, ICurrentUserService currentUserService)
        {
            _context = context;
            _currentUserService = currentUserService;
        }

        public async Task<ApiResponse<CartDto>> GetCartAsync()
        {
            var userId = _currentUserService.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                return ApiResponse<CartDto>.FailureResult(LoginRequiredMessage);
            }

            var cart = await _context.Carts
                .AsNoTracking()
                .Include(c => c.CartItems)
                    .ThenInclude(ci => ci.Product)
                .FirstOrDefaultAsync(c => c.UserId == userId);

            if (cart == null)
            {
                return ApiResponse<CartDto>.SuccessResult(new CartDto(new List<CartItemDto>()));
            }

            var items = cart.CartItems
                .Where(ci => ci.Product.IsActive)
                .Select(ci => new CartItemDto(
                    ci.ProductId,
                    ci.Product.Title,
                    ci.Product.MainImageUrl,
                    ci.Product.Price,
                    ci.Product.Price * (1 - ci.Product.DiscountPercent / 100m),
                    ci.Quantity,
                    ci.Product.StockQuantity
                ))
                .ToList();

            return ApiResponse<CartDto>.SuccessResult(new CartDto(items));
        }

        public async Task<ApiResponse<CartDto>> AddToCartAsync(AddToCartDto dto)
        {
            if (dto.Quantity <= 0)
            {
                return ApiResponse<CartDto>.FailureResult("Số lượng sản phẩm không hợp lệ.");
            }

            var userId = _currentUserService.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                return ApiResponse<CartDto>.FailureResult(LoginRequiredMessage);
            }

            // Kiểm tra sản phẩm còn kinh doanh và còn tồn kho trước khi tạo/sửa giỏ
            var product = await _context.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.ProductId == dto.ProductId && p.IsActive);
            if (product == null)
            {
                return ApiResponse<CartDto>.FailureResult("Sách không tồn tại hoặc đã ngừng kinh doanh.");
            }

            if (product.StockQuantity <= 0)
            {
                return ApiResponse<CartDto>.FailureResult($"Sản phẩm \"{product.Title}\" đã hết hàng.");
            }

            var cart = await _context.Carts
                .Include(c => c.CartItems)
                .FirstOrDefaultAsync(c => c.UserId == userId);

            var existingItem = cart?.CartItems.FirstOrDefault(ci => ci.ProductId == dto.ProductId);
            var requestedQuantity = (existingItem?.Quantity ?? 0) + dto.Quantity;
            if (requestedQuantity > product.StockQuantity)
            {
                return ApiResponse<CartDto>.FailureResult(
                    $"Sản phẩm \"{product.Title}\" chỉ còn {product.StockQuantity} sản phẩm trong kho.");
            }

            if (cart == null)
            {
                var newCart = new Cart
                {
                    UserId = userId,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.Carts.Add(newCart);
                try
                {
                    await _context.SaveChangesAsync();
                    cart = newCart;
                }
                catch (DbUpdateException)
                {
                    // Request khác đã tạo giỏ cho cùng UserId
                    // Tách entity lỗi khỏi change tracker rồi nạp lại giỏ hiện có thay vì trả lỗi 500.
                    _context.Entry(newCart).State = EntityState.Detached;
                    cart = await _context.Carts
                        .Include(c => c.CartItems)
                        .FirstOrDefaultAsync(c => c.UserId == userId);
                    if (cart == null)
                    {
                        return ApiResponse<CartDto>.FailureResult("Không thể khởi tạo giỏ hàng. Vui lòng thử lại.");
                    }

                    // Giỏ vừa được request khác tạo có thể đã có sẵn sản phẩm → kiểm tra tồn kho lại
                    existingItem = cart.CartItems.FirstOrDefault(ci => ci.ProductId == dto.ProductId);
                    requestedQuantity = (existingItem?.Quantity ?? 0) + dto.Quantity;
                    if (requestedQuantity > product.StockQuantity)
                    {
                        return ApiResponse<CartDto>.FailureResult(
                            $"Sản phẩm \"{product.Title}\" chỉ còn {product.StockQuantity} sản phẩm trong kho.");
                    }
                }
            }

            if (existingItem != null)
            {
                existingItem.Quantity = requestedQuantity;
            }
            else
            {
                cart.CartItems.Add(new CartItem
                {
                    CartId = cart.CartId,
                    ProductId = dto.ProductId,
                    Quantity = dto.Quantity
                });
            }

            cart.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return await GetCartAsync();
        }

        public async Task<ApiResponse<CartDto>> UpdateCartItemAsync(UpdateCartItemDto dto)
        {
            var userId = _currentUserService.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                return ApiResponse<CartDto>.FailureResult(LoginRequiredMessage);
            }

            var cart = await _context.Carts
                .Include(c => c.CartItems)
                .FirstOrDefaultAsync(c => c.UserId == userId);

            if (cart == null)
            {
                return ApiResponse<CartDto>.FailureResult("Giỏ hàng không tồn tại.");
            }

            var item = cart.CartItems.FirstOrDefault(ci => ci.ProductId == dto.ProductId);
            if (item != null)
            {
                if (dto.Quantity <= 0)
                {
                    _context.CartItems.Remove(item);
                }
                else
                {
                    // Chỉ cho cập nhật nếu sản phẩm còn Active và không vượt tồn kho
                    var product = await _context.Products
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.ProductId == dto.ProductId && p.IsActive);
                    if (product == null)
                    {
                        return ApiResponse<CartDto>.FailureResult("Sách không tồn tại hoặc đã ngừng kinh doanh.");
                    }

                    if (dto.Quantity > product.StockQuantity)
                    {
                        return ApiResponse<CartDto>.FailureResult(
                            $"Sản phẩm \"{product.Title}\" chỉ còn {product.StockQuantity} sản phẩm trong kho.");
                    }

                    item.Quantity = dto.Quantity;
                }
                cart.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
            }

            return await GetCartAsync();
        }

        public async Task<ApiResponse<CartDto>> RemoveCartItemAsync(int productId)
        {
            var userId = _currentUserService.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                return ApiResponse<CartDto>.FailureResult(LoginRequiredMessage);
            }

            var cart = await _context.Carts
                .Include(c => c.CartItems)
                .FirstOrDefaultAsync(c => c.UserId == userId);

            if (cart != null)
            {
                var item = cart.CartItems.FirstOrDefault(ci => ci.ProductId == productId);
                if (item != null)
                {
                    _context.CartItems.Remove(item);
                    cart.UpdatedAt = DateTime.UtcNow;
                    await _context.SaveChangesAsync();
                }
            }

            return await GetCartAsync();
        }

        public async Task<ApiResponse<bool>> ClearCartAsync()
        {
            var userId = _currentUserService.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                return ApiResponse<bool>.FailureResult(LoginRequiredMessage);
            }

            var cart = await _context.Carts
                .Include(c => c.CartItems)
                .FirstOrDefaultAsync(c => c.UserId == userId);

            if (cart != null)
            {
                _context.CartItems.RemoveRange(cart.CartItems);
                cart.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
            }

            return ApiResponse<bool>.SuccessResult(true, "Đã làm trống giỏ hàng.");
        }
    }
}

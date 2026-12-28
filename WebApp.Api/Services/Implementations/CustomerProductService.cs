using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WebApp.Api.Data;
using WebApp.Api.Entities;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Dtos.Common;
using WebApp.Shared.Dtos.CustomerDtos.FreeBook;
using WebApp.Shared.Dtos.CustomerDtos.Product;
using WebApp.Shared.Dtos.CustomerDtos.Review;
using WebApp.Shared.Enums;
using AuthorDto = WebApp.Shared.Dtos.Management.ContentAndMarketing.AuthorDto;
using CategoryDto = WebApp.Shared.Dtos.Management.ContentAndMarketing.CategoryDto;
using CustomerProductFilterDto = WebApp.Shared.Dtos.CustomerDtos.Product.ProductFilterDto;

namespace WebApp.Api.Services.Implementations
{
    public class CustomerProductService : ICustomerProductService
    {
        private readonly AppDbContext _context;

        public CustomerProductService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<ApiResponse<List<CategoryDto>>> GetCategoriesAsync()
        {
            var categories = await _context.Categories
                .AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.CategoryId)
                .Select(c => new CategoryDto(
                    c.CategoryId,
                    c.CategoryName,
                    c.Description,
                    c.Products.Count(p => p.IsActive),
                    c.IsActive
                ))
                .ToListAsync();

            return ApiResponse<List<CategoryDto>>.SuccessResult(categories);
        }

        public async Task<ApiResponse<PagedResult<ProductListItemDto>>> GetProductsAsync(ProductFilterDto filter)
        {
            var query = _context.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var kw = filter.Keyword.Trim();
                query = query.Where(p => EF.Functions.Like(p.Title, $"%{kw}%") ||
                                         (p.Author != null && EF.Functions.Like(p.Author.AuthorName, $"%{kw}%")));
            }

            if (filter.CategoryId.HasValue && filter.CategoryId.Value > 0)
            {
                query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
            }

            if (filter.MinPrice.HasValue)
            {
                query = query.Where(p => (p.Price * (1 - p.DiscountPercent / 100m)) >= filter.MinPrice.Value);
            }

            if (filter.MaxPrice.HasValue)
            {
                query = query.Where(p => (p.Price * (1 - p.DiscountPercent / 100m)) <= filter.MaxPrice.Value);
            }

            // Thêm sắp xếp giảm dần theo id để tránh các sản phẩm có điều kiện trả về y hệt nhau tranh vị trí
            query = filter.SortBy?.ToLowerInvariant() switch
            {
                "price-asc" => query.OrderBy(p => p.Price * (1 - p.DiscountPercent / 100m)).ThenByDescending(p => p.ProductId),
                "price-desc" => query.OrderByDescending(p => p.Price * (1 - p.DiscountPercent / 100m)).ThenByDescending(p => p.ProductId),
                "rating" => query.OrderByDescending(p => p.ProductReviews.Any() ? p.ProductReviews.Average(r => (double)r.Rating) : 5.0).ThenByDescending(p => p.ProductId),
                "discount" => query.OrderByDescending(p => p.DiscountPercent).ThenByDescending(p => p.ProductId),
                _ => query.OrderByDescending(p => p.ProductId)
            };

            var totalCount = await query.CountAsync();
            var page = Math.Max(1, filter.Page);
            // Chặn pageSize bất thường từ client (DoS)
            var pageSize = Math.Clamp(filter.PageSize, 1, 50);

            var items = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new ProductListItemDto(
                    p.ProductId,
                    p.Title,
                    p.Author.AuthorName,
                    p.Category.CategoryName,
                    p.Price,
                    p.DiscountPercent,
                    p.MainImageUrl,
                    p.StockQuantity,
                    p.IsActive,
                    p.ProductReviews.Any() ? p.ProductReviews.Average(r => (double)r.Rating) : 5.0
                ))
                .ToListAsync();

            var result = new PagedResult<ProductListItemDto>(items, totalCount, page, pageSize);
            return ApiResponse<PagedResult<ProductListItemDto>>.SuccessResult(result);
        }

        public async Task<ApiResponse<List<ProductListItemDto>>> GetFeaturedProductsAsync(int count = 8)
        {
            // Giới hạn số lượng sản phẩm featured tối đa 24
            var take = Math.Clamp(count, 1, 24);

            var products = await _context.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderByDescending(p => p.DiscountPercent)
                .ThenByDescending(p => p.ProductId)
                .Take(take)
                .Select(p => new ProductListItemDto(
                    p.ProductId,
                    p.Title,
                    p.Author.AuthorName,
                    p.Category.CategoryName,
                    p.Price,
                    p.DiscountPercent,
                    p.MainImageUrl,
                    p.StockQuantity,
                    p.IsActive,
                    p.ProductReviews.Any() ? p.ProductReviews.Average(r => (double)r.Rating) : 5.0
                ))
                .ToListAsync();

            return ApiResponse<List<ProductListItemDto>>.SuccessResult(products);
        }

        public async Task<ApiResponse<ProductDto>> GetProductByIdAsync(int id)
        {
            // Code cũ Include quá nhiều bảng quan hệ 1-N có thể gây trùng lặp dữ liệu theo cấp số nhân
            var dto = await _context.Products
                .AsNoTracking()
                .Where(p => p.ProductId == id && p.IsActive)
                .Select(p => new ProductDto(
                    p.ProductId,
                    p.Title,
                    p.Description,
                    p.Price,
                    p.DiscountPercent,
                    p.StockQuantity,
                    p.MainImageUrl,
                    p.ProductImages.OrderBy(img => img.ImageId).Select(img => img.ImageUrl).ToList(),
                    p.IsActive,
                    p.CategoryId,
                    p.Category.CategoryName,
                    p.AuthorId,
                    p.Author.AuthorName,
                    p.PublisherId,
                    p.Publisher.PublisherName,
                    p.SupplierName ?? string.Empty,
                    p.ProductReviews.Any() ? p.ProductReviews.Average(r => (double)r.Rating) : 5.0,
                    p.ProductReviews.Count
                ))
                .FirstOrDefaultAsync();

            if (dto == null)
            {
                return ApiResponse<ProductDto>.FailureResult("Không tìm thấy sản phẩm.");
            }

            return ApiResponse<ProductDto>.SuccessResult(dto);
        }

        public async Task<ApiResponse<HomePageDataDto>> GetHomePageDataAsync()
        {
            // 1. Lấy Banners Active
            var banners = await _context.Banners
                .AsNoTracking()
                .Where(b => b.IsActive)
                .OrderBy(b => b.DisplayOrder)
                .ThenBy(b => b.BannerId)
                .Select(b => new BannerDto(
                    b.BannerId,
                    b.Title,
                    b.ImageUrl,
                    b.TargetUrl,
                    b.DisplayOrder
                ))
                .ToListAsync();

            // 2. Lấy Danh mục Active
            var catResponse = await GetCategoriesAsync();
            var categories = catResponse.Data ?? new List<CategoryDto>();

            // 3. Sách Mới Nhất (8 sách)
            var newProducts = await _context.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderByDescending(p => p.ProductId)
                .Take(8)
                .Select(p => new ProductListItemDto(
                    p.ProductId,
                    p.Title,
                    p.Author.AuthorName,
                    p.Category.CategoryName,
                    p.Price,
                    p.DiscountPercent,
                    p.MainImageUrl,
                    p.StockQuantity,
                    p.IsActive,
                    p.ProductReviews.Any() ? p.ProductReviews.Average(r => (double)r.Rating) : 5.0
                ))
                .ToListAsync();

            // 4. Sách Bán Chạy (Dựa trên số lượng mua trong OrderItems hoặc DiscountPercent cao)
            var bestSellerProducts = await _context.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderByDescending(p => p.OrderItems.Sum(oi => (int?)oi.Quantity) ?? 0)
                .ThenByDescending(p => p.DiscountPercent)
                .ThenByDescending(p => p.ProductId)
                .Take(8)
                .Select(p => new ProductListItemDto(
                    p.ProductId,
                    p.Title,
                    p.Author.AuthorName,
                    p.Category.CategoryName,
                    p.Price,
                    p.DiscountPercent,
                    p.MainImageUrl,
                    p.StockQuantity,
                    p.IsActive,
                    p.ProductReviews.Any() ? p.ProductReviews.Average(r => (double)r.Rating) : 5.0
                ))
                .ToListAsync();

            // 5. Tủ sách 0 đồng (FreeBooks)
            var freeBooks = await _context.FreeBooks
                .AsNoTracking()
                .Where(fb => fb.IsActive && fb.AvailableQty > 0)
                .OrderByDescending(fb => fb.FreeBookId)
                .Take(6)
                .Select(fb => new FreeBookDto(
                    fb.FreeBookId,
                    fb.Title,
                    fb.AuthorName,
                    fb.Description,
                    fb.CoverImageUrl,
                    fb.AvailableQty,
                    fb.Condition,
                    fb.Source,
                    fb.IsActive
                ))
                .ToListAsync();

            var homePageData = new HomePageDataDto(
                Banners: banners,
                Categories: categories,
                NewProducts: newProducts,
                BestSellerProducts: bestSellerProducts,
                FreeBooks: freeBooks
            );

            return ApiResponse<HomePageDataDto>.SuccessResult(homePageData);
        }

        public async Task<ApiResponse<List<AuthorDto>>> GetAuthorsAsync()
        {
            var authors = await _context.Authors
                .AsNoTracking()
                .Where(a => a.IsActive && a.Products.Any(p => p.IsActive))
                .OrderBy(a => a.AuthorName)
                .ThenBy(a => a.AuthorId)
                .Select(a => new AuthorDto(
                    a.AuthorId,
                    a.AuthorName,
                    a.Biography,
                    a.Products.Count(p => p.IsActive),
                    a.IsActive
                ))
                .ToListAsync();

            return ApiResponse<List<AuthorDto>>.SuccessResult(authors);
        }

        public async Task<ApiResponse<PagedResult<ProductReviewDto>>> GetProductReviewsAsync(int productId, int page = 1, int pageSize = 10, string? currentUserId = null)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 50);

            var baseQuery = _context.ProductReviews
                .AsNoTracking()
                .Where(r => r.ProductId == productId);

            var totalCount = await baseQuery.CountAsync();
            var reviews = await baseQuery
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.ReviewId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(r => new
                {
                    r.ReviewId,
                    r.CustomerId,
                    ReviewerName = r.Customer.FullName ?? r.Customer.UserName ?? "Khách hàng",
                    ReviewerAvatarUrl = r.Customer.AvatarUrl,
                    r.Rating,
                    r.Comment,
                    r.CreatedAt
                })
                .ToListAsync();

            // Lấy danh sách ID của những user đã mua sản phẩm này trong đơn hàng Completed
            var customerIds = reviews.Select(r => r.CustomerId).Distinct().ToList();
            var verifiedCustomerIds = customerIds.Count == 0
                ? new List<string>()
                : await _context.OrderItems
                    .AsNoTracking()
                    .Where(oi => oi.ProductId == productId &&
                                 oi.Order.Status == (int)OrderStatus.Completed &&
                                 customerIds.Contains(oi.Order.UserId))
                    .Select(oi => oi.Order.UserId)
                    .Distinct()
                    .ToListAsync();

            var verifiedSet = new HashSet<string>(verifiedCustomerIds);

            var items = reviews.Select(r => new ProductReviewDto(
                ReviewId: r.ReviewId,
                UserId: r.CustomerId,
                ReviewerName: MaskCustomerName(r.ReviewerName),
                ReviewerAvatarUrl: r.ReviewerAvatarUrl,
                Rating: r.Rating,
                Comment: r.Comment,
                CreatedAt: r.CreatedAt,
                IsVerifiedPurchase: verifiedSet.Contains(r.CustomerId),
                TotalLikes: 0,
                CurrentUserLiked: false
            )).ToList();

            var result = new PagedResult<ProductReviewDto>(items, totalCount, page, pageSize);
            return ApiResponse<PagedResult<ProductReviewDto>>.SuccessResult(result);
        }

        public async Task<ApiResponse<ProductReviewDto>> CreateProductReviewAsync(string userId, CreateReviewDto dto)
        {
            // 1. Kiểm tra sản phẩm có tồn tại không
            var product = await _context.Products.FirstOrDefaultAsync(p => p.ProductId == dto.ProductId && p.IsActive);
            if (product == null)
            {
                return ApiResponse<ProductReviewDto>.FailureResult("Sản phẩm không tồn tại hoặc đã ngừng kinh doanh.");
            }

            // 2. Kiểm tra tính xác thực của việc mua hàng:
            // Khách hàng phải có đơn hàng (OrderId nếu có cung cấp, hoặc bất kỳ đơn nào) ở trạng thái Completed chứa sản phẩm này
            var orderItemQuery = _context.OrderItems
                .Include(oi => oi.Order)
                .Where(oi => oi.ProductId == dto.ProductId &&
                             oi.Order.UserId == userId &&
                             oi.Order.Status == (int)OrderStatus.Completed);

            if (dto.OrderId > 0)
            {
                orderItemQuery = orderItemQuery.Where(oi => oi.OrderId == dto.OrderId);
            }

            var hasPurchased = await orderItemQuery.AnyAsync();
            if (!hasPurchased)
            {
                return ApiResponse<ProductReviewDto>.FailureResult("Bạn chỉ có thể đánh giá sản phẩm sau khi đã mua và nhận hàng thành công (đơn hàng Completed).");
            }

            // 3. Kiểm tra xem người dùng đã từng đánh giá sản phẩm này chưa
            var alreadyReviewed = await _context.ProductReviews
                .AnyAsync(r => r.ProductId == dto.ProductId && r.CustomerId == userId);

            if (alreadyReviewed)
            {
                return ApiResponse<ProductReviewDto>.FailureResult("Bạn đã đánh giá sản phẩm này rồi. Mỗi khách hàng chỉ được đánh giá một lần cho mỗi sản phẩm.");
            }

            // 4. Lưu đánh giá mới
            var review = new ProductReview
            {
                ProductId = dto.ProductId,
                CustomerId = userId,
                Rating = Math.Clamp(dto.Rating, 1, 5),
                Comment = dto.Comment?.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            _context.ProductReviews.Add(review);
            await _context.SaveChangesAsync();

            var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);

            var reviewDto = new ProductReviewDto(
                ReviewId: review.ReviewId,
                UserId: userId,
                ReviewerName: MaskCustomerName(user?.FullName ?? user?.UserName ?? "Khách hàng"),
                ReviewerAvatarUrl: user?.AvatarUrl,
                Rating: review.Rating,
                Comment: review.Comment,
                CreatedAt: review.CreatedAt,
                IsVerifiedPurchase: true,
                TotalLikes: 0,
                CurrentUserLiked: false
            );

            return ApiResponse<ProductReviewDto>.SuccessResult(reviewDto, "Gửi nhận xét và đánh giá thành công!");
        }

        private static string MaskCustomerName(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "Khách hàng";
            var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length <= 1) return fullName;

            // Ví dụ: "Nguyễn Văn A" -> "Nguyễn V. A."
            if (parts.Length == 2)
            {
                return $"{parts[0]} {parts[1][0]}.";
            }

            return $"{parts[0]} {string.Join(" ", parts.Skip(1).Select(p => p[0] + "."))}";
        }
    }
}

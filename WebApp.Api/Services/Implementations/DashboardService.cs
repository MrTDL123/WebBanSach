using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WebApp.Api.Data;
using WebApp.Api.Entities;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Dtos.Common;
using WebApp.Shared.Dtos.CustomerDtos.Order;
using WebApp.Shared.Dtos.Management.Common;
using WebApp.Shared.Enums;

namespace WebApp.Api.Services.Implementations
{
    public class DashboardService : IDashboardService
    {
        private readonly AppDbContext _context;
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<Role> _roleManager;
        public DashboardService(
            AppDbContext context, 
            UserManager<User> userManager,
            RoleManager<Role> roleManager
        )
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        public async Task<ApiResponse<DashboardStatsDto>> GetDashboardStatsAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var firstDayThisMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var firstDayLastMonth = firstDayThisMonth.AddMonths(-1);
                var sixMonthsAgo = firstDayThisMonth.AddMonths(-5);

                // 1. TÀI CHÍNH & DOANH THU
                // Gom toàn bộ Count/Sum trên Orders vào 1 truy vấn duy nhất
                var ordersAgg = await _context.Orders
                    .AsNoTracking()
                    .GroupBy(_ => 1)
                    .Select(g => new
                    {
                        TotalRevenue = g.Sum(o => o.Status == (int)OrderStatus.Completed ? o.TotalAmount : 0m),
                        RevenueThisMonth = g.Sum(o =>
                            o.Status == (int)OrderStatus.Completed && o.OrderDate >= firstDayThisMonth ? o.TotalAmount : 0m),
                        RevenueLastMonth = g.Sum(o =>
                            o.Status == (int)OrderStatus.Completed && o.OrderDate >= firstDayLastMonth && o.OrderDate < firstDayThisMonth
                                ? o.TotalAmount : 0m),
                        CompletedOrders = g.Sum(o => o.Status == (int)OrderStatus.Completed ? 1 : 0),
                        TotalOrders = g.Count(),
                        PendingOrders = g.Sum(o => o.Status == (int)OrderStatus.Pending ? 1 : 0),
                        ProcessingOrders = g.Sum(o => o.Status == (int)OrderStatus.Processing ? 1 : 0),
                        ShippingOrders = g.Sum(o => o.Status == (int)OrderStatus.Shipping ? 1 : 0),
                        CancelledOrders = g.Sum(o => o.Status == (int)OrderStatus.Cancelled ? 1 : 0),
                        ReturnedOrders = g.Sum(o => o.Status == (int)OrderStatus.Returned ? 1 : 0)
                    })
                    .FirstOrDefaultAsync();

                var totalRevenue = ordersAgg?.TotalRevenue ?? 0m;
                var revenueThisMonth = ordersAgg?.RevenueThisMonth ?? 0m;
                var revenueLastMonth = ordersAgg?.RevenueLastMonth ?? 0m;

                // Tính % Tăng trưởng doanh thu so với tháng trước
                decimal revenueGrowthPercent = 0m;
                if (revenueLastMonth > 0)
                {
                    revenueGrowthPercent = Math.Round(((revenueThisMonth - revenueLastMonth) / revenueLastMonth) * 100, 1);
                }
                else if (revenueThisMonth > 0)
                {
                    revenueGrowthPercent = 100m;
                }
                var completedOrdersCount = ordersAgg?.CompletedOrders ?? 0;
                decimal averageOrderValue = completedOrdersCount > 0 ? Math.Round(totalRevenue / completedOrdersCount, 0) : 0m;

                var totalOrders = ordersAgg?.TotalOrders ?? 0;
                var pendingOrders = ordersAgg?.PendingOrders ?? 0;
                var processingOrders = ordersAgg?.ProcessingOrders ?? 0;
                var shippingOrders = ordersAgg?.ShippingOrders ?? 0;
                var cancelledOrders = ordersAgg?.CancelledOrders ?? 0;
                var returnedOrders = ordersAgg?.ReturnedOrders ?? 0;
                double orderSuccessRate = totalOrders > 0
                    ? Math.Round(((double)completedOrdersCount / totalOrders) * 100, 1)
                    : 0.0;

                // 2. KHO BÃI & SẢN PHẨM
                // 1 truy vấn load toàn bộ các dữ liệu cần thiết
                var productsAgg = await _context.Products
                    .AsNoTracking()
                    .GroupBy(_ => 1)
                    .Select(g => new
                    {
                        TotalProducts = g.Count(),
                        TotalStockQuantity = g.Sum(p => p.StockQuantity),
                        TotalInventoryValue = g.Sum(p => p.Price * p.StockQuantity),
                        HealthyStockCount = g.Sum(p => p.StockQuantity > 5 ? 1 : 0),
                        LowStockCount = g.Sum(p => p.StockQuantity >= 1 && p.StockQuantity <= 5 ? 1 : 0),
                        OutOfStockCount = g.Sum(p => p.StockQuantity == 0 ? 1 : 0)
                    })
                    .FirstOrDefaultAsync();

                var totalProducts = productsAgg?.TotalProducts ?? 0;
                var totalStockQuantity = productsAgg?.TotalStockQuantity ?? 0;
                var totalInventoryValue = productsAgg?.TotalInventoryValue ?? 0m;
                var healthyStockCount = productsAgg?.HealthyStockCount ?? 0;
                var lowStockCount = productsAgg?.LowStockCount ?? 0;
                var outOfStockCount = productsAgg?.OutOfStockCount ?? 0;

                // 3. KHÁCH HÀNG & PHÂN KHÚC
                var customerUserIds = from ur in _context.UserRoles.AsNoTracking()
                                      join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                      where r.Name == "Customer"
                                      select ur.UserId;

                var customersQuery = _userManager.Users
                    .AsNoTracking()
                    .Where(u => customerUserIds.Contains(u.Id));
                var totalCustomers = await customersQuery.CountAsync();

                var newCustomersThisMonth = await customersQuery.CountAsync(u => u.CreatedAt >= firstDayThisMonth);

                // Thống kê khách đã mua hàng vs chưa mua hàng
                var customerOrderCounts = await _context.Orders
                    .AsNoTracking()
                    .Where(c => customerUserIds.Contains(c.UserId))
                    .GroupBy(o => o.UserId)
                    .Select(g => new { UserId = g.Key, Count = g.Count() })
                    .ToListAsync();
                int customersWithOrders = customerOrderCounts.Count;
                int customersWithoutOrders = Math.Max(0, totalCustomers - customersWithOrders);
                int repeatCustomers = customerOrderCounts.Count(c => c.Count >= 2);
                double repeatCustomerRate = customersWithOrders > 0
                    ? Math.Round(((double)repeatCustomers / customersWithOrders) * 100, 1)
                    : 0.0;

                // 4. BIỂU ĐỒ 1: DOANH THU 6 THÁNG GẦN NHẤT
                var ordersLast6Months = await _context.Orders
                    .AsNoTracking()
                    .Where(o => o.Status == (int)OrderStatus.Completed && o.OrderDate >= sixMonthsAgo)
                    .Select(o => new { o.OrderDate, o.TotalAmount })
                    .ToListAsync();
                var monthlyRevenues = new List<MonthlyRevenueDto>();
                for (int i = 5; i >= 0; i--)
                {
                    var targetMonth = now.AddMonths(-i);
                    var label = $"T{targetMonth.Month}/{targetMonth.Year}";
                    var monthOrders = ordersLast6Months
                        .Where(o => o.OrderDate.Month == targetMonth.Month && o.OrderDate.Year == targetMonth.Year)
                        .ToList();
                    monthlyRevenues.Add(new MonthlyRevenueDto(
                        label,
                        monthOrders.Sum(x => x.TotalAmount),
                        monthOrders.Count
                    ));
                }

                // 5. BIỂU ĐỒ 2: DOANH THU THEO THỂ LOẠI SÁCH
                var categoryRaw = await _context.OrderItems
                    .AsNoTracking()
                    .Where(oi => oi.Order.Status == (int)OrderStatus.Completed)
                    .GroupBy(oi => oi.Product.Category.CategoryName)
                    .Select(g => new
                    {
                        CategoryName = g.Key ?? "Chưa phân loại",
                        TotalRevenue = g.Sum(x => x.UnitPrice * x.Quantity),
                        TotalSold = g.Sum(x => x.Quantity)
                    })
                    .OrderByDescending(x => x.TotalRevenue)
                    .Take(5)
                    .ToListAsync();
                var categoryRevenues = categoryRaw
                    .Select(x => new CategoryRevenueDto(x.CategoryName, x.TotalRevenue, x.TotalSold))
                    .ToList();

                // 6. THỐNG KÊ MÔ HÌNH SÁCH
                int freeBooksCount = await _context.FreeBooks.AsNoTracking().CountAsync();
                int donationBooksCount = await _context.BookDonations.AsNoTracking().CountAsync();
                var bookDistribution = new BookModelDistributionDto(
                    CommercialBookCount: totalProducts,
                    FreeBookCount: freeBooksCount,
                    DonationBookCount: donationBooksCount
                );

                var statsDto = new DashboardStatsDto(
                    TotalRevenue: totalRevenue,
                    RevenueThisMonth: revenueThisMonth,
                    RevenueGrowthPercent: revenueGrowthPercent,
                    AverageOrderValue: averageOrderValue,
                    TotalOrders: totalOrders,
                    OrderSuccessRate: orderSuccessRate,
                    PendingOrders: pendingOrders,
                    ProcessingOrders: processingOrders,
                    ShippingOrders: shippingOrders,
                    CompletedOrders: completedOrdersCount,
                    CancelledOrders: cancelledOrders,
                    ReturnedOrders: returnedOrders,
                    TotalProducts: totalProducts,
                    TotalStockQuantity: totalStockQuantity,
                    TotalInventoryValue: totalInventoryValue,
                    HealthyStockCount: healthyStockCount,
                    LowStockCount: lowStockCount,
                    OutOfStockCount: outOfStockCount,
                    TotalCustomers: totalCustomers,
                    NewCustomersThisMonth: newCustomersThisMonth,
                    RepeatCustomerRate: repeatCustomerRate,
                    CustomersWithOrders: customersWithOrders,
                    CustomersWithoutOrders: customersWithoutOrders,
                    MonthlyRevenues: monthlyRevenues,
                    CategoryRevenues: categoryRevenues,
                    BookDistribution: bookDistribution
                );

                return ApiResponse<DashboardStatsDto>.SuccessResult(statsDto, "Lấy dữ liệu phân tích BI thành công.");
            }
            catch (Exception)
            {
                return ApiResponse<DashboardStatsDto>.FailureResult("Lỗi khi tổng hợp báo cáo.");
            }
        }
    }
}

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WebApp.Api.Data;
using WebApp.Api.Entities;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Constants;
using WebApp.Shared.Dtos.Common;
using WebApp.Shared.Dtos.Management.Admin;

namespace WebApp.Api.Services.Implementations
{
    public class AdminService : IAdminService
    {
        // Chỉ cho phép gán các role quản trị đã định nghĩa, không cho phép tạo role tùy ý
        private static readonly string[] AllowedStaffRoles = [AppRoles.Admin, AppRoles.ContentManager, AppRoles.Staff];

        private readonly UserManager<User> _userManager;
        private readonly RoleManager<Role> _roleManager;
        private readonly AppDbContext _context;

        public AdminService(
            UserManager<User> userManager,
            RoleManager<Role> roleManager,
            AppDbContext context,
            ILogger<AdminService> logger)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _context = context;
        }

        private static string? NormalizeStaffRole(string? role)
        {
            if (string.IsNullOrWhiteSpace(role)) return null;
            var trimmed = role.Trim();
            return AllowedStaffRoles.FirstOrDefault(r => string.Equals(r, trimmed, StringComparison.OrdinalIgnoreCase));
        }

        // Thu hồi toàn bộ RefreshToken còn hiệu lực của user (dùng ExecuteUpdate để tránh nạp entity)
        private async Task RevokeActiveRefreshTokensAsync(string userId)
        {
            var now = DateTime.UtcNow;
            await _context.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAt, now));
        }

        public async Task<ApiResponse<PagedResultDto<UserListItemDto>>> GetCustomersPagedAsync(UserFilterDto filter)
        {
            try
            {
                /*
                    Cách viết Method Syntax Linq ngắn gọn nhưng khó hiểu, 
                        join 2 bảng UserRoles và Roles để lấy danh sách UserId 
                        của các user có role là "Customer"
                 */
                //var customerUserIds = _context.UserRoles
                //    .Where(ur => _roleManager.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Customer"))
                //    .Select(ur => ur.UserId);

                /* 
                    Cách viết QuerySyntax Linq tường minh dễ hiểu join 2 bảng 
                        UserRoles (có sẵn trong AppDbContext) và bảng Roles để lấy danh sách UserId của các user có role là "Customer"
                */
                var customerUserIds = from ur in _context.UserRoles
                                      join r in _roleManager.Roles on ur.RoleId equals r.Id
                                      where r.Name == "Customer"
                                      select ur.UserId;

                var query = _userManager.Users
                    .AsNoTracking()
                    .Where(u => customerUserIds.Contains(u.Id));

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var term = filter.SearchTerm.Trim().ToLower();
                    query = query.Where(u => (u.UserName != null && u.UserName.ToLower().Contains(term)) ||
                                             (u.Email != null && u.Email.ToLower().Contains(term)) ||
                                             (u.FullName != null && u.FullName.ToLower().Contains(term)) ||
                                             (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
                }

                if (filter.IsActive.HasValue)
                {
                    query = query.Where(u => u.IsActive == filter.IsActive.Value);
                }

                // Chặn tham số phân trang bất thường từ client
                var pageIndex = Math.Max(1, filter.PageIndex);
                var pageSize = Math.Clamp(filter.PageSize, 1, 100);

                var totalCount = await query.CountAsync();

                // Phân trang lấy danh sách user trước
                var items = await query
                    .OrderByDescending(u => u.CreatedAt)
                    .ThenByDescending(u => u.Id)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .Select(u => new UserListItemDto
                    {
                        UserId = u.Id,
                        FullName = u.FullName ?? string.Empty,
                        Email = u.Email ?? string.Empty,
                        PhoneNumber = u.PhoneNumber ?? "",
                        IsActive = u.IsActive,
                        CreatedAt = u.CreatedAt
                    })
                    .ToListAsync();

                // Code cũ của TIẾN NGU tìm toàn bộ Orders thay vì chỉ lấy orders của khách hàng trong phân trang đang load
                // Chỉ cần đếm đơn hàng cho các user trong trang hiện tại 
                var pageUserIds = items.Select(i => i.UserId).ToList();
                if (pageUserIds.Count > 0)
                {
                    var ordersByUser = await _context.Orders
                        .AsNoTracking()
                        .Where(o => pageUserIds.Contains(o.UserId))
                        .GroupBy(o => o.UserId)
                        .Select(g => new { UserId = g.Key, TotalOrders = g.Count() })
                        .ToDictionaryAsync(x => x.UserId, x => x.TotalOrders);

                    foreach (var item in items)
                    {
                        item.TotalOrders = ordersByUser.TryGetValue(item.UserId, out var totalOrders) ? totalOrders : 0;
                    }
                }

                var result = new PagedResultDto<UserListItemDto>
                {
                    Items = items,
                    TotalCount = totalCount,
                    PageIndex = pageIndex,
                    PageSize = pageSize
                };

                return ApiResponse<PagedResultDto<UserListItemDto>>.SuccessResult(result);
            }
            catch (Exception)
            {
                return ApiResponse<PagedResultDto<UserListItemDto>>.FailureResult("Lỗi lấy danh sách khách hàng. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<List<UserListItemDto>>> GetAllStaffAsync()
        {
            try
            {
                var staffUserIds = await (from ur in _context.UserRoles.AsNoTracking()
                                          join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                          where r.Name != "Customer" && r.Name != "Admin"
                                          select ur.UserId)
                                          .Distinct()
                                          .ToListAsync();

                var staffUsers = await _userManager.Users
                    .AsNoTracking()
                    .Where(u => staffUserIds.Contains(u.Id))
                    .OrderByDescending(u => u.CreatedAt)
                    .ToListAsync();

                // Lấy toàn bộ cặp (UserId, RoleName) bằng 1 truy vấn duy nhất thay vì GetRolesAsync trong vòng lặp
                var staffRolePairs = await (from ur in _context.UserRoles.AsNoTracking()
                                            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                            where staffUserIds.Contains(ur.UserId)
                                            select new { ur.UserId, RoleName = r.Name })
                                            .ToListAsync();

                var rolesByUser = staffRolePairs
                    .GroupBy(x => x.UserId)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(x => x.RoleName)
                              .Where(name => !string.IsNullOrEmpty(name))
                              .Select(name => name!)
                              .ToList());

                // Ở code cũ Tiến sử dụng vòng lặp foreach và lấy userManager truy vấn database roles của user đang xét
                // rolesByUser là dictionary lấy userId làm Key và Value là danh sách Roles, tránh gọi database liên tục
                var staffList = staffUsers.Select(user => new UserListItemDto
                {
                    UserId = user.Id,
                    FullName = user.FullName ?? string.Empty,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber ?? "",
                    AvatarUrl = user.AvatarUrl ?? string.Empty,
                    IsActive = user.IsActive,
                    CreatedAt = user.CreatedAt,
                    Roles = rolesByUser.TryGetValue(user.Id, out var roles) ? roles : new List<string>()
                }).ToList();

                return ApiResponse<List<UserListItemDto>>.SuccessResult(staffList);
            }
            catch (Exception)
            {
                return ApiResponse<List<UserListItemDto>>.FailureResult("Lỗi lấy danh sách nhân viên. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<bool>> CreateStaffAsync(CreateEmployeeDto dto)
        {
            try
            {
                // Chỉ chấp nhận role quản trị hợp lệ, không tự tạo role mới từ dữ liệu client
                var role = NormalizeStaffRole(dto.Role);
                if (role == null)
                {
                    return ApiResponse<bool>.FailureResult("Vai trò không hợp lệ.");
                }

                if (!await _roleManager.RoleExistsAsync(role))
                {
                    return ApiResponse<bool>.FailureResult("Vai trò không hợp lệ.");
                }

                var existingUser = await _userManager.FindByEmailAsync(dto.Email!);
                if (existingUser != null)
                {
                    return ApiResponse<bool>.FailureResult("Email này đã được sử dụng trong hệ thống.");
                }

                var user = User.CreateCustomer(dto.Email!, dto.FullName!, dto.PhoneNumber);

                var createResult = await _userManager.CreateAsync(user, dto.Password!);
                if (!createResult.Succeeded)
                {
                    var errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
                    return ApiResponse<bool>.FailureResult($"Không thể tạo tài khoản: {errors}");
                }

                var addRoleResult = await _userManager.AddToRoleAsync(user, role);
                if (!addRoleResult.Succeeded)
                {
                    return ApiResponse<bool>.FailureResult("Không thể gán vai trò cho nhân viên.");
                }

                return ApiResponse<bool>.SuccessResult(true, "Tạo nhân viên thành công.");
            }
            catch (Exception)
            {
                return ApiResponse<bool>.FailureResult("Lỗi khi tạo nhân viên. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<bool>> UpdateStaffRoleAsync(UpdateEmployeeDto dto)
        {
            try
            {
                // Chỉ chấp nhận role quản trị hợp lệ; kiểm tra trước khi gỡ role cũ
                var role = NormalizeStaffRole(dto.Role);
                if (role == null)
                {
                    return ApiResponse<bool>.FailureResult("Vai trò không hợp lệ.");
                }

                if (!await _roleManager.RoleExistsAsync(role))
                {
                    return ApiResponse<bool>.FailureResult("Vai trò không hợp lệ.");
                }

                var user = await _userManager.FindByIdAsync(dto.UserId!);
                if (user == null)
                {
                    return ApiResponse<bool>.FailureResult("Không tìm thấy thông tin nhân viên.");
                }

                var currentRoles = await _userManager.GetRolesAsync(user);
                // Luôn xóa role cũ khi add Role, tránh trùng lặp
                var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                if (!removeResult.Succeeded)
                {
                    return ApiResponse<bool>.FailureResult("Không thể cập nhật vai trò.");
                }

                var addRoleResult = await _userManager.AddToRoleAsync(user, role);
                if (!addRoleResult.Succeeded)
                {
                    return ApiResponse<bool>.FailureResult("Không thể cập nhật vai trò.");
                }

                // Đổi SecurityStamp để vô hiệu hóa cookie phiên cũ + thu hồi RefreshToken đang hoạt động
                var stampResult = await _userManager.UpdateSecurityStampAsync(user);
                await RevokeActiveRefreshTokensAsync(user.Id);

                return ApiResponse<bool>.SuccessResult(true, "Cập nhật vai trò thành công.");
            }
            catch (Exception)
            {
                return ApiResponse<bool>.FailureResult("Lỗi khi cập nhật vai trò. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<bool>> BanUserAsync(BanUserDto dto)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(dto.UserId!);
                if (user == null)
                {
                    return ApiResponse<bool>.FailureResult("Không tìm thấy người dùng.");
                }

                user.Deactivate();
                //user.BanReason = dto.Reason;
                //user.BannedAt = DateTime.UtcNow;

                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    return ApiResponse<bool>.FailureResult("Khóa tài khoản thất bại.");
                }

                // Đổi SecurityStamp để vô hiệu hóa phiên cũ + thu hồi toàn bộ RefreshToken đang hoạt động
                var stampResult = await _userManager.UpdateSecurityStampAsync(user);
                await RevokeActiveRefreshTokensAsync(user.Id);

                return ApiResponse<bool>.SuccessResult(true, "Khóa tài khoản thành công.");
            }
            catch (Exception)
            {
                return ApiResponse<bool>.FailureResult("Lỗi khi khóa tài khoản. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<bool>> UnbanUserAsync(string userId)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(userId);
                if (user == null)
                {
                    return ApiResponse<bool>.FailureResult("Không tìm thấy người dùng.");
                }

                user.Activate();
                //user.BanReason = null;
                //user.BannedAt = null;

                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    return ApiResponse<bool>.FailureResult("Mở khóa tài khoản thất bại.");
                }

                // Đổi SecurityStamp để vô hiệu hóa phiên/token cũ sau khi mở khóa
                var stampResult = await _userManager.UpdateSecurityStampAsync(user);
                return ApiResponse<bool>.SuccessResult(true, "Mở khóa tài khoản thành công.");
            }
            catch (Exception)
            {
                return ApiResponse<bool>.FailureResult("Lỗi khi mở khóa tài khoản. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<UserListItemDto>> GetCustomerDetailAsync(string userId)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(userId);
                if (user == null) return ApiResponse<UserListItemDto>.FailureResult("Không tìm thấy khách hàng.");

                var roles = await _userManager.GetRolesAsync(user);
                var totalOrders = await _context.Set<Order>().CountAsync(o => o.UserId == userId);

                var dto = new UserListItemDto
                {
                    UserId = user.Id,
                    FullName = user.FullName ?? string.Empty,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber ?? "",
                    IsActive = user.IsActive,
                    CreatedAt = user.CreatedAt,
                    TotalOrders = totalOrders,
                    Roles = roles.ToList()
                };

                return ApiResponse<UserListItemDto>.SuccessResult(dto);
            }
            catch (Exception)
            {
                return ApiResponse<UserListItemDto>.FailureResult("Lỗi khi lấy chi tiết khách hàng. Vui lòng thử lại sau.");
            }
        }
    }
}
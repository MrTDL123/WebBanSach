using System.Text.Json;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using WebApp.Api.Data;
using WebApp.Api.Entities;
using WebApp.Api.Hubs;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Constants;
using WebApp.Shared.Dtos.Common;

namespace WebApp.Api.Services.Implementations
{
    public class ThemeService : IThemeService
    {
        public const string ThemeCacheTag = "theme";
        private const string DefaultThemeName = "Default";

        private readonly AppDbContext _context;
        private readonly IOutputCacheStore _outputCacheStore;
        private readonly IHubContext<UpdateBroadcastHub> _hubContext;
        private readonly ILogger<ThemeService> _logger;

        public ThemeService(
            AppDbContext context,
            IOutputCacheStore outputCacheStore,
            IHubContext<UpdateBroadcastHub> hubContext,
            ILogger<ThemeService> logger)
        {
            _context = context;
            _outputCacheStore = outputCacheStore;
            _hubContext = hubContext;
            _logger = logger;
        }

        public async Task<ApiResponse<ActiveThemeDto>> GetActiveThemeAsync(CancellationToken ct = default)
        {
            try
            {
                var now = DateTime.UtcNow;
                var theme = await _context.StorefrontThemes
                    .AsNoTracking()
                    .Where(t => t.IsActive
                        && (t.StartAt == null || t.StartAt <= now)
                        && (t.EndAt == null || t.EndAt >= now))
                    .OrderByDescending(t => t.Priority)
                    .ThenByDescending(t => t.UpdatedAt)
                    .ThenByDescending(t => t.ThemeId)
                    .FirstOrDefaultAsync(ct);

                if (theme == null)
                {
                    var defaultTheme = new ActiveThemeDto(
                        ThemeId: 0,
                        Name: DefaultThemeName,
                        Tokens: ThemeTokenWhitelist.GetDefaultTokens(),
                        IsActive: false,
                        Priority: 0,
                        StartAt: null,
                        EndAt: null,
                        UpdatedAt: null);

                    return ApiResponse<ActiveThemeDto>.SuccessResult(defaultTheme, "Không có theme đang áp dụng, dùng theme mặc định.");
                }

                return ApiResponse<ActiveThemeDto>.SuccessResult(MapToDto(theme));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi lấy theme đang áp dụng");
                return ApiResponse<ActiveThemeDto>.FailureResult("Không thể tải theme. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<List<ActiveThemeDto>>> GetAllThemesAsync(CancellationToken ct = default)
        {
            try
            {
                var themes = await _context.StorefrontThemes
                    .AsNoTracking()
                    .OrderByDescending(t => t.Priority)
                    .ThenByDescending(t => t.UpdatedAt)
                    .ThenByDescending(t => t.ThemeId)
                    .ToListAsync(ct);

                return ApiResponse<List<ActiveThemeDto>>.SuccessResult(themes.Select(MapToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi lấy danh sách theme");
                return ApiResponse<List<ActiveThemeDto>>.FailureResult("Không thể tải danh sách theme. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<ActiveThemeDto>> GetThemeByIdAsync(int id, CancellationToken ct = default)
        {
            try
            {
                var theme = await _context.StorefrontThemes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.ThemeId == id, ct);

                if (theme == null)
                {
                    return ApiResponse<ActiveThemeDto>.FailureResult("Không tìm thấy theme.");
                }

                return ApiResponse<ActiveThemeDto>.SuccessResult(MapToDto(theme));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi lấy theme {ThemeId}", id);
                return ApiResponse<ActiveThemeDto>.FailureResult("Không thể tải theme. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<ActiveThemeDto>> CreateThemeAsync(CreateOrUpdateThemeDto dto, CancellationToken ct = default)
        {
            try
            {
                var errors = ValidateDto(dto, out var normalizedTokens);
                if (errors.Count > 0)
                {
                    return ApiResponse<ActiveThemeDto>.FailureResult("Dữ liệu theme không hợp lệ.", errors);
                }

                var now = DateTime.UtcNow;
                var theme = new StorefrontTheme
                {
                    Name = dto.Name.Trim(),
                    TokensJson = JsonSerializer.Serialize(normalizedTokens),
                    IsActive = dto.IsActive,
                    Priority = dto.Priority,
                    StartAt = dto.StartAt,
                    EndAt = dto.EndAt,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                _context.StorefrontThemes.Add(theme);
                await _context.SaveChangesAsync(ct);
                await EvictThemeCacheAsync(ct);
                await BroadcastThemeUpdatedAsync(ct);

                return ApiResponse<ActiveThemeDto>.SuccessResult(MapToDto(theme), "Tạo theme thành công.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi tạo theme");
                return ApiResponse<ActiveThemeDto>.FailureResult("Không thể tạo theme. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<ActiveThemeDto>> UpdateThemeAsync(int id, CreateOrUpdateThemeDto dto, CancellationToken ct = default)
        {
            try
            {
                var errors = ValidateDto(dto, out var normalizedTokens);
                if (errors.Count > 0)
                {
                    return ApiResponse<ActiveThemeDto>.FailureResult("Dữ liệu theme không hợp lệ.", errors);
                }

                var theme = await _context.StorefrontThemes.FirstOrDefaultAsync(t => t.ThemeId == id, ct);
                if (theme == null)
                {
                    return ApiResponse<ActiveThemeDto>.FailureResult("Không tìm thấy theme.");
                }

                theme.Name = dto.Name.Trim();
                theme.TokensJson = JsonSerializer.Serialize(normalizedTokens);
                theme.IsActive = dto.IsActive;
                theme.Priority = dto.Priority;
                theme.StartAt = dto.StartAt;
                theme.EndAt = dto.EndAt;
                theme.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync(ct);
                await EvictThemeCacheAsync(ct);
                await BroadcastThemeUpdatedAsync(ct);

                return ApiResponse<ActiveThemeDto>.SuccessResult(MapToDto(theme), "Cập nhật theme thành công.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi cập nhật theme {ThemeId}", id);
                return ApiResponse<ActiveThemeDto>.FailureResult("Không thể cập nhật theme. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<ActiveThemeDto>> SetThemeActiveAsync(int id, bool isActive, CancellationToken ct = default)
        {
            try
            {
                var theme = await _context.StorefrontThemes.FirstOrDefaultAsync(t => t.ThemeId == id, ct);
                if (theme == null)
                {
                    return ApiResponse<ActiveThemeDto>.FailureResult("Không tìm thấy theme.");
                }

                theme.IsActive = isActive;
                theme.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync(ct);
                await EvictThemeCacheAsync(ct);
                await BroadcastThemeUpdatedAsync(ct);

                return ApiResponse<ActiveThemeDto>.SuccessResult(
                    MapToDto(theme),
                    isActive ? "Kích hoạt theme thành công." : "Vô hiệu hóa theme thành công.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi đổi trạng thái theme {ThemeId}", id);
                return ApiResponse<ActiveThemeDto>.FailureResult("Không thể cập nhật trạng thái theme. Vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<bool>> DeleteThemeAsync(int id, CancellationToken ct = default)
        {
            try
            {
                var theme = await _context.StorefrontThemes.FirstOrDefaultAsync(t => t.ThemeId == id, ct);
                if (theme == null)
                {
                    return ApiResponse<bool>.FailureResult("Không tìm thấy theme.");
                }

                _context.StorefrontThemes.Remove(theme);
                await _context.SaveChangesAsync(ct);
                await EvictThemeCacheAsync(ct);
                await BroadcastThemeUpdatedAsync(ct);

                return ApiResponse<bool>.SuccessResult(true, "Xóa theme thành công.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi xóa theme {ThemeId}", id);
                return ApiResponse<bool>.FailureResult("Không thể xóa theme. Vui lòng thử lại sau.");
            }
        }

        private static List<string> ValidateDto(CreateOrUpdateThemeDto? dto, out Dictionary<string, string> normalizedTokens)
        {
            var errors = new List<string>();
            normalizedTokens = new Dictionary<string, string>(StringComparer.Ordinal);

            if (dto == null)
            {
                errors.Add("Dữ liệu theme không được để trống.");
                return errors;
            }

            if (string.IsNullOrWhiteSpace(dto.Name) || dto.Name.Trim().Length > 100)
            {
                errors.Add("Tên theme không được để trống và tối đa 100 ký tự.");
            }

            if (dto.StartAt.HasValue && dto.EndAt.HasValue && dto.EndAt.Value < dto.StartAt.Value)
            {
                errors.Add("Thời gian kết thúc phải lớn hơn hoặc bằng thời gian bắt đầu.");
            }

            if (dto.Tokens == null || dto.Tokens.Count == 0)
            {
                errors.Add("Danh sách CSS tokens không được để trống.");
                return errors;
            }

            foreach (var kv in dto.Tokens)
            {
                if (!ThemeTokenWhitelist.IsAllowedToken(kv.Key))
                {
                    errors.Add($"CSS token không được phép: {kv.Key}");
                    continue;
                }

                if (!ThemeTokenWhitelist.IsSafeTokenValue(kv.Key, kv.Value))
                {
                    errors.Add($"Giá trị không hợp lệ cho CSS token: {kv.Key}");
                    continue;
                }

                normalizedTokens[kv.Key.Trim()] = kv.Value.Trim();
            }

            return errors;
        }

        private ActiveThemeDto MapToDto(StorefrontTheme theme)
        {
            return new ActiveThemeDto(
                ThemeId: theme.ThemeId,
                Name: theme.Name,
                Tokens: ParseAndSanitizeTokens(theme.TokensJson),
                IsActive: theme.IsActive,
                Priority: theme.Priority,
                StartAt: theme.StartAt,
                EndAt: theme.EndAt,
                UpdatedAt: theme.UpdatedAt);
        }

        // Parse lại JSON trong DB và lọc lại whitelist/regex phòng dữ liệu bẩn bị ghi trực tiếp vào DB
        private Dictionary<string, string> ParseAndSanitizeTokens(string? tokensJson)
        {
            if (string.IsNullOrWhiteSpace(tokensJson))
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            try
            {
                var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(tokensJson);
                if (raw == null)
                {
                    return new Dictionary<string, string>(StringComparer.Ordinal);
                }

                var safeTokens = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in raw)
                {
                    if (ThemeTokenWhitelist.IsSafeTokenValue(kv.Key, kv.Value))
                    {
                        safeTokens[kv.Key.Trim()] = kv.Value.Trim();
                    }
                }
                return safeTokens;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "TokensJson của StorefrontTheme không phải JSON hợp lệ");
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }

        private async Task EvictThemeCacheAsync(CancellationToken ct)
        {
            try
            {
                await _outputCacheStore.EvictByTagAsync(ThemeCacheTag, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể evict OutputCache tag {Tag}", ThemeCacheTag);
            }
        }

        // Báo cho nhóm công khai "storefront" tải lại theme
        private async Task BroadcastThemeUpdatedAsync(CancellationToken ct)
        {
            try
            {
                await _hubContext.Clients
                    .Group(RealtimeEvents.StorefrontGroup)
                    .SendAsync(RealtimeEvents.ReceiveThemeUpdated, cancellationToken: ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể broadcast {Event}", RealtimeEvents.ReceiveThemeUpdated);
            }
        }
    }
}

using WebApp.Shared.Dtos.Common;

namespace WebApp.Api.Services.Interfaces
{
    public interface IThemeService
    {
        Task<ApiResponse<ActiveThemeDto>> GetActiveThemeAsync(CancellationToken ct = default);
        Task<ApiResponse<List<ActiveThemeDto>>> GetAllThemesAsync(CancellationToken ct = default);
        Task<ApiResponse<ActiveThemeDto>> GetThemeByIdAsync(int id, CancellationToken ct = default);
        Task<ApiResponse<ActiveThemeDto>> CreateThemeAsync(CreateOrUpdateThemeDto dto, CancellationToken ct = default);
        Task<ApiResponse<ActiveThemeDto>> UpdateThemeAsync(int id, CreateOrUpdateThemeDto dto, CancellationToken ct = default);
        Task<ApiResponse<ActiveThemeDto>> SetThemeActiveAsync(int id, bool isActive, CancellationToken ct = default);
        Task<ApiResponse<bool>> DeleteThemeAsync(int id, CancellationToken ct = default);
    }
}

namespace WebApp.Shared.Dtos.Common
{
    /// <summary>
    /// Theme đang áp dụng cho Storefront (hoặc theme trả về cho Admin).
    /// Chỉ chứa các CSS variables đã được whitelist, không chứa HTML/CSS/JS thô.
    /// </summary>
    public record ActiveThemeDto(
        int ThemeId,
        string Name,
        Dictionary<string, string> Tokens,
        bool IsActive,
        int Priority,
        DateTime? StartAt,
        DateTime? EndAt,
        DateTime? UpdatedAt
    );

    /// <summary>
    /// Dữ liệu Admin gửi lên để tạo mới/cập nhật theme (không chấp nhận HTML/CSS/JS thô).
    /// </summary>
    public record CreateOrUpdateThemeDto(
        string Name,
        Dictionary<string, string> Tokens,
        bool IsActive = true,
        int Priority = 0,
        DateTime? StartAt = null,
        DateTime? EndAt = null
    );
}

namespace WebApp.Api.Entities;

/// <summary>
/// Theme tuỳ chỉnh cho Storefront, chỉ lưu các CSS variables theo whitelist (dạng JSON),
/// không lưu HTML/CSS/JS thô.
/// </summary>
public partial class StorefrontTheme
{
    public int ThemeId { get; set; }

    public string Name { get; set; } = null!;

    /// <summary>JSON object: { "--color-bg": "#fff", ... } đã qua validate whitelist.</summary>
    public string TokensJson { get; set; } = "{}";

    public bool IsActive { get; set; } = true;

    public int Priority { get; set; }

    public DateTime? StartAt { get; set; }

    public DateTime? EndAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

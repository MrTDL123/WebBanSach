using System.Text.RegularExpressions;

namespace WebApp.Shared.Constants
{
    /// <summary>
    /// Danh sách trắng CSS variables được phép chỉnh cho Storefront Theme.
    /// Mọi key phải nằm trong đây và value phải khớp regex an toàn (chặn CSS injection/url/expression/javascript).
    /// </summary>
    public static class ThemeTokenWhitelist
    {
        public const int MaxValueLength = 64;

        private const string Number = @"\d{1,4}(?:\.\d{1,2})?";

        // Kênh màu RGB: chỉ 0-255 (không nhận 256+, 999...)
        private const string RgbChannel = @"(?:25[0-5]|2[0-4]\d|1\d{2}|[1-9]?\d)";

        // Alpha hợp lệ: 0..1 (0, 0.5, 0.50, 1, 1.0, 1.00, .5)
        private const string Alpha = @"(?:0(?:\.\d{1,2})?|1(?:\.0{1,2})?|\.\d{1,2})";

        // Màu: hex 3/4/6/8 ký tự, HOẶC rgb() đúng 3 kênh, HOẶC rgba() đúng 3 kênh + alpha
        private const string ColorPattern =
            @"^(?:#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})" +
            @"|rgb\(\s*" + RgbChannel + @"\s*,\s*" + RgbChannel + @"\s*,\s*" + RgbChannel + @"\s*\)" +
            @"|rgba\(\s*" + RgbChannel + @"\s*,\s*" + RgbChannel + @"\s*,\s*" + RgbChannel + @"\s*,\s*" + Alpha + @"\s*\))$";

        // Độ dài: 0 hoặc số kèm px/rem
        private const string LengthPattern = @"^(?:0|" + Number + @"(?:px|rem))$";

        // Grid: minmax(<px|rem>, 1fr | <px|rem>)
        private const string GridMinMaxPattern =
            @"^minmax\(\s*" + Number + @"(?:px|rem)\s*,\s*(?:1fr|" + Number + @"(?:px|rem))\s*\)$";

        /// <summary>Tập key CSS variable được phép chỉnh.</summary>
        public static readonly IReadOnlyDictionary<string, Regex> Rules = new Dictionary<string, Regex>(StringComparer.Ordinal)
        {
            // Màu nền / bề mặt
            ["--color-bg"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--color-surface"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            // Màu nhấn
            ["--color-accent"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--color-accent-hover"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            // Màu chữ
            ["--color-text"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--color-text-muted"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            // Viền
            ["--color-border"] = new Regex(ColorPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--border-width"] = new Regex(LengthPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            // Bo góc
            ["--radius-sm"] = new Regex(LengthPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--radius-md"] = new Regex(LengthPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--radius-lg"] = new Regex(LengthPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            // Lưới CSS (grid minmax / gap)
            ["--grid-minmax"] = new Regex(GridMinMaxPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            ["--grid-gap"] = new Regex(LengthPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        };

        private static readonly string[] DangerousFragments =
        {
            "url(", "expression(", "javascript:", "@import", "/*", "*/", "<", ">", "\\"
        };

        public static bool IsAllowedToken(string? token)
            => !string.IsNullOrWhiteSpace(token) && Rules.ContainsKey(token.Trim());

        /// <summary>
        /// Kiểm tra key có trong whitelist và value khớp regex an toàn tương ứng, đồng thời chặn các mẫu CSS nguy hiểm.
        /// </summary>
        public static bool IsSafeTokenValue(string? token, string? value)
        {
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(value)) return false;

            var key = token.Trim();
            var val = value.Trim();

            if (!Rules.TryGetValue(key, out var regex)) return false;
            if (val.Length > MaxValueLength) return false;
            if (ContainsDangerousCss(val)) return false;

            return regex.IsMatch(val);
        }

        public static bool ContainsDangerousCss(string value)
        {
            if (value.IndexOfAny(new[] { ';', '{', '}', '<', '>' }) >= 0) return true;

            foreach (var fragment in DangerousFragments)
            {
                if (value.Contains(fragment, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>Bộ token mặc định khi không có theme nào đang áp dụng.</summary>
        public static Dictionary<string, string> GetDefaultTokens() => new()
        {
            ["--color-bg"] = "#ffffff",
            ["--color-surface"] = "#f7f3ec",
            ["--color-accent"] = "#c62828",
            ["--color-accent-hover"] = "#a31f1f",
            ["--color-text"] = "#1f1f1f",
            ["--color-text-muted"] = "#6b6b6b",
            ["--color-border"] = "#e0d6c8",
            ["--border-width"] = "1px",
            ["--radius-sm"] = "6px",
            ["--radius-md"] = "12px",
            ["--radius-lg"] = "20px",
            ["--grid-minmax"] = "minmax(180px, 1fr)",
            ["--grid-gap"] = "16px"
        };
    }
}

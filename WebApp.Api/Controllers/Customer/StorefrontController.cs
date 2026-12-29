using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Dtos.Common;

namespace WebApp.Api.Controllers.Customer
{
    [ApiController]
    [Route("api/storefront")]
    public class StorefrontController : ControllerBase
    {
        private readonly IThemeService _themeService;

        public StorefrontController(IThemeService themeService)
        {
            _themeService = themeService;
        }

        /// <summary>
        /// Theme đang áp dụng cho Storefront (chỉ trả CSS tokens đã whitelist, không có HTML/CSS/JS thô).
        /// </summary>
        [HttpGet("active-theme")]
        [AllowAnonymous]
        [OutputCache(PolicyName = "ThemePublic")]
        public async Task<ActionResult<ApiResponse<ActiveThemeDto>>> GetActiveTheme(CancellationToken ct)
        {
            var result = await _themeService.GetActiveThemeAsync(ct);
            return Ok(result);
        }
    }
}

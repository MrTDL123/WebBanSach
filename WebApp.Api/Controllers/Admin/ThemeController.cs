using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Dtos.Common;

namespace WebApp.Api.Controllers.Admin
{
    [ApiController]
    [Route("api/management/themes")]
    [Authorize(Roles = "Admin,ContentManager")]
    public class ThemeController : ControllerBase
    {
        private readonly IThemeService _themeService;

        public ThemeController(IThemeService themeService)
        {
            _themeService = themeService;
        }

        [HttpGet]
        public async Task<ActionResult<ApiResponse<List<ActiveThemeDto>>>> GetAll(CancellationToken ct)
        {
            var result = await _themeService.GetAllThemesAsync(ct);
            return Ok(result);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<ApiResponse<ActiveThemeDto>>> GetById(int id, CancellationToken ct)
        {
            var result = await _themeService.GetThemeByIdAsync(id, ct);
            if (!result.Success) return NotFound(result);
            return Ok(result);
        }

        [HttpPost]
        public async Task<ActionResult<ApiResponse<ActiveThemeDto>>> Create([FromBody] CreateOrUpdateThemeDto dto, CancellationToken ct)
        {
            var result = await _themeService.CreateThemeAsync(dto, ct);
            if (!result.Success) return BadRequest(result);
            return Ok(result);
        }

        [HttpPut("{id:int}")]
        public async Task<ActionResult<ApiResponse<ActiveThemeDto>>> Update(int id, [FromBody] CreateOrUpdateThemeDto dto, CancellationToken ct)
        {
            var result = await _themeService.UpdateThemeAsync(id, dto, ct);
            if (!result.Success) return BadRequest(result);
            return Ok(result);
        }

        [HttpPatch("{id:int}/active")]
        public async Task<ActionResult<ApiResponse<ActiveThemeDto>>> SetActive(int id, [FromQuery] bool isActive = true, CancellationToken ct = default)
        {
            var result = await _themeService.SetThemeActiveAsync(id, isActive, ct);
            if (!result.Success) return BadRequest(result);
            return Ok(result);
        }

        [HttpDelete("{id:int}")]
        public async Task<ActionResult<ApiResponse<bool>>> Delete(int id, CancellationToken ct)
        {
            var result = await _themeService.DeleteThemeAsync(id, ct);
            if (!result.Success) return BadRequest(result);
            return Ok(result);
        }
    }
}

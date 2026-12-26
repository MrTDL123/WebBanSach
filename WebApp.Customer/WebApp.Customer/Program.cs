using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using WebApp.Customer.Client.Auth;
using WebApp.Customer.Client.Extensions;
using WebApp.Customer.Client.Services.Base;
using WebApp.Customer.Components;
using WebApp.Customer.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = true) // Can xoa khi len production
    .AddInteractiveWebAssemblyComponents()
    // Cấu hình truyền trạng thái xác thực lấy được từ giai đoạn Server xuống WebAssembly
    .AddAuthenticationStateSerialization(options =>
    {
        options.SerializeAllClaims = true;
    });

builder.Services.AddSharedClientServices();
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

// Đăng ký ServerCookieProvider cho Server SSR Pre-rendering
builder.Services.AddScoped<ICookieProvider, ServerCookieProvider>();

var apiBaseAddress = builder.Configuration["ApiBaseAddress"] ?? "https://localhost:7188/";
builder.Services.AddApiClientServices(apiBaseAddress);

// TODO: CẦN CHUYỂN SANG X509Certificate ĐỂ MÃ HÓA COOKIE PHÙ HỢP TẤT CẢ HỆ ĐIỀU HÀNH
var keysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? (OperatingSystem.IsWindows()
        ? @"C:\SharedKeys\WebBanSach"
        : "/app/SharedKeys/WebBanSach");

var keysDir = new DirectoryInfo(keysPath);
if (!keysDir.Exists)
{
    keysDir.Create();
}

var dataProtection = builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(keysDir)
        .SetApplicationName("SharedCookieWebBanSach");

if (OperatingSystem.IsWindows())
{
    dataProtection.ProtectKeysWithDpapi();
}

builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(360);
});
builder.Services.AddHttpsRedirection(options =>
{
    options.RedirectStatusCode = StatusCodes.Status307TemporaryRedirect;
    options.HttpsPort = 7035;
});

// QUAN TRỌNG: Phải dùng CHÍNH XÁC scheme name mà WebApp.Api dùng để ghi cookie.
// WebApp.Api gọi ConfigureApplicationCookie(...) -> ghi cookie dưới scheme "Identity.Application".
// Tên scheme nằm trong DataProtection purpose nên nếu dùng "Cookies" thì cookie do API cấp
// sẽ KHÔNG giải mã được ở đây (auth luôn là anonymous khi pre-render).
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, options =>
    {
        options.Cookie.Name = ".WebBanSach.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.Path = "/"; // Bắt buộc khi API và Web dùng chung cookie trên cùng domain

        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;

        // Trang đăng nhập thực tế của WebApp.Customer (Pages/Auth/Login.razor)
        options.LoginPath = "/dang-nhap";
        options.AccessDeniedPath = "/dang-nhap";
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(WebApp.Customer.Client._Imports).Assembly);

app.Run();
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using WebApp.Api.Data;
using WebApp.Api.Endpoints;
using WebApp.Api.Entities;
using WebApp.Api.Hubs;
using WebApp.Api.Services.Implementations;
using WebApp.Api.Services.Interfaces;
using WebApp.Api.Utilities;
using WebApp.Shared;
using WebApp.Shared.Constants;

var builder = WebApplication.CreateBuilder(args);

// Fallback an toàn nếu quên đặt [Authorized] cho các endpoint
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Đăng ký Cors 
const string AllowBlazorClientsPolicy = "AllowBlazorClients";
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins").Get<string[]>() ??
    new[] { "https://localhost:7135", "https://localhost:7035" };

builder.Services.AddCors(options =>
{
    options.AddPolicy(name: AllowBlazorClientsPolicy, policy =>
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials(); // Cho phép gửi Cookie và SignalR WebSocket từ các Blazor chạy ở InteractiveServer
        });
});

// Đăng ký và sử dụng Cookie
builder.Services.AddIdentity<User, Role>(options =>
{
    // Cấu hình mật khẩu
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequiredLength = 6;

    // Tránh bot Brute-Force mật khẩu
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;

    // Cấu hình tài khoản
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

// Cấu hình thời gian kiểm tra định kỳ Security Stamp cho mỗi Circut
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(10);
});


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
        .SetApplicationName(AuthConstants.DataProtectionAppName);
        
if (OperatingSystem.IsWindows())
{
    dataProtection.ProtectKeysWithDpapi();
}

// Đăng ký Antiforgery để đọc header
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

// Cookie xác thực khu vực khách hàng (Identity mặc định). Tên cookie lấy từ hằng số dùng chung.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = AuthConstants.CustomerCookieName;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    // Dùng chung cookie cho mọi path (WebApp.Customer đọc lại cookie này)
    options.Cookie.Path = "/";

    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;

    // Trả về mã 403/401 thay vì Redirect
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };

    // Kiểm tra user còn tồn tại, còn Active và SecurityStamp khớp
    options.Events.OnValidatePrincipal = ValidateCookiePrincipalAsync;
});

builder.Services.Configure<MailSettings>(builder.Configuration.GetSection("MailSettings"));
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("JwtSettings"));

// Cấu hình Authentication kết hợp Cookie và JwtBearer thông qua PolicyScheme
const string SmartAuthScheme = "SmartAuthScheme";
var jwtSettings = builder.Configuration.GetSection("JwtSettings").Get<JwtSettings>() ?? new JwtSettings();

// Khóa thật phải được nạp qua user-secrets (dev) hoặc biến môi trường (production), không commit vào appsettings.json.
if (string.IsNullOrWhiteSpace(jwtSettings.SecretKey) || jwtSettings.SecretKey.Length < 32)
{
    throw new InvalidOperationException(
        "Cấu hình JwtSettings:SecretKey không hợp lệ. " +
        "Vui lòng đặt khóa bí mật (ít nhất 32 ký tự) qua 'dotnet user-secrets' hoặc biến môi trường 'JwtSettings__SecretKey'.");
}

var jwtKeyBytes = Encoding.UTF8.GetBytes(jwtSettings.SecretKey);

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = SmartAuthScheme;
    options.DefaultAuthenticateScheme = SmartAuthScheme;
    options.DefaultChallengeScheme = SmartAuthScheme;
})
.AddPolicyScheme(SmartAuthScheme, "Bearer or Cookie", options =>
{
    options.ForwardDefaultSelector = context =>
    {
        // 1. Kiểm tra Authorization Header có tiền tố Bearer
        var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        // 2. Kiểm tra query param access_token cho SignalR WebSocket
        if (context.Request.Path.StartsWithSegments("/hubs") &&
            context.Request.Query.ContainsKey("access_token"))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        // 3. Các đường dẫn quản trị dùng scheme Cookie Admin riêng
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/management") ||
            path.StartsWithSegments("/api/admin") ||
            path.Value?.StartsWith("/api/auth/admin-", StringComparison.OrdinalIgnoreCase) == true)
        {
            return AuthConstants.AdminScheme;
        }

        // 4. SignalR hub: nếu chỉ có cookie Admin thì xác thực bằng scheme Admin
        if (path.StartsWithSegments("/hubs"))
        {
            var hasAdminCookie = context.Request.Cookies.ContainsKey(AuthConstants.AdminCookieName);
            var hasCustomerCookie = context.Request.Cookies.ContainsKey(AuthConstants.CustomerCookieName);
            if (hasAdminCookie && !hasCustomerCookie)
            {
                return AuthConstants.AdminScheme;
            }
        }

        // 5. Mặc định dùng Cookie Authentication khách hàng cho Blazor
        return IdentityConstants.ApplicationScheme;
    };
})
// Scheme Cookie riêng cho Admin: cookie tách biệt để không dùng lẫn phiên Customer/Admin
.AddCookie(AuthConstants.AdminScheme, options =>
{
    options.Cookie.Name = AuthConstants.AdminCookieName;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.Path = "/";

    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;

    // Trả về mã 403/401 thay vì Redirect
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };

    options.Events.OnValidatePrincipal = ValidateCookiePrincipalAsync;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidateAudience = true,
        ValidAudience = jwtSettings.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(jwtKeyBytes),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        NameClaimType = ClaimTypes.Name,
        RoleClaimType = ClaimTypes.Role
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddControllers();

// Thêm Context vào các request để Service có thể đọc Claims User
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

// Auth Services
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<ICustomerAuthService, CustomerAuthService>();
builder.Services.AddScoped<IAdminAuthService, AdminAuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IContentService, ContentService>();
builder.Services.AddScoped<ICustomerProductService, CustomerProductService>();
builder.Services.AddScoped<ICustomerCartService, CustomerCartService>();
builder.Services.AddScoped<ICustomerReturnService, CustomerReturnService>();
builder.Services.AddScoped<ICustomerAddressService, CustomerAddressService>();
builder.Services.AddScoped<ICustomerOrderService, CustomerOrderService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IThemeService, ThemeService>();

//Trong cùng 1 HTTP Request (ví dụ: khi người dùng bấm Lưu sách gồm 1 ảnh bìa + 5 ảnh phụ),
//chỉ có duy nhất 1 đối tượng FileStorageService được tạo ra và dùng chung cho toàn bộ request đó.
builder.Services.AddScoped<IFileStorageService, FileStorageService>();
builder.Services.AddTransient<IEmailSender, EmailSender>();


// Thêm Hub để cập nhập các update từ Admin
builder.Services.AddSignalR();

// Load các Validation được thiết lập ở WebApp.Shared
builder.Services.AddValidatorsFromAssemblyContaining<AssemblyMarker>();

// Cấu hình HSTS (HTTP Strict Transport Security) cho Production. Cấu hình giúp API chỉ nhận các Https request
builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(60);
});
// Tự động chuyển hóa toàn bộ Request Http thành Https
builder.Services.AddHttpsRedirection(options =>
{
    // Tránh lưu cache các dữ liệu chưa mã hóa từ Http trước khi được chuyển sang https
    options.RedirectStatusCode = StatusCodes.Status307TemporaryRedirect;

    // Đọc cổng HTTPS từ cấu hình thay vì hardcode; chỉ gán khi có giá trị hợp lệ > 0
    var httpsPort = builder.Configuration.GetValue<int?>("HttpsRedirection:HttpsPort");
    if (httpsPort is > 0)
    {
        options.HttpsPort = httpsPort.Value;
    }
});

// Tin cậy header X-Forwarded-For / X-Forwarded-Proto khi API nằm sau reverse proxy (YARP)
// để lấy đúng IP client và scheme thật; chỉ áp dụng cho proxy tin cậy (mặc định: loopback)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

builder.Services.AddHttpLogging(logging =>
{
    // Chỉ ghi metadata an toàn của request/response, KHÔNG ghi Cookie/Set-Cookie/Authorization/body
    logging.LoggingFields = HttpLoggingFields.RequestMethod
        | HttpLoggingFields.RequestPath
        | HttpLoggingFields.ResponseStatusCode
        | HttpLoggingFields.Duration;
});


// Chuẩn hóa lỗi theo ProblemDetails (RFC 9457) để không lộ stack trace/ex.Message ở non-dev
builder.Services.AddProblemDetails();

// OutputCache cho dữ liệu catalog/categories công khai (GET AllowAnonymous)
const string CatalogPublicPolicy = "CatalogPublic";
const string CategoriesPublicPolicy = "CategoriesPublic";
const string ThemePublicPolicy = "ThemePublic";
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy(CatalogPublicPolicy, policy => policy
        .Expire(TimeSpan.FromSeconds(60))
        .Tag("catalog"));
    options.AddPolicy(CategoriesPublicPolicy, policy => policy
        .Expire(TimeSpan.FromMinutes(5))
        .Tag("categories"));
    options.AddPolicy(ThemePublicPolicy, policy => policy
        .Expire(TimeSpan.FromSeconds(60))
        .Tag("theme"));
});

// Rate limit chống brute-force/email bombing cho nhóm endpoint xác thực: 15 req/phút theo IP
const string AuthStrictPolicy = "AuthStrict";
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(AuthStrictPolicy, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 15,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        // Trả header Retry-After (giây) để client biết thời điểm có thể thử lại
        var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? (int)Math.Ceiling(retryAfter.TotalSeconds)
            : 60;
        context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
        await context.HttpContext.Response.WriteAsync(
            "Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau ít phút.", cancellationToken);
    };
});

builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseHttpLogging();
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.UseDeveloperExceptionPage();

    // Tự động Seed dữ liệu mẫu khi chạy môi trường Development
    await DbInitializer.SeedAsync(app.Services);
}
else
{
    // lỗi chưa bắt được trả ProblemDetails chung, KHÔNG lộ stack trace/ex.Message
    app.UseExceptionHandler();
    // Bật Hsts ở Production
    app.UseHsts();
}

// Phải chạy trước UseHttpsRedirection để nhận đúng IP/scheme từ proxy (YARP)
app.UseForwardedHeaders();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseCors(AllowBlazorClientsPolicy);

// Phải đặt sau UseRouting/UseCors; rate limiter chạy trước output cache để chặn cả request lặp
app.UseRateLimiter();
app.UseOutputCache();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapControllers();
app.MapHub<UpdateBroadcastHub>("/hubs/updates");
app.MapRevalidateStateEndpoints();// Thêm định tuyến cho việc kiểm tra trạng thái xác thực theo chu kỳ

app.Run();

// Chỉ chấp nhận principal khi user còn tồn tại trong DB, đang Active và SecurityStamp khớp cookie.
// Nếu không đạt → RejectPrincipal để cookie cũ bị bỏ (thay đổi mật khẩu/khóa tài khoản có hiệu lực ngay).
static async Task ValidateCookiePrincipalAsync(CookieValidatePrincipalContext context)
{
    var userId = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    var securityStamp = context.Principal?.FindFirst("AspNet.Identity.SecurityStamp")?.Value;

    // Thiếu định danh hoặc stamp rỗng → không thể xác thực phiên
    if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(securityStamp))
    {
        context.RejectPrincipal();
        return;
    }

    var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<User>>();
    var dbUser = await userManager.FindByIdAsync(userId);

    if (dbUser == null || !dbUser.IsActive ||
        string.IsNullOrEmpty(dbUser.SecurityStamp) ||
        !string.Equals(dbUser.SecurityStamp, securityStamp, StringComparison.Ordinal))
    {
        context.RejectPrincipal();
    }
}

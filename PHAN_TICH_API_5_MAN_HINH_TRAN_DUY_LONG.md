# PHÂN TÍCH MÃ NGUỒN WEBAPP.API
## Phạm vi 5 màn hình thuộc phân hệ Trần Duy Long

---

**Tài liệu kỹ thuật nội bộ — Phiên bản 1.0**

| Thuộc tính | Giá trị |
|---|---|
| Tên tài liệu | Phân tích chi tiết WebApp.API cho 5 màn hình MH01, MH02, MH03, MH10, MH13 |
| Ứng dụng client | `com.webbansach.app` (Android, Java, Retrofit 2 + OkHttp 4) |
| Máy chủ phân tích | `WebApp.Api` (ASP.NET Core, .NET 8, EF Core, SQL Server) |
| Phân vùng phụ trách | Trần Duy Long — `ui/auth_long` |
| Ngày lập | 23/11/2026 |
| Phạm vi đọc mã | `WebApp.Api/**`, `WebApp.Shared/**`, `app/src/main/java/com/webbansach/app/core/**` |
| Phương pháp | Đọc mã nguồn trực tiếp trên đĩa, đối chiếu entity — configuration — migration snapshot — controller — service |
| Quy ước trích dẫn | `TenFile.cs:soDong` (số dòng tính từ 1, theo đúng tệp đang lưu trên đĩa) |

> **Nguyên tắc của tài liệu:** mọi nhận định về hành vi hệ thống đều phải truy vết được về một dòng mã cụ thể. Khi tài liệu nêu "rủi ro" hoặc "điểm lệch", đó là kết luận suy ra từ chính dòng mã được trích dẫn, không phải giả định.

---

## MỤC LỤC

1. Chương 1 — Bản đồ phạm vi: 5 màn hình ánh xạ tới endpoint, service và bảng dữ liệu
2. Chương 2 — Schema cơ sở dữ liệu và tính toàn vẹn dữ liệu
3. Chương 3 — Luồng request từ Android tới API và response trả về
4. Chương 4 — Cơ chế JWT, vòng đời phiên và phân tích từng dòng `JwtTokenService`
5. Chương 5 — Đánh giá bảo mật: 20 phát hiện kèm mức độ và cách khắc phục
6. Chương 6 — Ma trận truy vết, kịch bản kiểm thử bảo mật và câu lệnh SQL kiểm tra
7. Phụ lục A — Danh mục toàn bộ file và dòng đã tham chiếu
8. Phụ lục B — Thuật ngữ và bảng tra nhanh mã lỗi HTTP

---

# Chương 1 — BẢN ĐỒ PHẠM VI

## 1.1. Năm màn hình và phần backend tương ứng

Phân hệ của Trần Duy Long gồm 5 màn hình. Mỗi màn hình chỉ gọi một tập endpoint hữu hạn, và mỗi endpoint chỉ chạm một tập bảng hữu hạn. Bảng dưới đây là "bản đồ phạm vi" dùng để giới hạn phạm vi đọc mã: mọi thứ nằm ngoài bảng này không thuộc trách nhiệm của phân hệ.

| Màn hình | Activity Android | Endpoint được gọi | Controller | Service xử lý | Bảng dữ liệu chính |
|---|---|---|---|---|---|
| MH01 — Splash | `SplashActivity` | `GET /api/Auth/me` (kèm refresh ngầm khi 401) | `AuthController.GetCurrentUser` | `CustomerAuthService.GetCurrentUserAsync` | `Users`, `UserRoles`, `Roles`, `RefreshTokens` |
| MH02 — Đăng nhập | `LoginActivity` | `POST /api/Auth/mobile-login`; `POST /api/Auth/refresh-token`; `POST /api/Auth/revoke-token` | `AuthController` | `CustomerAuthService` | `Users`, `RefreshTokens` |
| MH03 — Đăng ký | `RegisterActivity` | `POST /api/Auth/register` | `AuthController.Register` | `CustomerAuthService.RegisterCustomerAsync` | `Users`, `UserRoles`, `Roles`, `RefreshTokens` |
| MH10 — Tài khoản | `ProfileActivity` | `GET /api/Auth/me`; `PUT /api/Auth/profile`; `PUT /api/Auth/change-password`; `POST /api/Auth/revoke-token` | `AuthController` | `CustomerAuthService` | `Users`, `RefreshTokens`, `UserRoles` |
| MH13 — Đổi trả | `ReturnOrderActivity` | `GET /api/orders/{id}`; `POST /api/ReturnRequests`; `GET /api/ReturnRequests/my-returns` | `OrdersController`, `ReturnRequestsController` | `CustomerOrderService`, `CustomerReturnService` | `Orders`, `OrderItems`, `Products`, `ReturnRequests`, `Users` |

Hai màn hình `AddressListActivity` (MH11) và `OrderHistoryActivity` (MH12) là điểm điều hướng ra khỏi MH10 nhưng thuộc phân vùng của thành viên khác. Tài liệu này chỉ mô tả hợp đồng chuyển màn hình, không phân tích nghiệp vụ bên trong hai màn hình đó.

## 1.2. Kiến trúc tổng thể của một request

```
┌──────────────────────────────────────────────────────────────────────────────┐
│ ANDROID (com.webbansach.app)                                                 │
│  Activity ──► ApiClient.getApi() ──► Retrofit ──► OkHttp                     │
│                                          │                                   │
│                       AuthInterceptor ───┤ gắn Authorization: Bearer <AT>    │
│                       HttpLogging(BODY) ─┤ log toàn bộ request/response      │
│                       TokenAuthenticator ┘ nhận 401 → gọi refresh-token      │
│  TokenManager (SharedPreferences) ◄──── lưu AT/RT/user info                  │
└───────────────────────────────────┬──────────────────────────────────────────┘
                                    │ HTTPS 10.0.2.2:7188
                                    ▼
┌──────────────────────────────────────────────────────────────────────────────┐
│ WEBAPP.API (ASP.NET Core)                                                    │
│  Kestrel ─► HttpsRedirection ─► StaticFiles ─► Routing ─► CORS               │
│        ─► Authentication (PolicyScheme: Bearer hay Cookie)                   │
│        ─► Authorization (FallbackPolicy: bắt buộc đăng nhập)                 │
│        ─► Antiforgery ─► Controller ─► Service ─► EF Core ─► SQL Server      │
│                                    │                                         │
│                                    └─► ApiResponse<T> (JSON, camelCase)      │
└──────────────────────────────────────────────────────────────────────────────┘
```

Nguồn: `WebApp.Api/Program.cs:272-302` (thứ tự middleware), `app/src/main/java/com/webbansach/app/core/network/ApiClient.java:48-75` (chuỗi interceptor).

## 1.3. Danh mục file trọng yếu

| File | Số dòng | Vai trò trong phạm vi 5 màn hình |
|---|---|---|
| `WebApp.Api/Program.cs` | 304 | Cấu hình toàn bộ pipeline, Identity, Cookie, JWT, CORS, DI |
| `WebApp.Api/Services/Implementations/JwtTokenService.cs` | 120 | Sinh Access Token, Refresh Token, đọc claim từ token hết hạn |
| `WebApp.Api/Services/Implementations/CustomerAuthService.cs` | 575 | Toàn bộ nghiệp vụ đăng nhập, đăng ký, hồ sơ, đổi mật khẩu, thu hồi token |
| `WebApp.Api/Controllers/Customer/AuthController.cs` | 264 | 9 endpoint xác thực và hồ sơ |
| `WebApp.Api/Controllers/Customer/ReturnRequestsController.cs` | 78 | 2 endpoint đổi trả |
| `WebApp.Api/Controllers/Customer/OrdersController.cs` | 110 | 5 endpoint đơn hàng (MH13 dùng `GET /{id}`) |
| `WebApp.Api/Services/Implementations/CustomerReturnService.cs` | 253 | Nghiệp vụ tạo phiếu trả và liệt kê phiếu trả |
| `WebApp.Api/Services/Implementations/CustomerOrderService.cs` | ~430 | Truy vấn chi tiết đơn hàng cho MH13 |
| `WebApp.Api/Data/AppDbContext.cs` | 101 | 27 `DbSet` nghiệp vụ + 7 bảng Identity |
| `WebApp.Api/Data/Configurations/*.cs` | 31 file | Ánh xạ cột, độ dài, khóa ngoại, index |
| `WebApp.Shared/Dtos/Common/AuthResponseDto.cs` | 21 | Hợp đồng JSON trả về cho mọi màn hình |
| `WebApp.Shared/Validations/**` | 48 file | FluentValidation dùng chung Web và Mobile |
| `WebApp.Api/Utilities/JwtSettings.cs` | 14 | Kiểu cấu hình JWT |

## 1.4. Ba tầng bảo vệ của một endpoint

Mọi endpoint trong phạm vi đều chịu ba tầng kiểm soát độc lập. Việc hiểu đúng ba tầng này là điều kiện để đọc các chương sau.

| Tầng | Cơ chế | Nguồn | Hệ quả |
|---|---|---|---|
| Tầng 1 — Xác thực | `SmartAuthScheme` chọn JWT hoặc Cookie theo request | `Program.cs:156-183` | Android đi nhánh JWT; Blazor đi nhánh Cookie |
| Tầng 2 — Phân quyền | Fallback policy bắt buộc `RequireAuthenticatedUser()` | `Program.cs:25-28` | Endpoint không gắn `[AllowAnonymous]` mặc định phải đăng nhập |
| Tầng 3 — Sở hữu dữ liệu | Service luôn thêm điều kiện `UserId == userId` vào truy vấn | `CustomerReturnService.cs:33`, `CustomerOrderService.cs:308` | Người dùng A không đọc được đơn của người dùng B dù đã đăng nhập |

Điểm quan trọng: tầng 3 là tầng duy nhất chống được lỗi IDOR (Insecure Direct Object Reference). Nếu một service quên điều kiện `UserId`, fallback policy vẫn cho request đi qua vì người tấn công "đã đăng nhập hợp lệ". Vì vậy Chương 3 sẽ kiểm tra từng truy vấn có điều kiện sở hữu hay không.

---

# Chương 2 — SCHEMA CƠ SỞ DỮ LIỆU VÀ TÍNH TOÀN VẸN

## 2.1. Tổng quan

`AppDbContext` kế thừa `IdentityDbContext<User, Role, string>` (`AppDbContext.cs:10`), nghĩa là khóa chính của người dùng là `string` (GUID do Identity sinh), không phải `int`. Đây là quyết định schema quan trọng nhất vì nó lan xuống toàn bộ khóa ngoại: `Orders.UserId`, `RefreshTokens.UserId`, `ReturnRequests.CustomerId`, `CustomerAddresses.UserId` đều là `nvarchar(450)`.

Có 34 bảng vật lý:

- 7 bảng Identity: `Users`, `Roles`, `UserRoles`, `UserClaims`, `UserLogins`, `UserTokens`, `RoleClaims` (`AppDbContext.cs:78-97`).
- 27 bảng nghiệp vụ khai báo từ `AppDbContext.cs:19-71`.
- Trong phạm vi 5 màn hình, 12 bảng là bắt buộc phải hiểu: `Users`, `Roles`, `UserRoles`, `RefreshTokens`, `CustomerAddresses`, `Orders`, `OrderItems`, `Products`, `ProductImages`, `Shipments`, `ShippingProviders`, `ReturnRequests`.
- 2 bảng phụ trợ ảnh hưởng gián tiếp: `Coupons` (giảm giá trên đơn) và `Carts`/`CartItems` (nguồn dữ liệu sinh đơn).

## 2.2. Sơ đồ quan hệ (ERD) rút gọn cho phạm vi 5 màn hình

```
                         ┌─────────────────────────────┐
                         │ Users                       │
                         │ PK Id            nvarchar(450)
                         │    UserName/Email (unique)  │
                         │    PasswordHash             │
                         │    SecurityStamp            │
                         │    FullName, AvatarUrl      │
                         │    PhoneNumber, Address     │
                         │    DateOfBirth, IsActive    │
                         └──┬───────┬───────┬───────┬──┘
                            │1      │1      │1      │1
              ┌─────────────┘       │       │       └──────────────┐
              │N                    │N      │N                     │N
   ┌──────────▼─────────┐  ┌────────▼─────┐ │        ┌─────────────▼──────────┐
   │ RefreshTokens      │  │ Orders       │ │        │ ReturnRequests         │
   │ PK Id int          │  │ PK OrderId   │ │        │ PK ReturnRequestId     │
   │ FK UserId          │  │ FK UserId    │ │        │ FK OrderId  (UNIQUE)   │
   │ Token (UNIQUE)     │  │ OrderCode UQ │ │        │ FK CustomerId          │
   │ JwtId              │  │ Status 0..5  │ │        │ FK HandledByEmployeeId │
   │ ExpiresAt/RevokedAt│  │ TotalAmount  │ │        │ Status 0..4            │
   └────────────────────┘  └───┬──────┬───┘ │        │ RefundAmount           │
                               │1     │1   │        │ ProofImageUrl          │
                     ┌─────────▼──┐ ┌─▼──────────┐ │        └────────────▲───────────┘
                     │ OrderItems │ │ Shipments  │ │                     │1
                     │ PK Id      │ │ PK Id      │ │                     │
                     │ FK OrderId │ │ FK OrderId │ │        (1 đơn chỉ có tối đa 1 phiếu trả)
                     │ FK Product │ │   UNIQUE   │ │
                     │ Quantity   │ │ FK Provider│ │
                     │ UnitPrice  │ └─────┬──────┘ │
                     └─────┬──────┘       │N       │
                           │N             │        │
                     ┌─────▼──────────────▼──┐     │
                     │ Products              │     │
                     │ PK ProductId          │     │
                     │ Title, Price, Stock   │     │
                     │ MainImageUrl          │     │
                     └─────┬─────────────────┘     │
                           │1                      │
                     ┌─────▼──────────────┐        │
                     │ ProductImages      │        │
                     │ PK ImageId         │        │
                     │ FK ProductId       │        │
                     └────────────────────┘        │
                                                   │
   ┌──────────────────────────┐                    │
   │ CustomerAddresses        │   (sổ địa chỉ,     │
   │ PK AddressId             │    MH11 dùng,      │
   │ FK UserId                │    MH10 chỉ điều   │
   │ IsDefault                │    hướng sang)     │
   └──────────────────────────┘                    │
```

Ghi chú sơ đồ: quan hệ `Orders 1—1 ReturnRequests` được bảo đảm bằng unique index trên `ReturnRequests.OrderId` (`ReturnRequestConfig.cs:13`), không chỉ bằng logic nghiệp vụ. Đây là điểm mạnh của schema: tầng dữ liệu tự chặn trường hợp một đơn bị tạo hai phiếu trả.

## 2.3. Chi tiết từng bảng

### 2.3.1. Bảng `Users`

**Mục đích:** lưu tài khoản khách hàng và nhân viên. Khách hàng và nhân viên dùng chung bảng, phân biệt bằng bảng `UserRoles`.

**Kế thừa:** `User : IdentityUser` (`Entities/User.cs:7`). Do đó các cột `Id`, `UserName`, `NormalizedUserName`, `Email`, `NormalizedEmail`, `EmailConfirmed`, `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, `PhoneNumber`, `PhoneNumberConfirmed`, `TwoFactorEnabled`, `LockoutEnd`, `LockoutEnabled`, `AccessFailedCount` do Identity định nghĩa, không khai báo lại trong entity.

| Cột nghiệp vụ | Kiểu | Ràng buộc | Ý nghĩa | Nguồn |
|---|---|---|---|---|
| `Id` | `nvarchar(450)` | PK `PK__Users__3214EC07B299B008` | Khóa chính GUID dạng chuỗi | `UserConfig.cs:11` |
| `FullName` | `nvarchar(150)` | NOT NULL, tối đa 150 | Họ tên hiển thị | `User.cs:10`, `UserConfig.cs:17` |
| `AvatarUrl` | `nvarchar(500)` | NULL | Đường dẫn tương đối `/images/avatars/...` | `User.cs:11`, `UserConfig.cs:14` |
| `DateOfBirth` | `datetime2` | NULL | Ngày sinh, lưu UTC | `User.cs:12` |
| `Address` | `nvarchar(300)` | NULL | Địa chỉ mặc định dạng văn bản tự do | `User.cs:13`, `UserConfig.cs:13` |
| `IsActive` | `bit` | DEFAULT 1 | Cờ khóa tài khoản | `User.cs:14`, `UserConfig.cs:18` |
| `CreatedAt` | `datetime2` | DEFAULT `getutcdate()` | Thời điểm tạo | `User.cs:15`, `UserConfig.cs:15` |
| `LastLoginAt` | `datetime2` | NULL | Lần đăng nhập gần nhất | `User.cs:16` |
| `PhoneNumber` | `nvarchar(50)` | NULL | Số điện thoại, dùng để đăng nhập | `UserConfig.cs:22` |
| `LockoutEnabled` | `bit` | DEFAULT 1 | Bật cơ chế khóa tạm | `UserConfig.cs:19` |

**Index do Identity tạo:** `EmailIndex` trên `NormalizedEmail` (không unique) và `UserNameIndex` unique trên `NormalizedUserName`. Vì `UserName` được gán bằng `Email` trong `User.CreateCustomer` (`User.cs:66`), unique index này là lớp bảo vệ cuối cùng chống trùng email ngay cả khi hai request đăng ký chạy song song.

**Hành vi miền (rich domain):**

- `EnsureCanLogin()` (`User.cs:75-88`): chặn tài khoản `IsActive = false`; chặn tài khoản đang bị lockout và trả về số phút còn lại.
- `RecordLoginSuccess()` (`User.cs:90-94`): gọi lại `EnsureCanLogin()` rồi cập nhật `LastLoginAt`. Việc gọi lại là phòng thủ kép, vì service đã gọi `EnsureCanLogin()` trước đó.
- `UpdateProfile()` (`User.cs:106-114`): chỉ cập nhật `FullName`, `Address`, `DateOfBirth`. **Không** cập nhật `PhoneNumber`, `Gender`, `AvatarUrl`.
- `UpdateAvatar()` (`User.cs:116-119`): tách riêng khỏi hồ sơ để service kiểm soát việc ghi file.

### 2.3.2. Bảng `Roles` và `UserRoles`

| Bảng | Cột | Ràng buộc | Nguồn |
|---|---|---|---|
| `Roles` | `Id`, `Name`, `NormalizedName`, `ConcurrencyStamp`, `Description` | PK `Id`; `Description` không giới hạn độ dài | `Entities/Role.cs:7-10`, `RoleConfig.cs` |
| `UserRoles` | `UserId`, `RoleId` | PK tổ hợp; FK tới `Users` và `Roles` | `AppDbContext.cs:88-91` |

Vai trò dùng trong phạm vi này: `"Customer"`, được gán khi đăng ký tại `CustomerAuthService.cs:244-248`. Chuỗi `"Customer"` là hằng cục bộ, không có enum hay const dùng chung — nếu đổi tên role trong seed mà quên đổi chuỗi này, người dùng mới sẽ không có role và các kiểm tra `[Authorize(Roles="Customer")]` (nếu thêm sau này) sẽ thất bại âm thầm.

### 2.3.3. Bảng `RefreshTokens`

**Mục đích:** lưu phiên dài hạn của Android. Mỗi lần đăng nhập hoặc refresh thành công sinh một dòng mới.

| Cột | Kiểu | Ràng buộc | Ý nghĩa | Nguồn |
|---|---|---|---|---|
| `Id` | `int` | PK, identity | Khóa kỹ thuật | `RefreshToken.cs:10` |
| `UserId` | `nvarchar(450)` | NOT NULL, FK `Users` | Chủ phiên | `RefreshToken.cs:11`, `RefreshTokenConfig.cs:45-48` |
| `Token` | `nvarchar(500)` | NOT NULL, **UNIQUE** | Chuỗi 64 byte ngẫu nhiên mã hóa Base64 | `RefreshToken.cs:12`, `RefreshTokenConfig.cs:15-17`, `:41-42` |
| `JwtId` | `nvarchar(128)` | NOT NULL | Khớp claim `jti` của Access Token | `RefreshToken.cs:13`, `RefreshTokenConfig.cs:19-21` |
| `CreatedAt` | `datetime2` | DEFAULT `getutcdate()` | Thời điểm phát hành | `RefreshToken.cs:14`, `RefreshTokenConfig.cs:23-24` |
| `ExpiresAt` | `datetime2` | NOT NULL | Hạn tuyệt đối | `RefreshToken.cs:15`, `RefreshTokenConfig.cs:26-27` |
| `RevokedAt` | `datetime2` | NULL | Thời điểm thu hồi | `RefreshToken.cs:16` |
| `ReplacedByToken` | `nvarchar(500)` | NULL | Token kế nhiệm khi rotation | `RefreshToken.cs:17`, `RefreshTokenConfig.cs:29-30` |
| `DeviceInfo` | `nvarchar(250)` | NULL | User-Agent của thiết bị | `RefreshToken.cs:18`, `RefreshTokenConfig.cs:32-33` |

**Thuộc tính tính toán:** `IsExpired`, `IsRevoked`, `IsActive` (`RefreshToken.cs:24-26`) được EF bỏ qua khi map (`RefreshTokenConfig.cs:36-38`). Chúng chỉ tồn tại trong bộ nhớ, không có cột tương ứng.

**Hành vi:** `Create(...)` kiểm tra 4 điều kiện tiền đề (`RefreshToken.cs:38-45`), trong đó `expiresAt <= DateTime.UtcNow` bị chặn. `Revoke(...)` idempotent: nếu đã thu hồi thì trả về ngay (`RefreshToken.cs:61-68`).

**Điểm mạnh:** unique index trên `Token` biến va chạm ngẫu nhiên thành lỗi DB thay vì hai phiên trùng. **Điểm yếu:** token lưu dạng plaintext; xem phát hiện S-02 ở Chương 5.

### 2.3.4. Bảng `CustomerAddresses`

| Cột | Kiểu | Ràng buộc | Nguồn |
|---|---|---|---|
| `AddressId` | `int` | PK | `CustomerAddress.cs:8` |
| `UserId` | `nvarchar(450)` | NOT NULL, FK `Users` | `CustomerAddress.cs:10`, `CustomerAddressConfig.cs:21-23` |
| `ReceiverName` | `nvarchar(150)` | NOT NULL | `CustomerAddress.cs:12`, `CustomerAddressConfig.cs:16` |
| `ReceiverPhone` | `nvarchar(50)` | NOT NULL | `CustomerAddress.cs:14`, `CustomerAddressConfig.cs:17` |
| `Province` | `nvarchar(100)` | NOT NULL | `CustomerAddress.cs:16`, `CustomerAddressConfig.cs:15` |
| `District` | `nvarchar(100)` | NOT NULL | `CustomerAddress.cs:18`, `CustomerAddressConfig.cs:14` |
| `Ward` | `nvarchar(100)` | NOT NULL | `CustomerAddress.cs:20`, `CustomerAddressConfig.cs:19` |
| `DetailAddress` | `nvarchar(300)` | NOT NULL | `CustomerAddress.cs:22`, `CustomerAddressConfig.cs:13` |
| `IsDefault` | `bit` | NOT NULL | `CustomerAddress.cs:24` |

**Phân tích toàn vẹn:** schema **không** có unique index bảo đảm "mỗi người dùng chỉ có tối đa một địa chỉ mặc định". Quy tắc `IsDefault` chỉ được giữ bởi service `CustomerAddressService`. Nếu service có lỗi hoặc có hai request đồng thời, dữ liệu có thể có hai dòng `IsDefault = 1`. Đây là điểm cần bổ sung filtered unique index `WHERE IsDefault = 1` nếu muốn ràng buộc ở tầng DB.

### 2.3.5. Bảng `Orders`

| Cột | Kiểu | Ràng buộc | Ý nghĩa | Nguồn |
|---|---|---|---|---|
| `OrderId` | `int` | PK, identity | Khóa chính | `Order.cs:8`, `OrderConfig.cs:11` |
| `OrderCode` | `nvarchar(50)` | NOT NULL, **UNIQUE** | Mã đơn hiển thị cho khách | `Order.cs:10`, `OrderConfig.cs:13`, `:17` |
| `UserId` | `nvarchar(450)` | NOT NULL, FK `Users` | Chủ đơn | `Order.cs:12`, `OrderConfig.cs:25-30` |
| `OrderDate` | `datetime2` | DEFAULT `getutcdate()` | Ngày đặt | `Order.cs:14`, `OrderConfig.cs:18` |
| `Status` | `int` | NOT NULL | 0 Pending … 5 Returned | `Order.cs:16`, `Enums/OrderStatus.cs:7-26` |
| `PaymentMethod` | `int` | NOT NULL | 0 COD, 1 VNPAY, 2 Momo, 3 Bank | `Order.cs:18`, `Enums/PaymentMethod.cs:6-19` |
| `IsPaid` | `bit` | NOT NULL | Đã thanh toán chưa | `Order.cs:20` |
| `ReceiverName` | `nvarchar(150)` | NOT NULL | Tên người nhận | `Order.cs:22`, `OrderConfig.cs:19` |
| `ReceiverPhone` | `nvarchar(50)` | NOT NULL | SĐT người nhận | `Order.cs:24`, `OrderConfig.cs:20` |
| `ShippingAddress` | `nvarchar(500)` | NOT NULL | Địa chỉ giao | `Order.cs:26`, `OrderConfig.cs:21` |
| `SubTotal` | `decimal(18,2)` | NOT NULL | Tổng trước giảm giá | `Order.cs:28`, `OrderConfig.cs:23` |
| `ShippingFee` | `decimal(18,2)` | NOT NULL | Phí vận chuyển | `Order.cs:30`, `OrderConfig.cs:22` |
| `DiscountAmount` | `decimal(18,2)` | NOT NULL | Giảm giá | `Order.cs:32`, `OrderConfig.cs:15` |
| `TotalAmount` | `decimal(18,2)` | NOT NULL | Tổng phải trả | `Order.cs:34`, `OrderConfig.cs:24` |
| `Notes` | `nvarchar(500)` | NULL | Ghi chú, nơi service ghi lý do hủy | `Order.cs:36`, `OrderConfig.cs:16` |

**Quan hệ:** `Order 1—N OrderItem` (`Order.cs:38`), `Order 1—1 Shipment` (`Order.cs:42`), `Order 1—0..1 ReturnRequest` (`Order.cs:40`).

**Phân tích toàn vẹn:** `Status` là `int` tự do, không có CHECK constraint. Một lỗi lập trình có thể ghi `Status = 99` mà DB không chặn. Tương tự `PaymentMethod`. Đây là rủi ro trung bình, được giảm thiểu bởi việc mọi chỗ ghi đều dùng `(int)OrderStatus.X`, nhưng không được DB bảo đảm.

### 2.3.6. Bảng `OrderItems`

| Cột | Kiểu | Ràng buộc | Nguồn |
|---|---|---|---|
| `OrderItemId` | `int` | PK | `OrderItem.cs:8`, `OrderItemConfig.cs:11` |
| `OrderId` | `int` | NOT NULL, FK `Orders`, cascade mặc định | `OrderItem.cs:10`, `OrderItemConfig.cs:15-17` |
| `ProductId` | `int` | NOT NULL, FK `Products`, `ClientSetNull` | `OrderItem.cs:12`, `OrderItemConfig.cs:19-22` |
| `Quantity` | `int` | NOT NULL | `OrderItem.cs:14` |
| `UnitPrice` | `decimal(18,2)` | NOT NULL | `OrderItem.cs:16`, `OrderItemConfig.cs:13` |

**Điểm quan trọng cho MH13:** `UnitPrice` là **giá tại thời điểm mua**, được chụp lại vào đơn. Khi khách trả hàng, `CustomerReturnService` tính tiền hoàn theo `orderItem.UnitPrice` (`CustomerReturnService.cs:77`), không theo `Product.Price` hiện tại. Đây là quyết định nghiệp vụ đúng: khách được hoàn đúng số tiền đã trả.

**Điểm thiếu:** không có unique index `(OrderId, ProductId)`. Nếu giỏ hàng cho phép thêm cùng một sản phẩm thành hai dòng, đơn sẽ có hai `OrderItem` cùng `ProductId`. Khi đó `CustomerReturnService.cs:61` dùng `FirstOrDefault` sẽ chỉ tính tiền cho dòng đầu tiên, trong khi `dto.Items` chỉ có một dòng cho `ProductId` đó — tiền hoàn bị thiếu. Trong luồng hiện tại, `CheckoutAsync` gộp theo sản phẩm nên rủi ro chưa xảy ra, nhưng đây là giả định ngầm cần ghi nhận.

### 2.3.7. Bảng `Products` và `ProductImages`

| Bảng | Cột chính | Ràng buộc | Nguồn |
|---|---|---|---|
| `Products` | `ProductId` (PK), `Title` 255, `Description`, `Price` decimal(18,2), `DiscountPercent` decimal(5,2), `StockQuantity`, `MainImageUrl` 500, `CategoryId`, `AuthorId`, `PublisherId`, `IsActive`, `CreatedAt`, `UpdatedAt` | 3 FK; 3 filtered index `WHERE IsActive = 1` trên `CategoryId`, `Price`, `CreatedAt` | `Product.cs:6-53`, `ProductConfig.cs:11-47` |
| `ProductImages` | `ImageId` (PK), `ProductId` (FK), `ImageUrl` 500, `DisplayOrder` | FK cascade mặc định | `ProductImage.cs:6-17`, `ProductImageConfig.cs:11-17` |

**Phân tích:** `MainImageUrl` là ảnh bìa dùng cho danh sách và cho `OrderItemDto.ImageUrl` (`CustomerOrderService.cs:318`). `ProductImages` là gallery nhiều ảnh, không tham gia vào MH13. Filtered index `WHERE IsActive = 1` giúp truy vấn catalog nhanh nhưng không giúp truy vấn theo `ProductId` trong `OrderItems` (đã có PK).

### 2.3.8. Bảng `Shipments` và `ShippingProviders`

| Bảng | Cột chính | Ràng buộc | Nguồn |
|---|---|---|---|
| `Shipments` | `ShipmentId` (PK), `OrderId` (FK, **UNIQUE**), `ProviderId` (FK), `TrackingNumber` 100, `ShippingStatus` 50 default `WaitingForPickup`, `EstimatedDeliveryDate`, `ActualDeliveryDate`, `ProcessedByEmployeeId`, `CreatedAt` | 1 đơn ↔ tối đa 1 shipment | `Shipment.cs:6-31`, `ShipmentConfig.cs:11-33` |
| `ShippingProviders` | `ProviderId` (PK), `ProviderName`, `ContactPhone`, `IsActive` | — | `ShippingProvider.cs:6-19` |

**Vai trò trong MH13:** `GET /api/orders/{id}` trả `TrackingNumber` và `ShippingProviderName` (`OrderDto.cs:21-22`), được lấy qua `Include(o => o.Shipment).ThenInclude(s => s.Provider)` (`CustomerOrderService.cs:306-307`). Nếu đơn chưa có shipment, hai trường này là `null` — Android phải chịu được `null`, không được gọi `.toString()` trực tiếp.

### 2.3.9. Bảng `ReturnRequests`

**Mục đích:** lưu phiếu yêu cầu đổi trả, là bảng trung tâm của MH13.

| Cột | Kiểu | Ràng buộc | Ý nghĩa | Nguồn |
|---|---|---|---|---|
| `ReturnRequestId` | `int` | PK, identity | Khóa chính | `ReturnRequest.cs:8`, `ReturnRequestConfig.cs:11` |
| `OrderId` | `int` | NOT NULL, FK `Orders`, **UNIQUE** | Đơn được trả | `ReturnRequest.cs:10`, `ReturnRequestConfig.cs:13`, `:36-39` |
| `CustomerId` | `nvarchar(450)` | NOT NULL, FK `Users` | Người gửi | `ReturnRequest.cs:12`, `ReturnRequestConfig.cs:18`, `:27-30` |
| `Reason` | `nvarchar(1000)` | NOT NULL | Lý do + mô tả + danh sách mặt hàng (service ghép chuỗi) | `ReturnRequest.cs:14`, `ReturnRequestConfig.cs:23` |
| `ProofImageUrl` | `nvarchar(500)` | NULL | Nhiều URL nối bằng `;` | `ReturnRequest.cs:16`, `ReturnRequestConfig.cs:22` |
| `Status` | `int` | NOT NULL | 0 PendingApproval … 4 Rejected | `ReturnRequest.cs:18`, `Enums/ReturnStatus.cs:7-23` |
| `BankName` | `nvarchar(100)` | NULL | Ngân hàng nhận hoàn | `ReturnRequest.cs:20`, `ReturnRequestConfig.cs:17` |
| `BankAccountNumber` | `nvarchar(50)` | NULL | Số tài khoản | `ReturnRequest.cs:22`, `ReturnRequestConfig.cs:16` |
| `BankAccountHolder` | `nvarchar(150)` | NULL | Chủ tài khoản | `ReturnRequest.cs:24`, `ReturnRequestConfig.cs:15` |
| `RefundAmount` | `decimal(18,2)` | NOT NULL | Số tiền hoàn | `ReturnRequest.cs:26`, `ReturnRequestConfig.cs:24` |
| `HandledByEmployeeId` | `nvarchar(450)` | NULL, FK `Users` | Nhân viên xử lý | `ReturnRequest.cs:28`, `ReturnRequestConfig.cs:21` |
| `EmployeeNotes` | `nvarchar(500)` | NULL | Ghi chú nội bộ | `ReturnRequest.cs:30`, `ReturnRequestConfig.cs:20` |
| `RequestedAt` | `datetime2` | DEFAULT `getutcdate()` | Ngày gửi | `ReturnRequest.cs:32`, `ReturnRequestConfig.cs:25` |
| `ProcessedAt` | `datetime2` | NULL | Ngày xử lý xong | `ReturnRequest.cs:34` |

**Hai khóa ngoại tới cùng bảng `Users`:** `CustomerId` trỏ tới `ReturnRequestCustomers`, `HandledByEmployeeId` trỏ tới `ReturnRequestHandledByEmployees` (`ReturnRequestConfig.cs:27-34`). Đây là quan hệ nhiều-nhiều logic qua hai vai trò, được EF phân biệt bằng navigation property tường minh. Nếu khai báo thiếu, EF sẽ báo lỗi "ambiguous relationship" — cấu hình hiện tại đã xử lý đúng.

**Ràng buộc nghiệp vụ ở tầng DB:** unique index `UQ__ReturnRe__C3905BCE83CDF7C2` trên `OrderId` (`ReturnRequestConfig.cs:13`) là lớp chặn cuối cùng cho quy tắc "mỗi đơn chỉ một phiếu trả". Tuy nhiên, khi vi phạm, EF ném `DbUpdateException` và controller không bắt — xem phát hiện S-14.

**Vi phạm chuẩn hóa dữ liệu:** `Reason` chứa lý do + mô tả + danh sách mặt hàng; `ProofImageUrl` chứa nhiều URL. Cả hai là dạng phi chuẩn 1NF. Hệ quả: không thể truy vấn "các phiếu có ảnh" bằng SQL thuần, không thể lọc theo từng mặt hàng trả, và giới hạn 500 ký tự của `ProofImageUrl` là giới hạn cứng cho tổng số ảnh. Trong đồ án, cách lưu này chấp nhận được để giảm số bảng, nhưng cần ghi rõ trong phần hạn chế.

### 2.3.10. Bảng `Coupons` (gián tiếp)

| Cột | Kiểu | Nguồn |
|---|---|---|
| `CouponId` | `int` PK | `Coupon.cs:8` |
| `Code` | `nvarchar` | `Coupon.cs:10` |
| `DiscountAmount` | `decimal` | `Coupon.cs:12` |
| `MinOrderAmount` | `decimal` | `Coupon.cs:14` |
| `StartDate`, `EndDate` | `datetime2` | `Coupon.cs:16-18` |
| `UsageLimit`, `TimesUsed` | `int` | `Coupon.cs:20-22` |
| `IsActive` | `bit` | `Coupon.cs:24` |

Bảng này không được MH13 đọc trực tiếp, nhưng `Orders.DiscountAmount` là kết quả của coupon. Khi tính tiền hoàn, `CustomerReturnService` giới hạn `calculatedRefundAmount <= order.TotalAmount` (`CustomerReturnService.cs:83-86`), nghĩa là tiền hoàn đã bao gồm cả phần giảm giá — khách không được hoàn nhiều hơn số tiền thực trả. Đây là quyết định đúng.

## 2.4. Bảng quan hệ và chính sách xóa

| Quan hệ | Khóa ngoại | Xóa | Hệ quả thực tế | Nguồn |
|---|---|---|---|---|
| `RefreshTokens → Users` | `UserId` | Cascade | Xóa user xóa toàn bộ phiên | `RefreshTokenConfig.cs:45-48` |
| `Orders → Users` | `UserId` | ClientSetNull | Xóa user không xóa đơn; cột `UserId` NOT NULL nên thực tế bị chặn bởi FK | `OrderConfig.cs:27-30` |
| `OrderItems → Orders` | `OrderId` | Cascade (mặc định) | Xóa đơn xóa chi tiết | `OrderItemConfig.cs:15-17` |
| `OrderItems → Products` | `ProductId` | ClientSetNull | Không xóa được sản phẩm đang có trong đơn | `OrderItemConfig.cs:19-22` |
| `Shipments → Orders` | `OrderId` | Cascade (mặc định) | Xóa đơn xóa vận đơn | `ShipmentConfig.cs:22-24` |
| `ReturnRequests → Orders` | `OrderId` | ClientSetNull | 1—1, unique | `ReturnRequestConfig.cs:36-39` |
| `ReturnRequests → Users (Customer)` | `CustomerId` | ClientSetNull | — | `ReturnRequestConfig.cs:27-30` |
| `ReturnRequests → Users (Employee)` | `HandledByEmployeeId` | ClientSetNull | — | `ReturnRequestConfig.cs:32-34` |
| `CustomerAddresses → Users` | `UserId` | Cascade (mặc định) | Xóa user xóa sổ địa chỉ | `CustomerAddressConfig.cs:21-23` |
| `Carts → Users` | `UserId` | Cascade, unique 1—1 | Mỗi user một giỏ | `CartConfig.cs:13`, `:18-20` |
| `CartItems → Carts` | `CartId` | Cascade | — | `CartItemConfig.cs:17-19` |
| `CartItems → Products` | `ProductId` | ClientSetNull | — | `CartItemConfig.cs:21-24` |

**Nhận xét:** việc dùng `ClientSetNull` cho `Orders.UserId` trong khi cột là NOT NULL tạo ra mâu thuẫn cấu hình: EF sẽ tạo FK không có `ON DELETE` và DB sẽ chặn xóa user nếu còn đơn. Đây là hành vi an toàn (không mất dữ liệu kế toán), nhưng không phải "set null" như tên gọi. Cần hiểu đúng để không kỳ vọng sai khi xóa tài khoản: muốn xóa user phải xóa/ẩn danh đơn trước, hoặc chuyển sang soft-delete.

## 2.5. Bất biến dữ liệu (data invariants) và nơi thực thi

| Bất biến | Thực thi ở DB | Thực thi ở service | Đánh giá |
|---|---|---|---|
| Email duy nhất | Unique index `UserNameIndex` trên `NormalizedUserName` | `CustomerAuthService.cs:208-212` kiểm tra trước | Hai lớp, an toàn |
| Số điện thoại duy nhất | **Không có** unique index | `CustomerAuthService.cs:214-221` | Chỉ một lớp; đăng ký song song có thể trùng |
| Mã đơn duy nhất | Unique `OrderCode` | Sinh mã trong `CheckoutAsync` | An toàn |
| Mỗi user một giỏ | Unique `Carts.UserId` | — | An toàn |
| Mỗi đơn một phiếu trả | Unique `ReturnRequests.OrderId` | `CustomerReturnService.cs:47-50` | Hai lớp, nhưng lỗi DB chưa được bắt |
| Mỗi user một địa chỉ mặc định | **Không có** | `CustomerAddressService` | Chỉ một lớp |
| `RefundAmount <= Orders.TotalAmount` | **Không có CHECK** | `CustomerReturnService.cs:83-86` | Chỉ một lớp |
| `Status` thuộc miền hợp lệ | **Không có CHECK** | Quy ước `(int)Enum` | Chỉ quy ước |
| `RefreshToken` duy nhất | Unique index | Sinh ngẫu nhiên 64 byte | An toàn |

## 2.6. Kết luận Chương 2

**Điểm mạnh:**

1. Khóa ngoại được khai báo đầy đủ cho mọi quan hệ quan trọng, có index tự động trên FK.
2. Các quy tắc sống còn được đẩy xuống DB: unique `OrderCode`, unique `ReturnRequests.OrderId`, unique `RefreshTokens.Token`.
3. Tiền tệ dùng `decimal(18,2)` nhất quán, không dùng `float`.
4. Thời gian dùng `datetime2` + `getutcdate()`, tránh lệch múi giờ.
5. Rich domain model ở `User` và `RefreshToken` giữ bất biến ngay trong entity.

**Điểm yếu cần ghi nhận:**

1. `ReturnRequests.Reason` và `ProofImageUrl` phi chuẩn hóa, giới hạn cứng 1000/500 ký tự.
2. Thiếu CHECK constraint cho `Status`, `PaymentMethod`, `RefundAmount`.
3. Thiếu unique cho `Users.PhoneNumber` và `CustomerAddresses.IsDefault`.
4. Không có cột `RowVersion` cho các bảng có tranh chấp (Orders, ReturnRequests, RefreshTokens), nên không phát hiện được ghi đồng thời.
5. Không có soft-delete; xóa user bị chặn bởi đơn hàng.
6. `User` không có cột `Gender` dù DTO `UpdateProfileDto` có trường này — xem phát hiện S-11.
# Chương 3 — LUỒNG REQUEST TỪ ANDROID TỚI API VÀ RESPONSE

## 3.1. Giai đoạn trước khi request rời Android

### 3.1.1. Khởi tạo Retrofit singleton

`ApiClient.getApi(context)` (`ApiClient.java:48-75`) chỉ khởi tạo một lần cho toàn bộ vòng đời ứng dụng. Thứ tự lắp ghép rất quan trọng:

| Dòng | Mã | Ý nghĩa |
|---|---|---|
| 50 | `TokenManager.getInstance(context)` | Lấy singleton đọc/ghi `SharedPreferences` |
| 53-54 | `HttpLoggingInterceptor` + `Level.BODY` | Ghi toàn bộ header, body request và response vào Logcat |
| 57 | `getUnsafeOkHttpClientBuilder()` | Tạo client chấp nhận mọi chứng chỉ SSL |
| 58 | `.addInterceptor(new AuthInterceptor(tokenManager))` | Gắn Bearer token |
| 59 | `.addInterceptor(loggingInterceptor)` | Log sau khi đã gắn token — nghĩa là **token bị log** |
| 60 | `.authenticator(new TokenAuthenticator(context))` | Xử lý 401 |
| 61-63 | timeout 30 giây | Đủ cho upload ảnh Base64 |
| 66-70 | `Retrofit.Builder().baseUrl(Constants.BASE_URL)` | Base URL `https://10.0.2.2:7188/` (`Constants.java:13`) |
| 69 | `GsonConverterFactory.create()` | Gson ánh xạ JSON camelCase sang field Java |

**Hệ quả bảo mật:** vì `loggingInterceptor` được thêm **sau** `AuthInterceptor`, Logcat chứa cả dòng `Authorization: Bearer eyJ...`. Bất kỳ ai có quyền đọc log (máy dev, công cụ debug, hoặc log bị thu thập) đều lấy được Access Token. Đây là phát hiện S-07.

### 3.1.2. Gắn token vào mọi request

`AuthInterceptor.intercept` (`AuthInterceptor.java:28-43`):

| Dòng | Mã | Ý nghĩa |
|---|---|---|
| 29 | `Request originalRequest = chain.request();` | Giữ request gốc |
| 32 | `String token = tokenManager.getAccessToken();` | Đọc Access Token từ bộ nhớ máy |
| 33-35 | nếu token rỗng → `chain.proceed(originalRequest)` | Cho phép gọi endpoint `[AllowAnonymous]` như login/register |
| 38-40 | `.header("Authorization", "Bearer " + token)` | Ghi đè header, không nối thêm |
| 42 | `return chain.proceed(authorizedRequest);` | Chuyển request đã có token xuống tầng mạng |

Điểm cần lưu ý: interceptor **không** kiểm tra token còn hạn hay không. Việc kiểm tra hạn được giao cho server (trả 401) và cho `TokenManager.isAccessTokenExpired()` ở tầng Splash. Đây là thiết kế hợp lý vì server mới là nguồn sự thật.

### 3.1.3. Tự động refresh khi 401

`TokenAuthenticator.authenticate` (`TokenAuthenticator.java:43-98`):

| Dòng | Mã | Ý nghĩa |
|---|---|---|
| 45-48 | `if (responseCount(response) >= 2)` → `navigateToLogin()` | Chống vòng lặp vô hạn: nếu request đã retry 2 lần vẫn 401 thì bỏ |
| 50-51 | đọc `currentAccessToken`, `currentRefreshToken` | Cần cả hai để gọi refresh |
| 54-57 | thiếu refresh token → `navigateToLogin()` | Không thể phục hồi phiên |
| 61 | `ApiClient.getUnsafeOkHttpClientBuilder().build()` | Tạo client **không có Authenticator** để tránh đệ quy |
| 63-67 | Retrofit tạm trỏ `Constants.BASE_URL` | Cùng địa chỉ API |
| 71 | `new RefreshTokenRequestDto(currentAccessToken, currentRefreshToken)` | Server cần Access Token (kể cả đã hết hạn) để đọc `sub` và `jti` |
| 72-73 | `plainApi.refreshToken(requestDto).execute()` | Gọi **đồng bộ**, chạy trên thread của OkHttp |
| 75-78 | kiểm tra `isSuccessful && body.success && body.data != null` | Ba điều kiện thành công |
| 82 | `tokenManager.saveTokens(newAuth.accessToken, newAuth.refreshToken)` | Lưu cặp token mới |
| 83 | `tokenManager.saveUserInfo(newAuth)` | Đồng bộ luôn hồ sơ mới |
| 86-88 | `response.request().newBuilder().header(...)` | Gửi lại request ban đầu với token mới |
| 90-93 | nhánh thất bại → `navigateToLogin()` | Xóa phiên |
| 94-97 | exception → `navigateToLogin()` | Mất mạng cũng phải thoát an toàn |
| 114-125 | `clearTokens()` + `Intent` tới `LoginActivity` với `CLEAR_TASK` | Không để Back quay lại màn hình cũ |

**Điểm mạnh:** xử lý đúng cả ba nhánh (thành công, thất bại nghiệp vụ, lỗi mạng). **Điểm yếu:** `navigateToLogin()` dùng `Class.forName` để tránh phụ thuộc vòng (`:118`), nên lỗi đổi tên class sẽ chỉ in stack trace chứ không lộ ra khi biên dịch.

### 3.1.4. Nơi lưu token

`TokenManager` (`TokenManager.java:17-175`) dùng `SharedPreferences` tên `secure_token_prefs`, chế độ `MODE_PRIVATE` (`:36`). Tên gọi "secure" chỉ mang tính mô tả: dữ liệu không được mã hóa, ai có root hoặc backup được file XML là đọc được token. Xem S-08.

Các khóa lưu: `access_token`, `refresh_token`, `access_token_expiration`, `user_id_str`, `full_name`, `email`, `phone`, `address`, `date_of_birth`, `gender`, `avatar_url` (`:20-30`).

`isLoggedIn()` (`:131-142`) yêu cầu **cả** Access Token (đúng 3 phần ngăn bởi dấu chấm) **và** Refresh Token. Đây là chốt chặn quan trọng: token rỗng hoặc chuỗi rác không được coi là đã đăng nhập.

`isAccessTokenExpired()` (`:148-167`) giải mã phần payload (phần thứ 2) bằng `Base64.URL_SAFE | NO_WRAP | NO_PADDING`, đọc claim `exp`, trừ hao 15 giây (`:163`). Hàm này **không kiểm tra chữ ký** — đúng mục đích, vì nó chỉ dùng để quyết định có nên refresh sớm, không dùng để tin dữ liệu.

## 3.2. Pipeline middleware trong `Program.cs`

### 3.2.1. Giai đoạn cấu hình (builder)

| Dòng | Mã | Phân tích |
|---|---|---|
| 21 | `WebApplication.CreateBuilder(args)` | Khởi tạo host, đọc `appsettings.json` |
| 25-28 | `AddAuthorizationBuilder().SetFallbackPolicy(RequireAuthenticatedUser())` | **Mọi endpoint mặc định phải đăng nhập**, trừ khi gắn `[AllowAnonymous]`. Đây là lựa chọn "secure by default" |
| 30-31 | `AddDbContext<AppDbContext>(UseSqlServer(...))` | Chuỗi kết nối `DefaultConnection` trỏ `localhost\SQLEXPRESS`, DB `WebBanSachVanHoaTruyenThong` |
| 34-37 | đọc `Cors:AllowedOrigins` | Mặc định `https://localhost:7135`, `https://localhost:7035` |
| 39-48 | `AddCors` policy `AllowBlazorClients` | `AllowAnyHeader`, `AllowAnyMethod`, `AllowCredentials`; origin tường minh nên không vi phạm CORS spec |
| 51-69 | `AddIdentity<User, Role>` | Cấu hình mật khẩu, lockout, email unique |
| 54 | `RequireDigit = true` | Bắt buộc ít nhất một chữ số — Android phải validate đúng điều này trước khi gửi |
| 55-57 | `RequireLowercase/NonAlphanumeric/Uppercase = false` | Chỉ cần chữ số và độ dài |
| 58 | `RequiredLength = 6` | Khớp `RegisterDtoValidator.cs:24` và `ChangePasswordDtoValidator.cs:15` |
| 61-63 | lockout 15 phút, 5 lần sai, áp dụng cho user mới | Chống brute-force nhưng cũng là bề mặt tấn công DoS khóa tài khoản |
| 66 | `RequireUniqueEmail = true` | Identity chuẩn hóa email trước khi so sánh |
| 68-69 | `AddEntityFrameworkStores` + `AddDefaultTokenProviders` | Dùng EF làm store; token provider cho reset password/2FA |
| 72-75 | `SecurityStampValidatorOptions.ValidationInterval = 10 phút` | Mục tiêu: không kiểm tra stamp mỗi request cho Cookie |
| 79-97 | `AddDataProtection().PersistKeysToFileSystem(...)` | Khóa mã hóa cookie lưu `C:\SharedKeys\WebBanSach`, tên ứng dụng `SharedCookieWebBanSach`, bọc DPAPI trên Windows |
| 100-103 | `AddAntiforgery` header `RequestVerificationToken` | Cấu hình nhưng xem phân tích ở 3.2.3 |
| 105-146 | `ConfigureApplicationCookie` | Toàn bộ chính sách cookie |
| 107 | `.WebBanSach.Auth` | Tên cookie dùng chung cho API/Customer/Admin |
| 108 | `HttpOnly = true` | JavaScript không đọc được |
| 109 | `SameSite = Lax` | Chặn cookie trong POST cross-site — giảm CSRF |
| 110 | `SecurePolicy = Always` | Chỉ gửi qua HTTPS |
| 112 | `Path = "/"` | Dùng chung mọi path |
| 114-115 | 7 ngày, sliding | Cookie tự gia hạn khi còn hoạt động |
| 118-122 | `OnRedirectToLogin` → 401 | API không redirect về trang HTML |
| 123-127 | `OnRedirectToAccessDenied` → 403 | — |
| 129-145 | `OnValidatePrincipal` tự viết | Đọc `NameIdentifier`, tìm user trong DB, so `SecurityStamp`; lệch thì `RejectPrincipal()` |
| 148-149 | bind `MailSettings`, `JwtSettings` | `JwtSettings` là POCO 5 thuộc tính |
| 152-154 | `SmartAuthScheme`, đọc `JwtSettings`, `Encoding.UTF8.GetBytes(SecretKey)` | Khóa đối xứng dùng cho cả ký và xác thực |
| 156-161 | `AddAuthentication` đặt `DefaultScheme = SmartAuthScheme` | Mọi lần `[Authorize]` đều đi qua PolicyScheme |
| 162-183 | `AddPolicyScheme` | Bộ chọn động, phân tích ở 3.3 |
| 184-213 | `AddJwtBearer` | Tham số xác thực và event đọc token từ query cho SignalR |
| 215 | `AddControllers()` | Kích hoạt MVC + `[ApiController]` |
| 218-219 | `AddHttpContextAccessor`, `ICurrentUserService` | Cho phép service đọc `ClaimsPrincipal` |
| 222-233 | đăng ký 12 service scoped | `JwtTokenService`, `CustomerAuthService`, `CustomerReturnService`, `CustomerOrderService` … |
| 237 | `IFileStorageService` scoped | Dùng chung instance trong một request |
| 238 | `IEmailSender` transient | — |
| 242 | `AddSignalR()` | Hub cập nhật realtime |
| 245 | `AddValidatorsFromAssemblyContaining<AssemblyMarker>()` | Quét toàn bộ validator trong `WebApp.Shared` |
| 248-253 | `AddHsts` preload, include subdomains, 60 ngày | Chỉ bật ở Production |
| 255-260 | `AddHttpsRedirection` 307, port 7188 | Port hardcode — xem S-17 |
| 262-267 | `AddHttpLogging` ghi `Cookie` và `Set-Cookie` | Chỉ dùng ở Development nhưng vẫn là rủi ro |
| 270 | `AddOpenApi()` | Tài liệu API |

### 3.2.2. Giai đoạn thực thi (app)

| Dòng | Mã | Phân tích |
|---|---|---|
| 272 | `builder.Build()` | Chốt container DI |
| 274-283 | nhánh Development | `UseHttpLogging`, `MapOpenApi`, `MapScalarApiReference`, `UseDeveloperExceptionPage`, seed dữ liệu |
| 276 | `UseHttpLogging()` | Ghi request/response chi tiết, gồm cookie |
| 279 | `UseDeveloperExceptionPage()` | Trả stack trace cho client khi lỗi — **không được bật ở Production** |
| 282 | `DbInitializer.SeedAsync` | Seed role, user mẫu, sản phẩm |
| 284-288 | nhánh Production | `UseHsts()` |
| 290 | `UseHttpsRedirection()` | HTTP → HTTPS 307 |
| 291 | `UseStaticFiles()` | Phục vụ `/images/**` **trước** khi xác thực |
| 292 | `UseRouting()` | Chọn endpoint dựa trên route |
| 294 | `UseCors(policy)` | Áp CORS sau routing để biết endpoint |
| 296 | `UseAuthentication()` | Chạy `SmartAuthScheme`, gán `HttpContext.User` |
| 297 | `UseAuthorization()` | Đánh giá fallback policy và `[Authorize]` |
| 298 | `UseAntiforgery()` | Middleware antiforgery (xem 3.2.3) |
| 300 | `MapControllers()` | ánh xạ attribute routing |
| 301 | `MapHub<UpdateBroadcastHub>("/hubs/updates")` | SignalR |
| 302 | `MapRevalidateStateEndpoints()` | `GET /api/auth/validate-stamps` |

### 3.2.3. Ba điểm cần phân biệt rạch ròi

**(a) `UseStaticFiles()` đứng trước `UseAuthentication()`.** Nghĩa là ảnh đại diện và ảnh minh chứng trả hàng được phục vụ công khai, không cần token. Tên file có GUID nên khó đoán, nhưng đây là "bảo mật bằng sự mờ ám", không phải phân quyền. Xem S-09.

**(b) `UseAntiforgery()` không bảo vệ controller MVC.** Middleware này chỉ kiểm tra các endpoint có metadata antiforgery (minimal API gắn `.RequireAntiforgery()` hoặc form Razor có tag helper). Các action trong `AuthController` không có `[ValidateAntiForgeryToken]`, nên middleware đi qua mà không chặn. Với API JSON, rủi ro CSRF được giảm bởi `SameSite=Lax` (`Program.cs:109`) — cookie không được gửi kèm POST từ site khác — nhưng không được triệt tiêu hoàn toàn. Xem S-12.

**(c) `ValidationMiddleware` tồn tại nhưng không được đăng ký.** `Middlewares/ValidationMiddleware.cs` dài 122 dòng, có logic đọc body và chạy FluentValidation, nhưng `UseCustomValidationMiddleware()` chỉ được khai báo ở `MiddlewareExtensions.cs:5` và **không được gọi** trong `Program.cs`. Do đó validation thực tế do từng controller gọi tay (`AuthController.cs:49`, `:71`, `:102`, `:130`, `:202`, `:231`; `ReturnRequestsController.cs:35`). Đây là mã chết, gây hiểu nhầm cho người đọc và tạo cảm giác an toàn giả.

## 3.3. PolicyScheme: phân biệt Cookie và JWT

### 3.3.1. Luật chọn

`Program.cs:162-183`:

```csharp
options.ForwardDefaultSelector = context =>
{
    var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
    if (!string.IsNullOrEmpty(authHeader) &&
        authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        return JwtBearerDefaults.AuthenticationScheme;

    if (context.Request.Path.StartsWithSegments("/hubs") &&
        context.Request.Query.ContainsKey("access_token"))
        return JwtBearerDefaults.AuthenticationScheme;

    return IdentityConstants.ApplicationScheme;
};
```

| Điều kiện | Scheme được chọn | Đối tượng điển hình |
|---|---|---|
| Header `Authorization` bắt đầu bằng `Bearer ` (không phân biệt hoa thường) | `Bearer` | Android, mọi client gọi API bằng token |
| Path bắt đầu `/hubs` **và** có query `access_token` | `Bearer` | SignalR WebSocket không gửi được header |
| Còn lại | `Identity.Application` (Cookie) | Blazor Server, trình duyệt |

**Thứ tự ưu tiên:** Bearer được kiểm tra trước. Nếu một request vừa có cookie vừa có header Bearer, JWT thắng. Đây là hành vi đúng cho mobile.

**Lỗ hổng tiềm ẩn:** điều kiện chỉ kiểm tra tiền tố `"Bearer "`. Một header `"Bearer "` rỗng (chỉ có khoảng trắng) vẫn chọn JWT, sau đó `JwtBearerHandler` trả 401 thay vì rơi về cookie. Trên thực tế Android không gửi header rỗng, nhưng client lạ có thể gây 401 khó hiểu.

### 3.3.2. Cấu hình `AddJwtBearer`

`Program.cs:184-213`:

| Dòng | Tham số | Giá trị | Ý nghĩa |
|---|---|---|---|
| 188 | `ValidateIssuer` | `true` | Bắt buộc `iss` khớp |
| 189 | `ValidIssuer` | `https://localhost:7188` | Lấy từ `JwtSettings.Issuer` |
| 190 | `ValidateAudience` | `true` | Bắt buộc `aud` khớp |
| 191 | `ValidAudience` | `webbansach-clients` | — |
| 192 | `ValidateIssuerSigningKey` | `true` | Bắt buộc chữ ký hợp lệ |
| 193 | `IssuerSigningKey` | `SymmetricSecurityKey(jwtKeyBytes)` | HS256, khóa đối xứng |
| 194 | `ValidateLifetime` | `true` | Kiểm tra `exp` và `nbf` |
| 195 | `ClockSkew` | `TimeSpan.Zero` | Không nới thời gian — token hết hạn là hết hạn ngay |
| 196 | `NameClaimType` | `ClaimTypes.Name` | `User.Identity.Name` lấy từ claim này |
| 197 | `RoleClaimType` | `ClaimTypes.Role` | `[Authorize(Roles=...)]` hoạt động |
| 202-211 | `OnMessageReceived` | đọc `access_token` từ query nếu path `/hubs` | SignalR |

**Điểm mạnh:** `ClockSkew = Zero` là lựa chọn chặt; nhiều dự án để mặc định 5 phút, khiến token đã hết hạn vẫn dùng được thêm 5 phút.

**Điểm cần biết:** `JwtSecurityTokenHandler` mặc định bật `MapInboundClaims`, nên claim `sub` bị ánh xạ thành `ClaimTypes.NameIdentifier`. Vì token **đã** chứa cả `sub` và `ClaimTypes.NameIdentifier` (`JwtTokenService.cs:39`, `:44`), sau khi map sẽ có **hai** claim cùng loại `nameidentifier` với cùng giá trị. `FindFirstValue` lấy claim đầu tiên nên kết quả không sai, nhưng đây là dấu hiệu cấu hình dư thừa cần dọn.

## 3.4. Xác thực và phân quyền ở tầng controller

### 3.4.1. Fallback policy

`Program.cs:25-28` đặt fallback policy `RequireAuthenticatedUser()`. Hệ quả: bất kỳ action nào **không** có `[AllowAnonymous]` đều yêu cầu `HttpContext.User.Identity.IsAuthenticated == true`, dù không gắn `[Authorize]`.

| Endpoint | Attribute | Tầng bảo vệ thực tế |
|---|---|---|
| `POST /api/Auth/mobile-login` | `[AllowAnonymous]` (`AuthController.cs:68`) | Không cần đăng nhập |
| `POST /api/Auth/register` | `[AllowAnonymous]` (`:92`) | Không cần đăng nhập |
| `POST /api/Auth/refresh-token` | `[AllowAnonymous]` (`:127`) | Không cần đăng nhập, nhưng phải có cặp token hợp lệ |
| `POST /api/Auth/revoke-token` | `[Authorize]` (`:151`) | Cần Access Token còn hạn |
| `GET /api/Auth/me` | không attribute | Fallback policy bắt buộc đăng nhập + kiểm tra `User.Identity` trong thân hàm (`:175-178`) |
| `PUT /api/Auth/profile` | `[Authorize]` (`:199`) | Cần đăng nhập |
| `PUT /api/Auth/change-password` | `[Authorize]` (`:228`) | Cần đăng nhập |
| `POST /api/Auth/logout` | `[Authorize]` (`:257`) | Dùng cho Cookie |
| `POST /api/ReturnRequests` | `[Authorize]` ở class (`ReturnRequestsController.cs:15`) | Cần đăng nhập |
| `GET /api/ReturnRequests/my-returns` | `[Authorize]` ở class | Cần đăng nhập |
| `GET /api/orders/{id}` | `[Authorize]` ở class (`OrdersController.cs:15`) | Cần đăng nhập + điều kiện `UserId` |

**Nhận xét:** việc `GET /api/Auth/me` không gắn `[Authorize]` nhưng vẫn được bảo vệ nhờ fallback policy là **đúng nhưng khó đọc**. Người bảo trì không thấy attribute sẽ tưởng endpoint công khai. Nên gắn `[Authorize]` tường minh để mã tự tài liệu hóa.

### 3.4.2. Lấy `userId` từ claim

Mọi controller trong phạm vi dùng cùng một mẫu:

```csharp
var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
if (string.IsNullOrEmpty(userId))
    return Unauthorized(...);
```

Xuất hiện tại `AuthController.cs:154`, `:180`, `:209`, `:238`; `ReturnRequestsController.cs:42`, `:63`; `OrdersController.cs:46`, `:64`, `:77`, `:95`.

**Điểm mạnh:** không tin bất kỳ `userId` nào do client gửi lên; danh tính lấy từ token đã được xác thực chữ ký.

**Điểm yếu:** lặp lại 10 lần cùng một khối. Có thể gom vào `ICurrentUserService` (đã được đăng ký tại `Program.cs:219`) để giảm sai sót khi thêm endpoint mới.

## 3.5. Năm luồng request tiêu biểu

### 3.5.1. MH02 — Đăng nhập

```
LoginActivity
  └─ ApiClient.getApi(this).mobileLogin(dto)
      └─ POST https://10.0.2.2:7188/api/Auth/mobile-login
          Header: Content-Type: application/json
          Body: { "emailOrPhone": "...", "password": "..." }
              │
              ▼
AuthController.MobileLogin (AuthController.cs:69)
  1. _loginValidator.ValidateAsync(dto)                    (:71)
     - EmailOrPhone NotEmpty                               (CustomerLoginDtoValidator.cs:10-11)
     - Password NotEmpty                                   (:13-14)
  2. deviceInfo = Request.Headers.UserAgent                (:78)
  3. _authService.LoginCustomerJwtAsync(dto, deviceInfo)   (:79)
       ├─ tìm user theo Email HOẶC PhoneNumber             (CustomerAuthService.cs:118-119)
       ├─ user.EnsureCanLogin()                            (:128)
       ├─ CheckPasswordSignInAsync(lockoutOnFailure: true) (:135)
       ├─ nếu lockout → tính số phút còn lại               (:137-145)
       ├─ nếu sai → đếm số lần còn lại                     (:147-157)
       ├─ RecordLoginSuccess + UpdateAsync                 (:160-168)
       ├─ roles = GetRolesAsync                            (:170)
       ├─ GenerateAccessToken                              (:173)
       ├─ GenerateRefreshToken                             (:174)
       ├─ RefreshToken.Create + SaveChanges                (:177-186)
       └─ AuthResponseDto (kèm AT, RT, exp, stamp)         (:188-201)
  4. response.Success ? 200 : 400                          (:80-85)
              │
              ▼
Android: ApiCallback.onSuccess(data, message)
  └─ TokenManager.saveAuthSession(data)
  └─ Intent → HomeActivity (CLEAR_TASK)
```

**Điểm cần kiểm tra khi test:** `CustomerAuthService.cs:175` hardcode `AddDays(14)` thay vì đọc `JwtSettings.RefreshTokenExpirationDays`. Nếu đổi cấu hình thành 7 ngày, DB vẫn ghi 14 ngày. Xem S-16.

### 3.5.2. MH01 — Splash xác thực phiên

```
SplashActivity
  ├─ tokenManager.isLoggedIn()?  (TokenManager.java:131)
  │    ├─ false → LoginActivity
  │    └─ true  → gọi GET /api/Auth/me
  │
  ▼
AuthController.GetCurrentUser (AuthController.cs:173)
  ├─ User.Identity.IsAuthenticated ?                (:175)
  ├─ userId = claim NameIdentifier                  (:180)
  └─ GetCurrentUserAsync(userId)                    (CustomerAuthService.cs:417)
       ├─ FindByIdAsync                             (:419)
       ├─ user == null || !IsActive → fail          (:420-423)
       ├─ GetRolesAsync                             (:425)
       └─ AuthResponseDto KHÔNG có AccessToken      (:427-436)
  │
  ▼
Nếu Access Token hết hạn: JwtBearer trả 401
  └─ TokenAuthenticator gọi refresh-token → lưu token mới → retry /me
```

**Điểm quan trọng:** `GetCurrentUserAsync` trả `AuthResponseDto` với `AccessToken = null`, `RefreshToken = null` vì dùng constructor không truyền hai trường này (`:427-436`). Android phải dùng `saveUserInfo(data)` chứ **không** dùng `saveAuthSession(data)`, nếu không sẽ ghi đè token bằng `null`. Đây là bẫy dễ mắc khi copy code từ LoginActivity sang SplashActivity.

### 3.5.3. MH03 — Đăng ký

```
RegisterActivity
  └─ POST /api/Auth/register
      Body: { fullName, email, phoneNumber, password, confirmPassword, address }
              │
              ▼
AuthController.Register (AuthController.cs:93)
  1. isMobile = UA chứa "okhttp" || "android" || OtpCode rỗng   (:97-99)
  2. Validate; bỏ lỗi OtpCode nếu isMobile                       (:102-106)
  3. RegisterCustomerAsync(dto, isMobile, deviceInfo)            (:114)
       ├─ FindByEmailAsync → trùng email? fail                   (CustomerAuthService.cs:208-212)
       ├─ tìm theo PhoneNumber → trùng? fail                     (:214-221)
       ├─ User.CreateCustomer(email, fullName, phone)            (:226)
       ├─ nếu có Address → UpdateProfile                         (:227-230)
       ├─ CreateAsync(newUser, password)                         (:237)
       ├─ AddToRoleAsync("Customer")                             (:244-248)
       ├─ nếu isMobile → sinh AT + RT + lưu RefreshTokens        (:252-285)
       └─ nếu không → WriteAuthCookieAsync                       (:286-302)
```

**Lỗ hổng nghiệp vụ:** điều kiện `string.IsNullOrWhiteSpace(dto.OtpCode)` (`AuthController.cs:99`) khiến **mọi** request không gửi OTP đều được coi là mobile, kể cả request từ trình duyệt. Nghĩa là cơ chế OTP của Web bị vô hiệu hóa bằng cách bỏ trống trường. Xem S-05.

### 3.5.4. MH10 — Hồ sơ, đổi mật khẩu, đăng xuất

**Lấy hồ sơ:** giống MH01, `GET /api/Auth/me`.

**Cập nhật hồ sơ:**

```
PUT /api/Auth/profile
Body: { fullName, phoneNumber, dateOfBirth, address, avatarBase64, avatarFileName }
  ▼
AuthController.UpdateProfile (:200)
  ├─ _updateProfileValidator.ValidateAsync                    (:202)
  │    ├─ FullName NotEmpty, max 150                          (UpdateProfileDtoValidator.cs:13-15)
  │    ├─ DateOfBirth < UtcNow nếu có                         (:17-19)
  │    ├─ PhoneNumber khớp ^0\d{9}$ nếu có                    (:21-25)
  │    └─ AvatarBase64 <= 5MB và đúng magic bytes             (:28-34)
  ├─ userId từ claim                                          (:209)
  └─ UpdateProfileAsync(userId, dto)                          (CustomerAuthService.cs:441)
       ├─ tìm user, kiểm IsActive                             (:443-447)
       ├─ user.UpdateProfile(fullName, address, dob)          (:451)
       ├─ nếu có AvatarBase64:
       │    ├─ bỏ tiền tố data URI                            (:461-465)
       │    ├─ Convert.FromBase64String                       (:469)
       │    ├─ nếu <= 5MB → tạo tên avatar_{id}_{guid}.jpg    (:470-472)
       │    ├─ xóa avatar cũ nếu tồn tại                      (:480-487)
       │    ├─ ghi file vào wwwroot/images/avatars            (:489-490)
       │    └─ user.UpdateAvatar(...)                         (:491)
       ├─ UpdateAsync(user)                                   (:500)
       └─ trả AuthResponseDto mới                             (:509-520)
```

**Ba điểm lệch cần ghi nhận:**

1. `dto.PhoneNumber` được validate nhưng **không được gán** vào `user.PhoneNumber`. `User.UpdateProfile` chỉ nhận 3 tham số (`User.cs:106`). Android sửa số điện thoại sẽ thấy API trả thành công nhưng số cũ vẫn còn. Xem S-11.
2. `dto.Gender` có trong `AuthResponseDto` (`AuthResponseDto.cs:19`) và `UpdateProfileDto` constructor (`UpdateProfileDto.cs:25`) nhưng entity `User` không có cột `Gender`; giá trị bị bỏ im lặng.
3. Khối `try/catch` quanh phần lưu avatar (`CustomerAuthService.cs:467-497`) bắt **mọi** exception và không trả lỗi. Nếu ảnh hỏng, hồ sơ vẫn cập nhật, avatar không đổi, người dùng không biết.

**Đổi mật khẩu:**

```
PUT /api/Auth/change-password
Body: { currentPassword, newPassword, confirmNewPassword }
  ▼
AuthController.ChangePassword (:229)
  ├─ validator: NotEmpty, min 6, new != current, confirm == new   (ChangePasswordDtoValidator.cs:10-20)
  └─ ChangePasswordAsync(userId, dto)                             (CustomerAuthService.cs:523)
       ├─ FindByIdAsync + IsActive                                (:525-529)
       ├─ ChangePasswordAsync(user, current, new)                 (:531)
       ├─ nếu fail → 400 kèm lỗi Identity                         (:532-536)
       └─ UpdateSecurityStampAsync(user)                          (:538)
```

`ChangePasswordAsync` của Identity đã cập nhật `SecurityStamp` bên trong (`UpdatePasswordHash` gọi `UpdateSecurityStampInternal`). Lời gọi thêm ở `:538` là lớp bảo hiểm thứ hai, không sai nhưng dư thừa. Tác dụng thực tế: mọi Refresh Token cũ vẫn còn trong DB nhưng sẽ bị từ chối khi refresh vì `tokenSecurityStamp != user.SecurityStamp` (`:355-359`). Đây là cơ chế "đăng xuất mọi thiết bị" đúng chuẩn.

**Đăng xuất:**

```
POST /api/Auth/revoke-token
Header: Authorization: Bearer <AT>
Body: { refreshToken }
  ▼
AuthController.RevokeToken (:152)
  ├─ userId từ claim                                    (:154)
  └─ RevokeTokenAsync(refreshToken, userId)             (CustomerAuthService.cs:398)
       ├─ tìm token khớp cả Token và UserId             (:400-401)
       ├─ không thấy → fail                             (:403-406)
       ├─ nếu chưa thu hồi → Revoke() + SaveChanges     (:408-412)
       └─ success                                       (:414)
```

**Điểm yếu:** endpoint có `[Authorize]`, nên nếu Access Token đã hết hạn, không thể thu hồi Refresh Token. Android xử lý bằng cách vẫn `clearTokens()` ở cả hai nhánh, nên trải nghiệm người dùng không bị kẹt, nhưng token trên server vẫn sống đến 14 ngày. Xem S-13.

### 3.5.5. MH13 — Tạo phiếu trả hàng

```
ReturnOrderActivity
  ├─ GET /api/orders/{id}          → hiển thị đơn + sản phẩm
  ├─ GET /api/ReturnRequests/my-returns → lịch sử
  └─ POST /api/ReturnRequests      → tạo phiếu
              │
              ▼
ReturnRequestsController.CreateReturnRequest (:33)
  1. _createValidator.ValidateAsync(dto)                         (:35)
     - OrderId > 0                                              (CreateReturnRequestDtoValidator.cs:14-15)
     - Reason NotEmpty, max 1000                                (:17-19)
     - DetailDescription max 2000 nếu có                        (:21-25)
     - BankAccountNumber max 50 nếu có                          (:27-31)
     - từng item: ProductId > 0, Quantity > 0                   (:33-42)
     - tối đa 5 ảnh, mỗi ảnh <= 5MB và đúng magic bytes         (:45-56)
  2. userId từ claim                                            (:42)
  3. CustomerReturnService.CreateReturnRequestAsync             (:48)
       ├─ query Orders + OrderItems + ReturnRequest
       │    WHERE OrderId = dto.OrderId AND UserId = userId      (CustomerReturnService.cs:30-33)
       ├─ order == null → "không thuộc quyền sở hữu"            (:35-38)
       ├─ order.Status != Completed (3) → từ chối               (:41-44)
       ├─ order.ReturnRequest != null → từ chối                 (:47-50)
       ├─ với từng item:
       │    ├─ phải nằm trong đơn                               (:61-65)
       │    ├─ Quantity > 0                                     (:67-70)
       │    ├─ Quantity <= số đã mua                            (:72-75)
       │    └─ cộng UnitPrice * Quantity                        (:77-79)
       ├─ nếu tổng > TotalAmount → cắt bằng TotalAmount         (:83-86)
       ├─ nếu Items rỗng → hoàn toàn bộ TotalAmount             (:88-92)
       ├─ lưu tối đa 5 ảnh vào wwwroot/images/returns           (:96-129)
       ├─ ghép URL bằng ";" vào ProofImageUrl                   (:132)
       ├─ ghép Reason + mô tả + danh sách item, cắt 1000 ký tự  (:135-149)
       ├─ tách BankAccountInfo nếu client chỉ gửi chuỗi gộp     (:156-171)
       ├─ tạo ReturnRequest(status = 0) + SaveChanges            (:174-189)
       └─ trả ReturnRequestSummaryDto                           (:191-205)
  4. response.Success ? 200 : 400                               (:49-54)
```

**Điểm mạnh:** kiểm tra sở hữu đơn ngay trong truy vấn, không cho phép IDOR. Kiểm tra trạng thái và kiểm tra trùng phiếu trước khi ghi. Tính tiền hoàn theo giá lịch sử.

**Điểm yếu:** không có transaction bao quanh bước ghi file + ghi DB. Nếu `SaveChangesAsync` thất bại sau khi đã ghi ảnh, các file ảnh trở thành rác trên đĩa. Nếu hai request đồng thời vượt qua bước kiểm tra `order.ReturnRequest == null`, unique index sẽ chặn request thứ hai bằng `DbUpdateException`, nhưng controller không bắt nên trả 500 thay vì 400 thân thiện. Xem S-14.

## 3.6. Validation: ba tầng nhưng không đồng nhất

| Tầng | Cơ chế | Có chạy trong phạm vi? | Ghi chú |
|---|---|---|---|
| DataAnnotations | `[ApiController]` tự trả 400 nếu `ModelState` sai | Chỉ với `[Required]` trên DTO (`RefreshTokenRequestDto.cs:10`, `:13`) | Không dùng cho hầu hết DTO |
| FluentValidation | Gọi tay trong từng action | Có | `AuthController.cs:49, 71, 102, 130, 202, 231`; `ReturnRequestsController.cs:35` |
| Middleware tự viết | `ValidationMiddleware` | **Không** | Không được đăng ký trong `Program.cs` |

Hệ quả: nếu thêm một action mới mà quên gọi `ValidateAsync`, request vẫn đi vào service. Service có kiểm tra nghiệp vụ nhưng không kiểm tra định dạng. Đây là lý do nên đăng ký `ValidationMiddleware` hoặc dùng `FluentValidation.AspNetCore` tự động.

## 3.7. Hình dạng response

### 3.7.1. Vỏ bọc chung

`ApiResponse<T>` (`WebApp.Shared/Dtos/Common/ApiResponse.cs:4-16`):

```json
{
  "success": true,
  "message": "Đăng nhập JWT thành công!",
  "data": { "...": "..." },
  "errors": null
}
```

Thất bại:

```json
{
  "success": false,
  "message": "Dữ liệu không hợp lệ.",
  "data": null,
  "errors": [
    "Số điện thoại không hợp lệ (cần 10 chữ số, bắt đầu bằng 0)"
  ]
}
```

**Vì sao Android đọc được:** ASP.NET Core dùng `JsonSerializerDefaults.Web` cho MVC, nên `Success` → `success`, `Message` → `message`, `Data` → `data`, `Errors` → `errors`. Gson ánh xạ theo tên field Java (`ApiResponse.java` khai báo `success`, `message`, `data`, `errors`).

### 3.7.2. Mã HTTP theo tình huống

| Tình huống | Mã | Nguồn |
|---|---|---|
| Thành công | 200 | `return Ok(response)` |
| Dữ liệu sai định dạng | 400 | `AuthController.cs:53`, `:75`, `:110`, `:134`, `:206`, `:235` |
| Nghiệp vụ thất bại (sai mật khẩu, trùng email, đơn không hợp lệ) | 400 | `:59`, `:82`, `:117`, `:163`, `:218`, `:247`; `ReturnRequestsController.cs:51` |
| Chưa đăng nhập / token không hợp lệ | 401 | JwtBearerHandler; `AuthController.cs:157`, `:177`, `:183`, `:212`, `:241` |
| Refresh token thất bại | 401 | `AuthController.cs:141` |
| Không tìm thấy đơn hàng | 404 | `OrdersController.cs:86` |
| Không có quyền (cookie) | 403 | `Program.cs:123-127` |
| Lỗi không bắt được | 500 | `UseDeveloperExceptionPage` ở Development; Production trả trang mặc định |

**Điểm cần lưu ý cho Android:** `onError` của `ApiCallback` nhận `errorMessage`, nhưng với lỗi 400 do FluentValidation, thông điệp nằm trong `errors[]`, còn `message` chỉ là "Dữ liệu không hợp lệ.". Nếu `ApiCallback` chỉ đọc `message`, người dùng sẽ thấy thông báo chung chung. Cần kiểm tra `ApiCallback.java` có ưu tiên `errors[0]` hay không.

### 3.7.3. Những điểm lệch hợp đồng đã biết

| Trường | C# | Java | Hệ quả |
|---|---|---|---|
| `AuthResponseDto.roles` | `List<string>` | `List<String>` | Khớp sau khi sửa Bước 0 |
| `AuthResponseDto.userId` | `string?` | `String` | Khớp |
| `UpdateProfileDto.dateOfBirth` | `DateTime?` | `String` | Gửi `null` hoặc `yyyy-MM-dd`; **không** gửi `""` |
| `UpdateProfileDto.phoneNumber` | có, nhưng service bỏ qua | có | Sửa SĐT không có tác dụng |
| `UpdateProfileDto.gender` | có trong DTO, không có trong entity | có | Bị bỏ im lặng |
| `OrderItemDto.subtotal` | computed `UnitPrice * Quantity` | thiếu field | Java nhận 0 nếu tự tính; dùng `unitPrice * quantity` |
| `ReturnRequestSummaryDto.requestedAt` | `DateTime` | `String` | ISO 8601, Java cắt 16 ký tự để hiển thị |
| `ReturnRequestSummaryDto.proofImageUrl` | `string?` nhiều URL nối `;` | `String` | Phải `split(";")` nếu muốn hiển thị từng ảnh |
| `CreateReturnRequestDto.bankAccountInfo` | có, service tách nếu các trường lẻ rỗng | có | Có thể gửi cả hai; service ưu tiên trường lẻ |

## 3.8. Kết luận Chương 3

Luồng request được thiết kế đúng hướng "API-first": Android chỉ giữ token và gọi endpoint, mọi quyết định nghiệp vụ nằm ở server. Ba điểm mạnh nổi bật:

1. **Phân tách Cookie/JWT rõ ràng** bằng PolicyScheme, không dùng hai pipeline song song.
2. **Fallback policy bắt buộc đăng nhập**, giảm nguy cơ quên `[Authorize]`.
3. **Kiểm tra sở hữu dữ liệu trong truy vấn**, chống IDOR ở tầng service.

Ba điểm yếu cần xử lý:

1. `ValidationMiddleware` chết, validation phân tán và dễ bỏ sót.
2. `isMobile` suy ra từ việc thiếu OTP, vô hiệu hóa OTP của Web.
3. `UpdateProfileAsync` bỏ qua `PhoneNumber` và `Gender`, gây lệch hợp đồng âm thầm.
# Chương 4 — CƠ CHẾ JWT VÀ VÒNG ĐỜI PHIÊN ĐĂNG NHẬP

## 4.1. Cấu trúc một JWT

Một JWT gồm ba phần ngăn bởi dấu chấm:

```
base64url(header) . base64url(payload) . base64url(signature)
```

Với cấu hình hiện tại (`JwtTokenService.cs:57` dùng `SecurityAlgorithms.HmacSha256`), token thuộc loại **JWS compact, thuật toán HS256, khóa đối xứng**.

| Phần | Nội dung | Có bí mật? | Có bị sửa được? |
|---|---|---|---|
| Header | `{"alg":"HS256","typ":"JWT"}` | Không | Có, nhưng chữ ký sẽ sai |
| Payload | `sub`, `jti`, `nameid`, `unique_name`, `email`, `role`, `AspNet.Identity.SecurityStamp`, `client_id`, `nbf`, `exp`, `iat`, `iss`, `aud` | **Không** — chỉ cần Base64URL decode | Có, nhưng chữ ký sẽ sai |
| Signature | `HMACSHA256(base64url(header) + "." + base64url(payload), SecretKey)` | Có | Không, nếu không có khóa |

**Hệ quả thực tế:** bất kỳ ai cầm được token đều đọc được email, họ tên, role, security stamp của người dùng. Vì vậy không được đặt thông tin nhạy cảm hơn (mật khẩu, số tài khoản, CMND) vào claim. Token hiện tại chỉ chứa thông tin nhận dạng và phân quyền, phù hợp.

## 4.2. Phân tích từng dòng `JwtTokenService.cs`

### 4.2.1. Khai báo và constructor (dòng 16-29)

| Dòng | Mã | Phân tích |
|---|---|---|
| 16 | `public class JwtTokenService : IJwtTokenService` | Cài đặt interface ở `Services/Interfaces/IJwtTokenService.cs:9-25` |
| 18 | `private readonly JwtSettings _jwtSettings;` | Cấu hình bất biến sau khi khởi tạo |
| 19 | `private readonly byte[] _keyBytes;` | Khóa đã mã hóa UTF-8, cache để không `Encoding` lại mỗi request |
| 21 | `public JwtTokenService(IOptions<JwtSettings> jwtOptions)` | DI inject `IOptions<JwtSettings>` đã bind từ `appsettings.json` tại `Program.cs:149` |
| 23 | `_jwtSettings = jwtOptions.Value;` | Lấy giá trị đã bind |
| 24-27 | kiểm tra `SecretKey` rỗng hoặc `< 32` ký tự → ném `InvalidOperationException` | **Fail-fast**: ứng dụng không khởi động nếu khóa yếu. 32 ký tự UTF-8 = 256 bit, đúng mức tối thiểu cho HS256 |
| 28 | `_keyBytes = Encoding.UTF8.GetBytes(_jwtSettings.SecretKey);` | Chuyển chuỗi sang byte; không băm thêm, không dùng KDF |

**Đánh giá:** đây là constructor tốt vì kiểm tra tiền đề và không cho phép cấu hình sai tồn tại. Tuy nhiên, kiểm tra độ dài **ký tự** không đồng nghĩa độ dài **byte** nếu chuỗi có ký tự ngoài ASCII (một ký tự tiếng Việt có thể 2-3 byte). Với khóa hiện tại toàn ASCII, 82 ký tự = 82 byte, an toàn.

### 4.2.2. `GenerateAccessToken` (dòng 31-75)

Chữ ký hàm:

```csharp
public (string Token, string JwtId, DateTime ExpiresAt)
    GenerateAccessToken(User user, IList<string> roles, string clientId = "android-app")
```

Trả về bộ ba: chuỗi token, `jti` để lưu vào `RefreshTokens.JwtId`, và thời điểm hết hạn để trả cho client.

| Dòng | Mã | Phân tích chi tiết |
|---|---|---|
| 33 | `var jwtId = Guid.NewGuid().ToString();` | Sinh GUID v4 (122 bit ngẫu nhiên). Giá trị này trở thành claim `jti` và được lưu vào `RefreshToken.JwtId`. Đây là **sợi dây ràng buộc** giữa Access Token và Refresh Token: refresh chỉ thành công khi `storedToken.JwtId == jwtId` (`CustomerAuthService.cs:334-337`) |
| 34 | `var expiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes);` | Với `appsettings.json:24` là 5, token sống 5 phút. Dùng UTC để tránh lệch múi giờ |
| 36 | `var claims = new List<Claim>` | Bắt đầu danh sách claim |
| 39 | `new Claim(JwtRegisteredClaimNames.Sub, user.Id)` | Claim chuẩn OAuth 2.0 `sub` = định danh chủ thể. Giá trị là GUID chuỗi của `Users.Id` |
| 40 | `new Claim(JwtRegisteredClaimNames.Jti, jwtId)` | `jti` = ID duy nhất của token, chống replay ở tầng logic nếu có blocklist |
| 41 | `new Claim("client_id", clientId)` | Đánh dấu token phát cho client nào; mặc định `"android-app"`. Giá trị do server quyết định, client không sửa được |
| 44 | `new Claim(ClaimTypes.NameIdentifier, user.Id)` | Claim tương thích ASP.NET Identity; là claim mà mọi controller đọc bằng `User.FindFirstValue(ClaimTypes.NameIdentifier)` |
| 45 | `new Claim(ClaimTypes.Name, user.FullName ?? user.UserName ?? user.Email ?? string.Empty)` | Chuỗi dự phòng ba cấp, tránh claim rỗng. `User.Identity.Name` sẽ lấy từ đây |
| 46 | `new Claim(ClaimTypes.Email, user.Email ?? string.Empty)` | Email; nếu null thì chuỗi rỗng thay vì null |
| 47 | `new Claim("AspNet.Identity.SecurityStamp", user.SecurityStamp ?? string.Empty)` | **Claim then chốt cho đổi mật khẩu**: refresh sẽ so claim này với `user.SecurityStamp` trong DB (`CustomerAuthService.cs:355-359`) |
| 51-54 | `foreach (var role in roles) claims.Add(new Claim(ClaimTypes.Role, role));` | Mỗi role là một claim riêng, không phải mảng. Đây là định dạng `JwtBearerHandler` hiểu để dựng `ClaimsPrincipal.IsInRole` |
| 56 | `var signingKey = new SymmetricSecurityKey(_keyBytes);` | Bọc khóa đối xứng |
| 57 | `new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256)` | Chọn HS256. Không dùng RS256 vì hệ thống không có hạ tầng phân phối public key |
| 59-68 | `SecurityTokenDescriptor` | Mô tả token |
| 61 | `Subject = new ClaimsIdentity(claims)` | Gói claim vào identity. Không truyền `authenticationType`, điều này không ảnh hưởng vì đây là identity để serialize, không phải để `IsAuthenticated` |
| 62 | `Issuer = _jwtSettings.Issuer` | `https://localhost:7188` |
| 63 | `Audience = _jwtSettings.Audience` | `webbansach-clients` |
| 64 | `IssuedAt = DateTime.UtcNow` | Sinh claim `iat` |
| 65 | `NotBefore = DateTime.UtcNow` | Sinh claim `nbf`; token có hiệu lực ngay |
| 66 | `Expires = expiresAt` | Sinh claim `exp` |
| 67 | `SigningCredentials = signingCredentials` | Ký bằng HS256 |
| 70 | `var tokenHandler = new JwtSecurityTokenHandler();` | Handler mặc định |
| 71 | `var securityToken = tokenHandler.CreateToken(tokenDescriptor);` | Tạo đối tượng `JwtSecurityToken` trong bộ nhớ |
| 72 | `var tokenString = tokenHandler.WriteToken(securityToken);` | Serialize thành chuỗi ba phần, ký và mã hóa Base64URL |
| 74 | `return (tokenString, jwtId, expiresAt);` | Trả bộ ba cho service gọi |

**Điều quan trọng ít người biết — ánh xạ claim khi ghi:**

`JwtSecurityTokenHandler` mặc định dùng `OutboundClaimTypeMap`, nên các claim URI dài bị rút gọn khi ghi ra JSON:

| Claim trong C# | Tên thực tế trong payload |
|---|---|
| `ClaimTypes.NameIdentifier` | `nameid` |
| `ClaimTypes.Name` | `unique_name` |
| `ClaimTypes.Email` | `email` |
| `ClaimTypes.Role` | `role` |
| `JwtRegisteredClaimNames.Sub` | `sub` |
| `JwtRegisteredClaimNames.Jti` | `jti` |
| `"AspNet.Identity.SecurityStamp"` | giữ nguyên (không có trong map) |
| `"client_id"` | giữ nguyên |

Khi xác thực, `InboundClaimTypeMap` làm ngược lại: `nameid` → `ClaimTypes.NameIdentifier`, `unique_name` → `ClaimTypes.Name`, `email` → `ClaimTypes.Email`, `role` → `ClaimTypes.Role`, và `sub` cũng → `ClaimTypes.NameIdentifier`. Vì token chứa **cả** `sub` và `nameid` với cùng giá trị, principal sau xác thực có **hai** claim `nameidentifier` trùng giá trị. Không gây lỗi, nhưng là dư thừa nên dọn bằng cách bỏ một trong hai.

### 4.2.3. `GenerateRefreshToken` (dòng 77-81)

| Dòng | Mã | Phân tích |
|---|---|---|
| 79 | `var randomBytes = RandomNumberGenerator.GetBytes(64);` | CSPRNG của OS, 512 bit. Không dùng `Random` vì không đủ entropy |
| 80 | `return Convert.ToBase64String(randomBytes);` | 64 byte → 88 ký tự Base64, nằm gọn trong `nvarchar(500)` |
| 81 | `}` | — |

**Đánh giá:** entropy 512 bit là dư thừa so với yêu cầu (128 bit đã đủ). Không có tiền tố nhận dạng, không có checksum — không cần. Điểm yếu duy nhất: token được lưu **nguyên văn** trong DB (`RefreshToken.Token`), nên nếu DB bị đọc, kẻ tấn công dùng được ngay. Xem S-02.

### 4.2.4. `GetPrincipalFromExpiredToken` (dòng 83-118)

Đây là hàm phục vụ refresh: nó cần đọc `sub` và `jti` từ một Access Token **đã hết hạn** mà vẫn bảo đảm token đó do chính server phát hành.

| Dòng | Mã | Phân tích |
|---|---|---|
| 85-86 | `if (string.IsNullOrWhiteSpace(token)) return null;` | Chặn đầu vào rỗng |
| 88-98 | `TokenValidationParameters` | Bộ tham số riêng, không dùng lại bộ của JwtBearer |
| 90-91 | `ValidateIssuer = true; ValidIssuer = ...` | Bắt buộc đúng issuer |
| 92-93 | `ValidateAudience = true; ValidAudience = ...` | Bắt buộc đúng audience |
| 94-95 | `ValidateIssuerSigningKey = true; IssuerSigningKey = ...` | **Bắt buộc chữ ký hợp lệ** — đây là lớp chống giả mạo quan trọng nhất |
| 96 | `ValidateLifetime = false;` | Cho phép token đã hết hạn. Nếu để `true`, refresh sẽ không bao giờ chạy vì lý do gọi refresh chính là token đã hết hạn |
| 97 | `ClockSkew = TimeSpan.Zero;` | Không nới thời gian; nhưng vì `ValidateLifetime = false` nên chỉ ảnh hưởng `nbf` nếu sau này bật lại |
| 100 | `var tokenHandler = new JwtSecurityTokenHandler();` | Handler mới, không dùng chung |
| 103 | `var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);` | Xác thực và trả principal; `securityToken` là token gốc |
| 106-107 | `if (securityToken is not JwtSecurityToken jwtSecurityToken \|\| !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, ...)) return null;` | **Chống algorithm confusion**: chỉ chấp nhận đúng HS256. Nếu kẻ tấn công gửi token `alg: none` hoặc `RS256` với khóa public, hàm trả null |
| 112 | `return principal;` | Trả principal đã map claim |
| 114-117 | `catch { return null; }` | Mọi lỗi (chữ ký sai, JSON hỏng, base64 sai) đều quy về null, không ném ra ngoài |

**Đánh giá:** đây là hàm được viết cẩn thận hơn mức trung bình. Hai điểm mạnh: kiểm tra `alg` tường minh và không nuốt lỗi thành công. Một điểm cần biết: hàm chấp nhận token hết hạn **bất kỳ lúc nào trong quá khứ**, miễn chữ ký đúng. Giới hạn thực tế đến từ Refresh Token (14 ngày) chứ không từ Access Token. Nếu Refresh Token bị đánh cắp, kẻ tấn công cần cả Access Token cũ — nhưng Access Token cũng nằm cùng nơi trên máy nạn nhân, nên trên thực tế cả hai thường bị lộ cùng lúc.

## 4.3. Payload thực tế (giải mã minh họa)

Với người dùng `jackacevn@gmail.com`, role `Customer`, token phát lúc `2026-11-23T03:00:00Z`:

**Header:**

```json
{
  "alg": "HS256",
  "typ": "JWT"
}
```

**Payload:**

```json
{
  "sub": "8f3c1e2a-4b5d-4c6e-9f70-1a2b3c4d5e6f",
  "jti": "b7e2c9d4-1f3a-4e5b-8c6d-7a8b9c0d1e2f",
  "client_id": "android-app",
  "nameid": "8f3c1e2a-4b5d-4c6e-9f70-1a2b3c4d5e6f",
  "unique_name": "Nguyễn Văn A",
  "email": "jackacevn@gmail.com",
  "AspNet.Identity.SecurityStamp": "K7Q2X9...",
  "role": "Customer",
  "nbf": 1795402800,
  "exp": 1795403100,
  "iat": 1795402800,
  "iss": "https://localhost:7188",
  "aud": "webbansach-clients"
}
```

**Kiểm tra nhanh bằng công cụ:**

```bash
# Tách payload (phần thứ 2) và giải mã Base64URL
python -c "import base64,sys,json; p=sys.argv[1].split('.')[1]; p+='='*(-len(p)%4); print(json.dumps(json.loads(base64.urlsafe_b64decode(p)),indent=2,ensure_ascii=False))" "<dán_jwt>"
```

**Thời gian sống:** `exp - iat = 300` giây = 5 phút, khớp `appsettings.json:24`.

## 4.4. Cách API xác thực token ở mỗi request tiếp theo

Khi Android gửi `Authorization: Bearer <AT>`, chuỗi xử lý diễn ra như sau:

| Bước | Thành phần | Hành vi | Nguồn |
|---|---|---|---|
| 1 | `PolicyScheme` | Thấy tiền tố `Bearer` → chọn `JwtBearer` | `Program.cs:166-171` |
| 2 | `JwtBearerHandler` | Đọc token từ header | mặc định |
| 3 | `JwtSecurityTokenHandler` | Tách 3 phần, decode header/payload | thư viện |
| 4 | Kiểm tra `alg` | Phải là HS256 vì `IssuerSigningKey` là symmetric | `Program.cs:193` |
| 5 | Kiểm tra chữ ký | `HMACSHA256(header.payload, key)` so với signature | `Program.cs:192-193` |
| 6 | Kiểm tra `iss` | Phải bằng `https://localhost:7188` | `Program.cs:188-189` |
| 7 | Kiểm tra `aud` | Phải bằng `webbansach-clients` | `Program.cs:190-191` |
| 8 | Kiểm tra `nbf` / `exp` | `now >= nbf` và `now < exp`, không nới thời gian | `Program.cs:194-195` |
| 9 | Map claim | `nameid`/`sub` → `NameIdentifier`, `role` → `Role`, … | mặc định |
| 10 | Tạo `ClaimsPrincipal` | Gán vào `HttpContext.User` | `UseAuthentication` |
| 11 | `UseAuthorization` | Fallback policy thấy `IsAuthenticated = true` → cho qua | `Program.cs:25-28`, `:297` |
| 12 | Controller | Đọc `userId` từ claim | `AuthController.cs:180` |

**Điểm mấu chốt:** từ bước 1 đến bước 10 **không có truy vấn DB nào**. Đây là lý do JWT nhanh và scale tốt, nhưng cũng là lý do token không biết user đã bị khóa hay đổi mật khẩu. Mọi kiểm tra trạng thái user chỉ xảy ra khi vào service (`GetCurrentUserAsync`, `UpdateProfileAsync` …) hoặc khi refresh.

## 4.5. Luồng refresh token — phân tích từng dòng

`CustomerAuthService.RefreshTokenAsync` (dòng 305-396):

| Dòng | Mã | Phân tích |
|---|---|---|
| 307 | `var principal = _jwtTokenService.GetPrincipalFromExpiredToken(dto.AccessToken);` | Đọc claim từ Access Token đã hết hạn, có kiểm tra chữ ký |
| 308-311 | `principal == null` → fail "Access Token không hợp lệ." | Chặn token giả |
| 313 | `userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub)` | Ưu tiên claim đã map, dự phòng `sub` |
| 314 | `jwtId = principal.FindFirstValue(JwtRegisteredClaimNames.Jti)` | Lấy `jti` để đối chiếu |
| 316-319 | thiếu `userId` hoặc `jwtId` → fail | Chặn token không đủ thông tin |
| 321-322 | `_dbContext.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == dto.RefreshToken)` | Tìm theo chuỗi token, dùng unique index |
| 324-327 | `storedToken == null` → fail | Token không tồn tại |
| 329-332 | `storedToken.UserId != userId` → fail | Chống dùng refresh token của người khác |
| 334-337 | `storedToken.JwtId != jwtId` → fail | **Ràng buộc cặp token**: refresh phải đi kèm đúng Access Token đã phát cùng lần |
| 339-342 | `storedToken.IsRevoked` → fail | Token đã thu hồi |
| 344-347 | `storedToken.IsExpired` → fail | Quá 14 ngày |
| 349-353 | `user == null \|\| !user.IsActive` → fail | Tài khoản bị xóa hoặc khóa |
| 355-356 | `tokenSecurityStamp != user.SecurityStamp` → fail | **Đổi mật khẩu làm vô hiệu phiên cũ** |
| 362 | `roles = GetRolesAsync(user)` | Lấy role hiện tại, không tin role trong token cũ |
| 363 | `GenerateAccessToken(user, roles, "android-app")` | Cấp Access Token mới |
| 364 | `GenerateRefreshToken()` | Cấp Refresh Token mới |
| 365 | `newRefreshTokenExpiry = DateTime.UtcNow.AddDays(14)` | Hardcode 14, không đọc `JwtSettings.RefreshTokenExpirationDays` |
| 367 | `storedToken.Revoke(replacedByToken: newRefreshTokenValue)` | **Rotation**: token cũ bị đánh dấu thu hồi, ghi lại token kế nhiệm |
| 369-375 | `RefreshToken.Create(...)` | Tạo dòng mới, kế thừa `DeviceInfo` nếu request không gửi |
| 377-378 | `Add` + `SaveChangesAsync` | Ghi cả revoke và create trong một lần lưu |
| 380-393 | `AuthResponseDto` mới | Trả đủ AT, RT, exp, stamp, hồ sơ |
| 395 | `SuccessResult(..., "Làm mới Token thành công!")` | — |

**Chuỗi thời gian:**

```
t=0        Login
           AT1 (exp t+5m, jti=J1)  ──►  RT1 (exp t+14d, JwtId=J1)
t=5m       AT1 hết hạn
t=5m+ε     Android gọi refresh(AT1, RT1)
           RT1 bị Revoke(ReplacedByToken=RT2)
           AT2 (exp t+10m, jti=J2)  ──►  RT2 (exp t+14d+ε, JwtId=J2)
t=10m      AT2 hết hạn → refresh(AT2, RT2) → AT3/RT3
...
t=14d      RTn hết hạn → buộc đăng nhập lại
```

**Điểm mạnh:** rotation đầy đủ, có liên kết `jti`, có kiểm tra stamp. **Điểm yếu:** không có phát hiện tái sử dụng token đã thu hồi. Nếu kẻ tấn công lấy được RT1 và dùng trước nạn nhân, RT1 bị revoke; khi nạn nhân dùng RT1, server trả lỗi nhưng **không** revoke toàn bộ chuỗi RT2, RT3. Chuẩn bảo mật hiện đại yêu cầu revoke cả "token family" khi phát hiện reuse. Xem S-10.

## 4.6. Thu hồi token và đăng xuất

`RevokeTokenAsync` (dòng 398-415):

| Dòng | Mã | Phân tích |
|---|---|---|
| 400-401 | tìm theo `Token == refreshToken && UserId == userId` | Kết hợp cả token và chủ sở hữu, chống thu hồi token người khác |
| 403-406 | không thấy → fail | Trả 400, Android vẫn xóa local |
| 408-412 | nếu chưa revoke → `Revoke()` + `SaveChangesAsync` | Idempotent: gọi hai lần không lỗi |
| 414 | success | — |

**Giới hạn:** endpoint có `[Authorize]` (`AuthController.cs:151`). Nếu Access Token đã hết hạn, request bị 401 trước khi vào action, nên không thu hồi được. Android xử lý bằng cách gọi refresh trước (qua Authenticator) rồi mới revoke; nếu refresh cũng thất bại thì xóa local. Trên server, token sẽ sống đến hạn 14 ngày. Đây là kẽ hở nhỏ nhưng có thật.

## 4.7. Đổi mật khẩu và SecurityStamp

`ChangePasswordAsync` (dòng 523-541):

| Dòng | Mã | Phân tích |
|---|---|---|
| 525-529 | tìm user, kiểm `IsActive` | — |
| 531 | `_userManager.ChangePasswordAsync(user, current, new)` | Identity kiểm tra mật khẩu cũ, băm mật khẩu mới, cập nhật `PasswordHash` và `SecurityStamp` |
| 532-536 | fail → 400 kèm lỗi Identity | Thông điệp thân thiện "Đổi mật khẩu thất bại..." |
| 538 | `_userManager.UpdateSecurityStampAsync(user)` | Lớp bảo hiểm thứ hai; đảm bảo stamp mới kể cả khi phiên bản Identity thay đổi hành vi |
| 540 | success | — |

**Tại sao thay stamp lại đăng xuất được mọi thiết bị:** mỗi Access Token chứa stamp tại thời điểm phát (`JwtTokenService.cs:47`). Khi refresh, server so stamp trong token với stamp trong DB (`CustomerAuthService.cs:355-359`). Stamp đổi → mọi refresh token cũ bị từ chối. Access Token cũ vẫn dùng được tối đa 5 phút còn lại, vì xác thực JWT không truy vấn DB. Đây là đánh đổi có chủ đích giữa hiệu năng và thời gian thu hồi.

## 4.8. So sánh phiên Cookie và phiên JWT

| Tiêu chí | Cookie (Blazor) | JWT (Android) |
|---|---|---|
| Nơi lưu | Cookie `.WebBanSach.Auth`, HttpOnly | `SharedPreferences` trên máy |
| Thời gian sống | 7 ngày, sliding | Access 5 phút, Refresh 14 ngày tuyệt đối |
| Kiểm tra mỗi request | Có — `OnValidatePrincipal` truy vấn DB và so `SecurityStamp` (`Program.cs:129-145`) | Không — chỉ kiểm tra chữ ký và hạn |
| Thu hồi tức thời | Có — đổi stamp là cookie bị reject ngay | Không — Access Token sống đến hết 5 phút |
| Chống CSRF | `SameSite=Lax` + antiforgery (chưa bật cho MVC) | Không cần cookie, nhưng token có thể bị lộ qua log |
| Chống XSS đánh cắp token | HttpOnly chặn JavaScript đọc | SharedPreferences bị đọc nếu máy root |
| Khả năng scale | Cần DB mỗi request | Không cần DB, phù hợp mobile |
| Phù hợp | Web same-origin | Mobile, API, đa thiết bị |

**Nhận xét:** việc dùng hai cơ chế là hợp lý. Điều cần tránh là trộn lẫn: không dùng cookie cho Android, không dùng JWT cho Blazor Server (vì Blazor cần cookie để SignalR circuit hoạt động ổn định).

## 4.9. Đánh giá cấu hình JWT hiện tại

### 4.9.1. Điểm mạnh

1. **HS256 với khóa 82 ký tự ASCII** (`appsettings.json:23`), vượt xa mức tối thiểu 256 bit.
2. **Kiểm tra đủ bốn thành phần**: issuer, audience, signing key, lifetime (`Program.cs:188-195`).
3. **`ClockSkew = Zero`**, không có cửa sổ 5 phút mặc định.
4. **Access Token ngắn hạn 5 phút**, giảm thiệt hại khi lộ.
5. **Refresh Token 512 bit**, lưu DB, có rotation và liên kết `jti`.
6. **Kiểm tra `alg` tường minh** khi đọc token hết hạn (`JwtTokenService.cs:106-107`).
7. **SecurityStamp trong token** và kiểm tra khi refresh, hỗ trợ đăng xuất mọi thiết bị.
8. **Không đưa dữ liệu nhạy cảm** (mật khẩu, số tài khoản) vào claim.

### 4.9.2. Điểm yếu và rủi ro

| Mã | Rủi ro | Chi tiết | Mức độ |
|---|---|---|---|
| J-01 | Khóa bí mật nằm trong `appsettings.json` và repo | Bất kỳ ai có source đều mint được token hợp lệ | **Nghiêm trọng** |
| J-02 | Refresh Token lưu plaintext | Đọc được DB = chiếm phiên 14 ngày | **Cao** |
| J-03 | Không kiểm tra `SecurityStamp` mỗi request | Đổi mật khẩu/khóa tài khoản không thu hồi Access Token ngay | Trung bình |
| J-04 | Không kiểm tra `IsActive` mỗi request | User bị khóa vẫn gọi API đến khi token hết hạn | Trung bình |
| J-05 | Không có blocklist `jti` | Không thể thu hồi một Access Token cụ thể | Trung bình |
| J-06 | Không phát hiện refresh token reuse | Bị đánh cắp token không kích hoạt thu hồi cả family | Cao |
| J-07 | Rotation không có khóa đồng thời | Hai request refresh song song có thể cùng thành công | Thấp |
| J-08 | Không giới hạn số phiên | Mỗi lần đăng nhập tạo thêm một RT sống 14 ngày | Trung bình |
| J-09 | `DeviceInfo` chỉ lưu, không đối chiếu | Không phát hiện token dùng từ thiết bị lạ | Thấp |
| J-10 | JWT trong query cho SignalR | Token có thể lọt vào access log, proxy log, Referer | Trung bình |
| J-11 | Claim PII trong payload | Email, họ tên đọc được bởi bất kỳ ai có token | Thấp |
| J-12 | Không có `kid`, không có key rotation | Đổi khóa làm vô hiệu toàn bộ token đang sống | Thấp |

### 4.9.3. Kịch bản tấn công điển hình

**Kịch bản A — Lộ khóa bí mật:**

1. Kẻ tấn công đọc `appsettings.json:23` từ repo công khai.
2. Tự tạo JWT với `sub` = GUID của một khách hàng bất kỳ, `role` = `Customer` hoặc `Admin`, `exp` xa.
3. Gọi `GET /api/ReturnRequests/my-returns` với token tự ký.
4. Server xác thực chữ ký bằng đúng khóa đó → chấp nhận → trả dữ liệu.

**Phòng thủ hiện có:** không có. Đây là lý do J-01 phải xử lý trước mọi việc khác.

**Kịch bản B — Đánh cắp Refresh Token từ DB:**

1. Kẻ tấn công có quyền đọc bảng `RefreshTokens` (SQL injection, backup rò rỉ, nhân viên).
2. Lấy `Token` của một phiên còn hạn và `JwtId`.
3. Cần thêm một Access Token còn hạn hoặc đã hết hạn có cùng `jti`. Nếu không có, không refresh được.
4. Nếu có cả hai (thường nằm cùng một bản backup hoặc cùng máy nạn nhân), gọi refresh → nhận cặp token mới → chiếm phiên.

**Phòng thủ một phần:** ràng buộc `jti` làm tăng chi phí tấn công. Phòng thủ đầy đủ: băm refresh token khi lưu.

**Kịch bản C — Token bị lộ qua Logcat:**

1. Kẻ tấn công có quyền truy cập log thiết bị (ADB, ứng dụng đọc log, báo cáo lỗi gửi kèm log).
2. Tìm dòng `Authorization: Bearer eyJ...` do `HttpLoggingInterceptor.Level.BODY` ghi (`ApiClient.java:53-54`).
3. Dùng token đến khi hết hạn 5 phút, hoặc dùng luôn refresh token nếu log ghi cả body response (response đăng nhập chứa cả AT và RT).
4. Chiếm phiên 14 ngày.

**Phòng thủ hiện có:** không có. Xem S-07.

## 4.10. Kết luận Chương 4

`JwtTokenService` là phần được viết tốt nhất trong phạm vi phân tích: kiểm tra tiền đề, tách trách nhiệm rõ, chống algorithm confusion, không nuốt lỗi thành công. Cấu hình `JwtBearer` cũng đúng chuẩn với `ClockSkew = Zero` và kiểm tra đủ bốn thành phần.

Vấn đề không nằm ở thuật toán mà ở **quản lý khóa và vòng đời token**:

- Khóa bí mật nằm trong source (J-01) — rủi ro nghiêm trọng nhất.
- Refresh token lưu plaintext (J-02).
- Không có cơ chế thu hồi Access Token (J-03, J-05).
- Không phát hiện tái sử dụng refresh token (J-06).

Bốn việc này tạo thành một chuỗi: lộ khóa → mint token → không thu hồi được → chiếm phiên bền vững. Vì vậy Chương 5 sẽ đặt J-01 và J-02 ở mức ưu tiên cao nhất.
# Chương 5 — ĐÁNH GIÁ BẢO MẬT

## 5.1. Phương pháp và thang điểm

Mỗi phát hiện được đánh giá theo ba chiều:

- **Khả năng bị khai thác:** cần bao nhiêu điều kiện? (không cần gì / cần token / cần quyền DB / cần source).
- **Tác động:** mất gì? (dữ liệu, phiên, toàn bộ hệ thống).
- **Khả năng phát hiện:** có để lại dấu vết không?

Thang mức độ:

| Mức | Ý nghĩa | Thời hạn xử lý gợi ý |
|---|---|---|
| Nghiêm trọng | Chiếm toàn bộ hệ thống hoặc giả mạo bất kỳ người dùng | Trước khi nộp/trước khi public repo |
| Cao | Chiếm phiên người dùng, đọc dữ liệu người khác | Trong tuần |
| Trung bình | Giảm lớp phòng thủ, cần điều kiện phụ | Trong 2 tuần |
| Thấp | Vi phạm nguyên tắc, khó khai thác | Khi có thời gian |

## 5.2. Nhóm nghiêm trọng

### S-01 — Khóa ký JWT nằm trong source code

**Vị trí:** `WebApp.Api/appsettings.json:23`

```json
"SecretKey": "WebBanSach_SuperSecretKey_For_JwtBearerAuthentication_2026!#*SecureTokenGenerator"
```

**Phân tích:** khóa HS256 là **cả** khóa ký **và** khóa xác thực. Bất kỳ ai đọc được chuỗi này đều tạo được token mà server chấp nhận. Vì repo đồ án thường được public hoặc chia sẻ qua GitHub, khóa này phải coi như đã lộ.

**Kịch bản khai thác:** kẻ tấn công tạo JWT với `sub` = GUID của một user bất kỳ, `role` = `Customer`, `iss`/`aud` đúng, `exp` xa, ký bằng khóa trên. Server trả dữ liệu của user đó. Nếu đoán được GUID của nhân viên, có thể đặt `role` = `Admin`.

**Khắc phục tối thiểu (làm ngay):**

1. Đưa khóa ra biến môi trường hoặc User Secrets:

```bash
dotnet user-secrets init --project WebApp.Api
dotnet user-secrets set "JwtSettings:SecretKey" "<chuỗi-ngẫu-nhiên-64-byte>" --project WebApp.Api
```

2. Trong `Program.cs`, thêm kiểm tra không cho phép khóa mặc định ở Production:

```csharp
if (!builder.Environment.IsDevelopment() &&
    jwtSettings.SecretKey.Contains("SuperSecretKey"))
    throw new InvalidOperationException("JwtSettings:SecretKey chưa được cấu hình an toàn.");
```

3. Xoá khóa khỏi lịch sử git (dùng `git filter-repo` hoặc coi như đã lộ và đổi khóa mới).

**Khắc phục đầy đủ:** dùng RS256 với khóa riêng tư nằm ngoài repo, public key phân phối cho các service xác thực. Khi đó lộ public key không nguy hiểm.

### S-02 — Refresh Token lưu dạng plaintext

**Vị trí:** `WebApp.Api/Entities/RefreshToken.cs:12`, `WebApp.Api/Data/Configurations/RefreshTokenConfig.cs:15-17`

**Phân tích:** cột `Token` lưu nguyên chuỗi 88 ký tự. Bất kỳ ai đọc được bảng này (backup, SQL injection, nhân viên có quyền) đều dùng được token.

**Khắc phục:** lưu `SHA256(token)` thay vì token gốc; khi refresh, băm token client gửi lên rồi tra cứu.

```csharp
// Khi tạo
var raw = _jwtTokenService.GenerateRefreshToken();
var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
// Lưu hash vào DB, trả raw cho client

// Khi refresh
var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(dto.RefreshToken)));
var stored = await _dbContext.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == hash);
```

Cần migration đổi độ dài cột (SHA256 Base64 = 44 ký tự) và không cần unique index đổi.

## 5.3. Nhóm cao

### S-03 — Access Token không thể thu hồi và không kiểm tra SecurityStamp mỗi request

**Vị trí:** `Program.cs:184-213` (không có event kiểm tra DB), `JwtTokenService.cs:47` (stamp chỉ là claim), `CustomerAuthService.cs:355-359` (chỉ kiểm tra khi refresh).

**Phân tích:** sau khi đổi mật khẩu hoặc khóa tài khoản, Access Token cũ vẫn hợp lệ đến hết `exp` (tối đa 5 phút). Trong 5 phút đó, kẻ tấn công đang giữ token vẫn đọc/ghi được dữ liệu.

**Đánh giá:** 5 phút là cửa sổ nhỏ, chấp nhận được với đồ án. Nhưng cần ghi rõ trong tài liệu bảo vệ để không bị coi là "không biết".

**Khắc phục nếu cần chặt hơn:** thêm `JwtBearerEvents.OnTokenValidated` truy vấn `UserManager` và so `SecurityStamp` + `IsActive`. Chi phí: một truy vấn DB mỗi request, làm mất lợi ích stateless của JWT.

### S-04 — Không kiểm tra `IsActive` mỗi request

**Vị trí:** `Program.cs:184-213`; kiểm tra chỉ có ở `CustomerAuthService.cs:350`, `:420`, `:444`, `:526`.

**Phân tích:** user bị khóa vẫn dùng được Access Token hiện có đến khi hết hạn. Với token 5 phút, rủi ro thấp. Nhưng nếu ai đó tăng `AccessTokenExpirationMinutes` lên 60, rủi ro tăng tuyến tính.

**Khắc phục:** gộp vào S-03, hoặc giữ nguyên và ghi nhận là đánh đổi có chủ đích.

### S-05 — Bỏ trống OTP để vô hiệu hóa OTP của Web

**Vị trí:** `WebApp.Api/Controllers/Customer/AuthController.cs:96-99`

```csharp
var isMobile = Request.Headers.UserAgent.ToString().Contains("okhttp", ...) ||
               Request.Headers.UserAgent.ToString().Contains("android", ...) ||
               string.IsNullOrWhiteSpace(dto.OtpCode);
```

**Phân tích:** điều kiện thứ ba khiến **mọi** request không gửi `otpCode` được coi là mobile, kể cả request từ trình duyệt. Kẻ tấn công chỉ cần gửi body không có `otpCode` là đăng ký được mà không cần OTP. Cơ chế OTP trở thành trang trí.

**Tác động:** tạo hàng loạt tài khoản rác, spam email/SĐT, làm ô nhiễm dữ liệu. Không chiếm được tài khoản người khác nhưng phá vỡ giả định "chỉ người có email/SĐT thật mới đăng ký".

**Khắc phục:** chỉ dựa vào User-Agent, bỏ điều kiện thứ ba:

```csharp
var ua = Request.Headers.UserAgent.ToString();
var isMobile = ua.Contains("okhttp", StringComparison.OrdinalIgnoreCase) ||
               ua.Contains("android", StringComparison.OrdinalIgnoreCase);
```

Nếu vẫn muốn hỗ trợ client không gửi User-Agent, dùng header riêng `X-Client-Type: mobile` và yêu cầu nó chỉ khi request thật sự từ app.

### S-06 — HTTP Logging ghi Cookie và Set-Cookie

**Vị trí:** `Program.cs:262-267`, bật ở `:276`

```csharp
logging.RequestHeaders.Add("Cookie");
logging.ResponseHeaders.Add("Set-Cookie");
```

**Phân tích:** ở Development, mọi request Blazor ghi cookie xác thực vào log console/file. Cookie là bearer credential của web. Ai đọc log có thể mạo danh phiên web.

**Khắc phục:** chỉ log header không nhạy cảm; nếu cần debug cookie thì dùng cấu hình riêng và bật tạm thời.

```csharp
logging.RequestHeaders.Add("User-Agent");
logging.ResponseHeaders.Add("Content-Type");
```

### S-07 — Android log toàn bộ request/response kèm token

**Vị trí:** `app/.../core/network/ApiClient.java:53-54`, `:59`

**Phân tích:** `Level.BODY` ghi cả header `Authorization`, body đăng nhập (chứa mật khẩu), và response đăng nhập (chứa Access Token + Refresh Token). Logcat trên máy dev, máy bị root, hoặc công cụ crash report đều đọc được.

**Khắc phục:**

```java
if (BuildConfig.DEBUG) {
    HttpLoggingInterceptor logging = new HttpLoggingInterceptor();
    logging.setLevel(HttpLoggingInterceptor.Level.BASIC); // không ghi body/header
    clientBuilder.addInterceptor(logging);
}
```

Bổ sung `redactHeader("Authorization")` nếu vẫn cần BODY.

### S-08 — Token lưu plaintext trong SharedPreferences, có `allowBackup=true`

**Vị trí:** `TokenManager.java:36`; `AndroidManifest.xml:14`, `:22`

**Phân tích:** `allowBackup="true"` cho phép `adb backup` hoặc backup cloud lấy toàn bộ XML SharedPreferences, trong đó có Access Token và Refresh Token. Kết hợp với `usesCleartextTraffic="true"` (`:22`) và SSL trust-all (`ApiClient.java:82-116`), thiết bị trên mạng công cộng có thể bị MITM.

**Khắc phục:**

1. Đặt `android:allowBackup="false"` hoặc dùng `android:fullBackupContent` loại trừ `secure_token_prefs`.
2. Dùng `EncryptedSharedPreferences` (Jetpack Security) thay `SharedPreferences`.
3. Bỏ trust-all ở build release; chỉ dùng cho debug qua `networkSecurityConfig` với domain `10.0.2.2`.
4. Đặt `usesCleartextTraffic="false"` ở release.

### S-09 — Ảnh minh chứng trả hàng được phục vụ công khai

**Vị trí:** `Program.cs:291` (`UseStaticFiles` trước `UseAuthentication`), `CustomerReturnService.cs:98-122` (ghi vào `wwwroot/images/returns`).

**Phân tích:** ai biết URL đều tải được ảnh, không cần đăng nhập. Tên file có GUID nên khó đoán, nhưng URL có thể lộ qua log, trình duyệt, chia sẻ màn hình, hoặc response JSON.

**Khắc phục:** đặt ảnh ngoài `wwwroot` và phục vụ qua endpoint có `[Authorize]` + kiểm tra chủ sở hữu:

```csharp
[HttpGet("evidence/{fileName}")]
[Authorize]
public async Task<IActionResult> GetEvidence(string fileName) {
    // kiểm tra fileName thuộc return request của userId hiện tại
    // trả File(...) từ thư mục ngoài wwwroot
}
```

### S-10 — Không phát hiện tái sử dụng Refresh Token

**Vị trí:** `CustomerAuthService.cs:339-342` chỉ trả lỗi khi `IsRevoked`, không thu hồi các token kế nhiệm.

**Phân tích:** nếu kẻ tấn công dùng RT1 trước nạn nhân, RT1 bị revoke và RT2 được cấp. Khi nạn nhân dùng RT1, server báo "đã bị thu hồi" nhưng RT2 của kẻ tấn công vẫn sống. Chuẩn OAuth 2.0 BCP yêu cầu coi đây là dấu hiệu bị xâm nhập và thu hồi toàn bộ family.

**Khắc phục:** thêm cột `FamilyId` (Guid) vào `RefreshTokens`; khi phát hiện dùng token đã revoke, revoke mọi token cùng `FamilyId`.

## 5.4. Nhóm trung bình

### S-11 — `UpdateProfile` bỏ qua số điện thoại và giới tính

**Vị trí:** `CustomerAuthService.cs:451`, `Entities/User.cs:106-114`, `Dtos/User/UpdateProfileDto.cs:9`, `:25`

**Phân tích:** DTO có `PhoneNumber` và `Gender`, validator kiểm tra `PhoneNumber` (`UpdateProfileDtoValidator.cs:21-25`), nhưng `User.UpdateProfile(fullName, address, dateOfBirth)` không nhận phone/gender. Entity cũng không có cột `Gender`. API trả 200 "Cập nhật hồ sơ thành công!" nhưng dữ liệu không đổi.

**Tác động:** lỗi chức năng, không phải lỗ hổng. Người dùng mất niềm tin vì thấy thông báo thành công mà số điện thoại vẫn cũ.

**Khắc phục:** thêm tham số `phoneNumber` vào `UpdateProfile`, gán `user.PhoneNumber`, kiểm tra trùng SĐT trước khi gán (giống đăng ký). Với `Gender`: thêm cột vào `Users` hoặc bỏ khỏi DTO để hợp đồng phản ánh đúng.

### S-12 — Antiforgery được cấu hình nhưng không thực thi cho MVC

**Vị trí:** `Program.cs:100-103`, `:298`; không có `[ValidateAntiForgeryToken]` trong `AuthController`.

**Phân tích:** `UseAntiforgery()` chỉ bảo vệ endpoint có metadata antiforgery. Controller MVC cần attribute `[ValidateAntiForgeryToken]` hoặc `AutoValidateAntiforgeryToken`. Hiện tại không có, nên middleware đi qua.

**Giảm thiểu hiện có:** `SameSite=Lax` (`Program.cs:109`) khiến cookie không được gửi trong POST cross-site. Đây là phòng thủ chính.

**Khắc phục:** thêm `[AutoValidateAntiforgeryToken]` ở cấp controller cho các action dùng cookie, hoặc chấp nhận rủi ro và ghi rõ. Không áp dụng cho endpoint JWT vì không dùng cookie.

### S-13 — Thu hồi token phụ thuộc Access Token còn hạn; không giới hạn số phiên

**Vị trí:** `AuthController.cs:151`, `CustomerAuthService.cs:398-415`, `:177-186` (login tạo token mới, không revoke token cũ).

**Phân tích:** hai vấn đề:

1. `revoke-token` có `[Authorize]`, nên Access Token hết hạn thì không thu hồi được. Token sống tới 14 ngày.
2. Mỗi lần đăng nhập tạo thêm một Refresh Token, không giới hạn. Một user có thể có hàng chục phiên sống song song.

**Khắc phục:**

- Cho phép revoke bằng chính Refresh Token mà không cần Access Token hợp lệ (dùng một endpoint `[AllowAnonymous]` nhưng yêu cầu đúng cặp token, hoặc chấp nhận rủi ro thấp vì cần biết token).
- Khi login, revoke các token cũ của cùng `DeviceInfo` hoặc giới hạn tối đa 5 phiên/user.

### S-14 — Tạo phiếu trả hàng thiếu transaction và không bắt lỗi unique

**Vị trí:** `CustomerReturnService.cs:96-129` (ghi file), `:188-189` (ghi DB), `ReturnRequestConfig.cs:13` (unique OrderId), `ReturnRequestsController.cs:48-54` (không try/catch).

**Phân tích:** hai request đồng thời cùng vượt qua `order.ReturnRequest == null`, một request ghi DB thành công, request còn lại ném `DbUpdateException` do unique index. Controller không bắt nên trả 500. Ngoài ra, nếu ghi DB thất bại sau khi đã ghi ảnh, file rác còn lại.

**Khắc phục:**

```csharp
try {
    _dbContext.ReturnRequests.Add(returnRequest);
    await _dbContext.SaveChangesAsync();
} catch (DbUpdateException ex) when (IsUniqueViolation(ex)) {
    return ApiResponse<ReturnRequestSummaryDto>.FailureResult(
        "Đơn hàng này đã có yêu cầu đổi trả được ghi nhận trước đó.");
}
```

Và bọc phần ghi file + DB trong `try/finally` để xóa file nếu DB thất bại.

### S-15 — `OnValidatePrincipal` tự viết thay thế validator mặc định, gây truy vấn DB mỗi request

**Vị trí:** `Program.cs:72-75`, `:129-145`

**Phân tích:** `AddIdentity` gắn `SecurityStampValidator.ValidatePrincipalAsync` vào event `OnValidatePrincipal` với chu kỳ 10 phút. Việc gán lại `options.Events.OnValidatePrincipal` ở `:129` **thay thế** handler đó bằng handler tự viết, chạy **mọi request**. Hệ quả:

- Bảo mật tốt hơn: cookie bị thu hồi ngay khi stamp đổi.
- Hiệu năng kém hơn: mỗi request Blazor tốn một truy vấn `FindByIdAsync`.
- Cấu hình `ValidationInterval = 10 phút` không còn tác dụng như tên gọi.

**Khắc phục:** nếu muốn giữ chu kỳ 10 phút, gọi lại validator mặc định:

```csharp
options.Events.OnValidatePrincipal = async context => {
    await SecurityStampValidator.ValidatePrincipalAsync(context);
    // bổ sung kiểm tra riêng nếu cần
};
```

### S-16 — Hardcode thời hạn Refresh Token, bỏ qua cấu hình

**Vị trí:** `CustomerAuthService.cs:175`, `:256`, `:365` dùng `AddDays(14)`; `JwtSettings.cs:12` có `RefreshTokenExpirationDays`; `appsettings.json:25` đặt 14.

**Phân tích:** giá trị cấu hình trùng với hardcode nên hiện tại không sai. Nhưng nếu đổi `appsettings.json` thành 7, DB vẫn ghi 14. Đây là lỗi cấu hình tiềm ẩn.

**Khắc phục:** thay cả ba chỗ bằng `_jwtSettings.RefreshTokenExpirationDays`.

### S-17 — Port HTTPS hardcode và HSTS chưa đủ mạnh cho production

**Vị trí:** `Program.cs:259` (`HttpsPort = 7188`), `:248-253` (HSTS 60 ngày)

**Phân tích:** port hardcode làm hỏng triển khai sau reverse proxy hoặc đổi port. HSTS 60 ngày ngắn hơn khuyến nghị 1 năm cho production.

**Khắc phục:** đọc port từ cấu hình; đặt `MaxAge = TimeSpan.FromDays(365)` khi production.

## 5.5. Nhóm thấp

### S-18 — Android trust-all SSL và cho phép cleartext

**Vị trí:** `ApiClient.java:82-116`, `AndroidManifest.xml:22`

**Phân tích:** `X509TrustManager` rỗng chấp nhận mọi chứng chỉ; `HttpsURLConnection.setDefaultSSLSocketFactory` ảnh hưởng toàn cục, kể cả Glide. Trong dev với chứng chỉ tự ký của `10.0.2.2` là cần thiết, nhưng nếu lọt vào release thì mất toàn bộ bảo vệ TLS.

**Khắc phục:** tách `networkSecurityConfig` cho debug, chỉ tin `10.0.2.2`; release dùng trust mặc định.

### S-19 — Liệt kê tài khoản qua thông báo đăng ký

**Vị trí:** `CustomerAuthService.cs:208-221`

**Phân tích:** thông báo "Email này đã được sử dụng..." và "Số điện thoại này đã được sử dụng..." cho phép dò xem một email/SĐT có tài khoản hay không. Với đồ án, đây là đánh đổi hợp lý để UX tốt. Với hệ thống thật, nên dùng thông báo chung "Nếu thông tin hợp lệ, tài khoản sẽ được tạo" và gửi email xác nhận.

### S-20 — Lockout có thể bị lợi dụng để khóa tài khoản người khác

**Vị trí:** `Program.cs:61-63`, `CustomerAuthService.cs:135`

**Phân tích:** kẻ tấn công biết email/SĐT của nạn nhân, gửi 5 mật khẩu sai → tài khoản bị khóa 15 phút. Lặp lại liên tục → nạn nhân không đăng nhập được. Đây là tấn công DoS vào tính khả dụng.

**Giảm thiểu:** đã có lockout 15 phút (không phải vĩnh viễn). Khắc phục đầy đủ: rate limit theo IP, CAPTCHA sau 3 lần sai, thông báo cho người dùng qua email.

## 5.6. Bảng tổng hợp 20 phát hiện

| Mã | Mức | Vị trí | Tóm tắt | Ưu tiên |
|---|---|---|---|---|
| S-01 | Nghiêm trọng | `appsettings.json:23` | Khóa JWT trong source | 1 |
| S-02 | Cao | `RefreshToken.cs:12` | Refresh token plaintext | 2 |
| S-03 | Cao | `Program.cs:184-213` | Access token không thu hồi được | 3 |
| S-04 | Trung bình | `Program.cs:184-213` | Không kiểm tra IsActive mỗi request | 8 |
| S-05 | Cao | `AuthController.cs:96-99` | Bỏ OTP là thành mobile | 4 |
| S-06 | Trung bình | `Program.cs:262-267` | Log cookie | 9 |
| S-07 | Cao | `ApiClient.java:53-54` | Log token/mật khẩu | 5 |
| S-08 | Cao | `TokenManager.java:36`, Manifest | Token plaintext + backup | 6 |
| S-09 | Trung bình | `Program.cs:291` | Ảnh minh chứng công khai | 10 |
| S-10 | Cao | `CustomerAuthService.cs:339-342` | Không phát hiện reuse | 7 |
| S-11 | Trung bình | `CustomerAuthService.cs:451` | Bỏ qua phone/gender | 11 |
| S-12 | Trung bình | `Program.cs:298` | Antiforgery không thực thi | 12 |
| S-13 | Trung bình | `AuthController.cs:151` | Revoke cần AT hợp lệ, không giới hạn phiên | 13 |
| S-14 | Trung bình | `CustomerReturnService.cs:188` | Thiếu transaction, trả 500 | 14 |
| S-15 | Trung bình | `Program.cs:129-145` | DB mỗi request, interval vô hiệu | 15 |
| S-16 | Trung bình | `CustomerAuthService.cs:175` | Hardcode 14 ngày | 16 |
| S-17 | Thấp | `Program.cs:259` | Port hardcode, HSTS ngắn | 18 |
| S-18 | Thấp | `ApiClient.java:82-116` | Trust-all SSL | 17 |
| S-19 | Thấp | `CustomerAuthService.cs:208-221` | Liệt kê tài khoản | 19 |
| S-20 | Thấp | `Program.cs:61-63` | Lockout DoS | 20 |

## 5.7. Lộ trình khắc phục đề xuất

**Đợt 1 — trước khi bảo vệ/nộp (1-2 ngày):**

1. S-01: chuyển khóa ra biến môi trường, đổi khóa mới, ghi rõ trong README.
2. S-07: hạ log Android xuống BASIC, chỉ bật BODY khi debug.
3. S-05: bỏ điều kiện OTP rỗng khỏi `isMobile`.

**Đợt 2 — trong tuần (3-5 ngày):**

4. S-02: băm refresh token.
5. S-08: tắt backup, chuyển sang EncryptedSharedPreferences.
6. S-10: thêm `FamilyId` và revoke family khi reuse.

**Đợt 3 — hoàn thiện (1-2 tuần):**

7. S-03/S-04: cân nhắc kiểm tra stamp mỗi request hoặc chấp nhận cửa sổ 5 phút có tài liệu.
8. S-09: endpoint ảnh có xác thực.
9. S-11, S-13, S-14, S-16: sửa lỗi chức năng và transaction.
10. S-12, S-15, S-17, S-18, S-19, S-20: ghi nhận, xử lý theo thời gian.

---

# Chương 6 — MA TRẬN TRUY VẾT VÀ KIỂM THỬ

## 6.1. Ma trận truy vết 5 màn hình

| Màn hình | Endpoint | Bảng đọc | Bảng ghi | Service | Test case liên quan |
|---|---|---|---|---|---|
| MH01 Splash | `GET /api/Auth/me` | `Users`, `UserRoles`, `Roles` | — | `GetCurrentUserAsync` | TC-MH01-01 … TC-MH01-10 |
| MH02 Login | `POST /api/Auth/mobile-login` | `Users`, `UserRoles`, `Roles` | `Users.LastLoginAt`, `RefreshTokens` | `LoginCustomerJwtAsync` | TC-MH02-01 … TC-MH02-10 |
| MH02 Login | `POST /api/Auth/refresh-token` | `RefreshTokens`, `Users` | `RefreshTokens` (revoke + create) | `RefreshTokenAsync` | TC-MH02-07, TC-MH02-08 |
| MH02 Login | `POST /api/Auth/revoke-token` | `RefreshTokens` | `RefreshTokens.RevokedAt` | `RevokeTokenAsync` | TC-MH02-10 |
| MH03 Register | `POST /api/Auth/register` | `Users` | `Users`, `UserRoles`, `RefreshTokens` | `RegisterCustomerAsync` | TC-MH03-01 … TC-MH03-10 |
| MH10 Profile | `GET /api/Auth/me` | `Users`, `UserRoles` | — | `GetCurrentUserAsync` | TC-MH10-01 |
| MH10 Profile | `PUT /api/Auth/profile` | `Users` | `Users` | `UpdateProfileAsync` | TC-MH10-02 … TC-MH10-04 |
| MH10 Profile | `PUT /api/Auth/change-password` | `Users` | `Users.PasswordHash`, `Users.SecurityStamp` | `ChangePasswordAsync` | TC-MH10-05 … TC-MH10-07 |
| MH10 Profile | `POST /api/Auth/revoke-token` | `RefreshTokens` | `RefreshTokens.RevokedAt` | `RevokeTokenAsync` | TC-MH10-09, TC-MH10-10 |
| MH13 Return | `GET /api/orders/{id}` | `Orders`, `OrderItems`, `Products`, `Shipments`, `ShippingProviders` | — | `GetOrderByIdAsync` | TC-MH13-02, TC-MH13-09 |
| MH13 Return | `POST /api/ReturnRequests` | `Orders`, `OrderItems`, `ReturnRequests` | `ReturnRequests`, file ảnh | `CreateReturnRequestAsync` | TC-MH13-03 … TC-MH13-08 |
| MH13 Return | `GET /api/ReturnRequests/my-returns` | `ReturnRequests`, `Orders` | — | `GetMyReturnRequestsAsync` | TC-MH13-01, TC-MH13-10 |

## 6.2. Kiểm thử bảo mật bằng dòng lệnh

### 6.2.1. Chuẩn bị

```bash
BASE="https://localhost:7188"
# Bỏ qua chứng chỉ tự ký khi test local
CURL="curl -k -s"
```

### 6.2.2. Đăng nhập và lấy token

```bash
$CURL -X POST "$BASE/api/Auth/mobile-login" \
  -H "Content-Type: application/json" \
  -H "User-Agent: okhttp/4.12.0" \
  -d '{"emailOrPhone":"jackacevn@gmail.com","password":"12345"}'
```

Kỳ vọng: `200`, `data.accessToken` có 3 phần, `data.refreshToken` dài 88 ký tự, `data.accessTokenExpiration` là thời điểm UTC.

### 6.2.3. Kiểm tra token hết hạn

```bash
# Chờ hơn 5 phút hoặc giảm AccessTokenExpirationMinutes xuống 1
$CURL "$BASE/api/Auth/me" -H "Authorization: Bearer $AT"
```

Kỳ vọng: `401`. Sau đó gọi refresh:

```bash
$CURL -X POST "$BASE/api/Auth/refresh-token" \
  -H "Content-Type: application/json" \
  -d "{\"accessToken\":\"$AT\",\"refreshToken\":\"$RT\"}"
```

Kỳ vọng: `200`, cặp token mới. Gọi lại refresh với cặp cũ: kỳ vọng `401` vì `RT` cũ đã bị revoke.

### 6.2.4. Kiểm tra IDOR trên đơn hàng

```bash
# Dùng token của user A, truy cập đơn của user B
$CURL "$BASE/api/orders/999" -H "Authorization: Bearer $AT_A"
```

Kỳ vọng: `404` với message "Không tìm thấy đơn hàng hoặc đơn hàng không thuộc về bạn." — chứng minh điều kiện `UserId` hoạt động (`CustomerOrderService.cs:308`).

### 6.2.5. Kiểm tra trùng phiếu trả

```bash
# Gửi hai lần cùng orderId
$CURL -X POST "$BASE/api/ReturnRequests" \
  -H "Authorization: Bearer $AT" -H "Content-Type: application/json" \
  -d '{"orderId":1,"reason":"Sách bị rách","bankName":"VCB","bankAccountNumber":"0123456789","bankAccountHolder":"NGUYEN VAN A","items":[{"productId":1,"quantity":1}]}'
```

Kỳ vọng lần 1: `200`; lần 2: `400` "Đơn hàng này đã có yêu cầu đổi trả được ghi nhận trước đó." Nếu lần 2 trả `500`, đó là S-14.

### 6.2.6. Kiểm tra chữ ký token

```bash
# Sửa một ký tự trong payload, giữ nguyên signature
$CURL "$BASE/api/Auth/me" -H "Authorization: Bearer $TAMPERED"
```

Kỳ vọng: `401`. Nếu `200`, cấu hình `ValidateIssuerSigningKey` bị tắt — kiểm tra `Program.cs:192`.

### 6.2.7. Kiểm tra claim `alg`

Tạo token với header `{"alg":"none"}` và không có signature. Kỳ vọng: `401`. Đây là kiểm tra cho `JwtTokenService.cs:106-107`.

### 6.2.8. Kiểm tra OTP (S-05)

```bash
$CURL -X POST "$BASE/api/Auth/register" \
  -H "Content-Type: application/json" \
  -H "User-Agent: Mozilla/5.0" \
  -d '{"fullName":"Test OTP","email":"otp-test@example.com","phoneNumber":"0900000001","password":"abc123","confirmPassword":"abc123"}'
```

Kỳ vọng **đúng thiết kế hiện tại**: `200` (OTP bị bỏ qua). Kỳ vọng **sau khi sửa**: `400` "Vui lòng nhập mã OTP".

## 6.3. Câu lệnh SQL kiểm tra toàn vẹn

```sql
-- 1. Đơn hàng mồ côi (không có user) — phải rỗng
SELECT o.OrderId, o.OrderCode
FROM Orders o
LEFT JOIN Users u ON u.Id = o.UserId
WHERE u.Id IS NULL;

-- 2. Phiếu trả trỏ tới đơn không tồn tại — phải rỗng
SELECT r.ReturnRequestId, r.OrderId
FROM ReturnRequests r
LEFT JOIN Orders o ON o.OrderId = r.OrderId
WHERE o.OrderId IS NULL;

-- 3. Một đơn có nhiều phiếu trả — phải rỗng (đã có unique index)
SELECT OrderId, COUNT(*) AS SoPhieu
FROM ReturnRequests
GROUP BY OrderId
HAVING COUNT(*) > 1;

-- 4. Phiếu trả vượt quá tổng đơn — phải rỗng
SELECT r.ReturnRequestId, r.RefundAmount, o.TotalAmount
FROM ReturnRequests r
JOIN Orders o ON o.OrderId = r.OrderId
WHERE r.RefundAmount > o.TotalAmount;

-- 5. Refresh token còn sống của một user
SELECT Id, JwtId, CreatedAt, ExpiresAt, RevokedAt, DeviceInfo
FROM RefreshTokens
WHERE UserId = '<guid>'
ORDER BY CreatedAt DESC;

-- 6. Token đã hết hạn nhưng chưa bị đánh dấu thu hồi
SELECT COUNT(*) AS TokenHetHanChuaRevoke
FROM RefreshTokens
WHERE RevokedAt IS NULL AND ExpiresAt < GETUTCDATE();

-- 7. Đơn Completed nhưng chưa có phiếu trả (ứng viên cho MH13)
SELECT o.OrderId, o.OrderCode, o.TotalAmount
FROM Orders o
LEFT JOIN ReturnRequests r ON r.OrderId = o.OrderId
WHERE o.Status = 3 AND r.ReturnRequestId IS NULL;

-- 8. Địa chỉ mặc định trùng lặp (vi phạm bất biến)
SELECT UserId, COUNT(*) AS SoDiaChiMacDinh
FROM CustomerAddresses
WHERE IsDefault = 1
GROUP BY UserId
HAVING COUNT(*) > 1;

-- 9. Số điện thoại trùng lặp (không có unique index)
SELECT PhoneNumber, COUNT(*) AS SoLuong
FROM Users
WHERE PhoneNumber IS NOT NULL AND PhoneNumber <> ''
GROUP BY PhoneNumber
HAVING COUNT(*) > 1;

-- 10. Phiếu trả có ProofImageUrl vượt 500 ký tự (nguy cơ truncation)
SELECT ReturnRequestId, LEN(ProofImageUrl) AS DoDai
FROM ReturnRequests
WHERE LEN(ProofImageUrl) > 500;
```

## 6.4. Checklist nghiệm thu 5 màn hình

| STT | Hạng mục | Cách kiểm | Kỳ vọng |
|---|---|---|---|
| 1 | Đăng nhập đúng | Nhập seed account | Vào Home, token lưu đủ |
| 2 | Đăng nhập sai 5 lần | Nhập sai liên tiếp | Khóa 15 phút, thông báo số phút |
| 3 | Splash khi token hết hạn | Chờ 5 phút, mở lại app | Tự refresh, không bắt đăng nhập lại |
| 4 | Splash khi refresh token bị revoke | Revoke trong DB, mở app | Về Login, token local bị xóa |
| 5 | Đăng ký trùng email | Dùng email seed | 400, lỗi hiện dưới ô Email |
| 6 | Đăng ký trùng SĐT | Dùng SĐT seed | 400, lỗi hiện dưới ô SĐT |
| 7 | Đăng ký hợp lệ | Email mới | Vào Home ngay, có token |
| 8 | Cập nhật hồ sơ | Đổi tên, địa chỉ, ngày sinh | 200, giao diện đổi ngay |
| 9 | Đổi avatar | Chọn ảnh > 5MB | Client nén trước, server nhận |
| 10 | Đổi mật khẩu | Đổi rồi đăng nhập lại | Bắt buộc đăng nhập lại, mật khẩu mới hoạt động |
| 11 | Đăng xuất | Bấm Đăng xuất | Revoke thành công, về Login, Back không quay lại |
| 12 | Đăng xuất offline | Tắt mạng rồi đăng xuất | Vẫn về Login, token local xóa |
| 13 | Mở MH13 từ MH10 | Bấm "Yêu cầu đổi trả của tôi" | Form ẩn, chỉ hiện lịch sử |
| 14 | Mở MH13 từ MH12 | Bấm "Trả hàng" đơn Completed | Form hiện, đúng sản phẩm |
| 15 | Gửi phiếu trả hợp lệ | Chọn món, lý do, bank, ảnh | 200, phiếu mới ở đầu lịch sử |
| 16 | Gửi trùng phiếu | Gửi lần 2 cùng đơn | 400 thân thiện, không 500 |
| 17 | Đơn chưa Completed | Truyền orderId Pending | Nút gửi bị khóa |
| 18 | Ảnh minh chứng sai định dạng | Gửi chuỗi Base64 rác | 400, thông báo định dạng |
| 19 | Token giả | Sửa payload | 401 |
| 20 | Truy cập đơn người khác | Đổi orderId | 404 |

---

# PHỤ LỤC A — DANH MỤC FILE VÀ DÒNG ĐÃ THAM CHIẾU

| File | Dòng | Nội dung |
|---|---|---|
| `WebApp.Api/Program.cs` | 25-28 | Fallback authorization policy |
| | 30-31 | DbContext SQL Server |
| | 34-48 | CORS |
| | 51-69 | Identity options |
| | 54, 58 | RequireDigit, RequiredLength |
| | 61-63 | Lockout |
| | 66 | RequireUniqueEmail |
| | 72-75 | SecurityStampValidatorOptions |
| | 79-97 | DataProtection |
| | 100-103 | Antiforgery |
| | 105-146 | Cookie configuration |
| | 107-115 | Tên, HttpOnly, SameSite, Secure, Path, hạn |
| | 118-127 | 401/403 thay redirect |
| | 129-145 | OnValidatePrincipal tự viết |
| | 148-149 | Bind MailSettings, JwtSettings |
| | 152-154 | SmartAuthScheme, key bytes |
| | 156-161 | Default schemes |
| | 162-183 | PolicyScheme selector |
| | 184-213 | AddJwtBearer |
| | 188-197 | TokenValidationParameters |
| | 200-212 | OnMessageReceived cho SignalR |
| | 215 | AddControllers |
| | 218-219 | HttpContextAccessor, CurrentUserService |
| | 222-233 | DI service |
| | 242 | SignalR |
| | 245 | FluentValidation |
| | 248-260 | HSTS, HttpsRedirection |
| | 262-267 | HttpLogging |
| | 272-302 | Pipeline thực thi |
| `WebApp.Api/Services/Implementations/JwtTokenService.cs` | 21-29 | Constructor, kiểm tra khóa |
| | 31-75 | GenerateAccessToken |
| | 33-34 | jti, expiresAt |
| | 36-48 | Claims |
| | 51-54 | Role claims |
| | 56-57 | HS256 signing |
| | 59-68 | Token descriptor |
| | 70-74 | Tạo và trả token |
| | 77-81 | GenerateRefreshToken |
| | 83-118 | GetPrincipalFromExpiredToken |
| | 88-98 | TokenValidationParameters |
| | 96 | ValidateLifetime = false |
| | 106-107 | Kiểm tra alg |
| `WebApp.Api/Services/Implementations/CustomerAuthService.cs` | 42-114 | Login cookie |
| | 116-204 | Login JWT |
| | 118-119 | Tìm theo email/phone |
| | 135 | CheckPasswordSignIn |
| | 137-157 | Lockout và đếm lần sai |
| | 160-168 | RecordLoginSuccess |
| | 170-186 | Sinh và lưu token |
| | 188-201 | AuthResponseDto |
| | 206-303 | Register |
| | 208-221 | Kiểm tra trùng email/phone |
| | 226-230 | Tạo user |
| | 237-248 | CreateAsync + role |
| | 252-285 | Nhánh mobile |
| | 286-302 | Nhánh web |
| | 305-396 | Refresh |
| | 321-337 | Tìm và đối chiếu token |
| | 339-359 | Revoked, expired, IsActive, stamp |
| | 361-378 | Rotation |
| | 398-415 | Revoke |
| | 417-439 | GetCurrentUser |
| | 441-521 | UpdateProfile |
| | 451 | Gọi User.UpdateProfile |
| | 459-498 | Xử lý avatar |
| | 523-541 | ChangePassword |
| | 531 | ChangePasswordAsync |
| | 538 | UpdateSecurityStampAsync |
| | 543-573 | WriteAuthCookieAsync |
| `WebApp.Api/Controllers/Customer/AuthController.cs` | 45-62 | CustomerLogin cookie |
| | 67-86 | MobileLogin |
| | 91-121 | Register, isMobile |
| | 96-99 | Điều kiện isMobile |
| | 126-145 | RefreshToken |
| | 150-167 | RevokeToken |
| | 172-193 | GetCurrentUser |
| | 198-222 | UpdateProfile |
| | 227-251 | ChangePassword |
| | 256-262 | Logout cookie |
| `WebApp.Api/Controllers/Customer/ReturnRequestsController.cs` | 13-16 | Attributes |
| | 32-55 | Create |
| | 60-76 | MyReturns |
| `WebApp.Api/Controllers/Customer/OrdersController.cs` | 74-90 | GetOrderById |
| `WebApp.Api/Services/Implementations/CustomerReturnService.cs` | 27-206 | CreateReturnRequest |
| | 30-33 | Query kèm điều kiện sở hữu |
| | 41-50 | Status và trùng phiếu |
| | 56-92 | Tính RefundAmount |
| | 96-132 | Lưu ảnh, ghép ProofImageUrl |
| | 135-149 | Ghép và cắt Reason |
| | 152-171 | Tách BankAccountInfo |
| | 174-189 | Tạo entity |
| | 208-231 | MyReturns |
| | 233-251 | Map status, bank info |
| `WebApp.Api/Services/Implementations/CustomerOrderService.cs` | 300-346 | GetOrderByIdAsync |
| `WebApp.Api/Data/AppDbContext.cs` | 10 | Kế thừa IdentityDbContext |
| | 19-71 | DbSet nghiệp vụ |
| | 78-97 | Tên bảng Identity |
| | 99 | ApplyConfigurationsFromAssembly |
| `WebApp.Api/Data/Configurations/UserConfig.cs` | 11-23 | Cột và độ dài |
| `WebApp.Api/Data/Configurations/RefreshTokenConfig.cs` | 11-48 | Bảng, unique token, FK |
| `WebApp.Api/Data/Configurations/OrderConfig.cs` | 11-30 | Unique OrderCode, FK |
| `WebApp.Api/Data/Configurations/OrderItemConfig.cs` | 11-22 | FK |
| `WebApp.Api/Data/Configurations/ReturnRequestConfig.cs` | 11-39 | Unique OrderId, FK |
| `WebApp.Api/Data/Configurations/CustomerAddressConfig.cs` | 11-23 | FK |
| `WebApp.Api/Data/Configurations/ShipmentConfig.cs` | 11-33 | Unique OrderId |
| `WebApp.Api/Data/Configurations/ProductConfig.cs` | 11-47 | Decimal, filtered index |
| `WebApp.Api/Entities/User.cs` | 10-16 | Thuộc tính |
| | 75-94 | EnsureCanLogin, RecordLoginSuccess |
| | 106-119 | UpdateProfile, UpdateAvatar |
| `WebApp.Api/Entities/RefreshToken.cs` | 10-26 | Thuộc tính và computed |
| | 31-68 | Create, Revoke |
| `WebApp.Api/Entities/ReturnRequest.cs` | 8-40 | Toàn bộ entity |
| `WebApp.Api/Entities/Order.cs` | 8-44 | Toàn bộ entity |
| `WebApp.Api/Entities/OrderItem.cs` | 8-20 | Toàn bộ entity |
| `WebApp.Shared/Dtos/Common/AuthResponseDto.cs` | 6-20 | Hợp đồng trả về |
| `WebApp.Shared/Dtos/User/UpdateProfileDto.cs` | 6-36 | DTO hồ sơ |
| `WebApp.Shared/Dtos/User/ChangePasswordDto.cs` | 4-18 | DTO đổi mật khẩu |
| `WebApp.Shared/Dtos/Customer/Auth/RegisterDto.cs` | 4-33 | DTO đăng ký |
| `WebApp.Shared/Dtos/Customer/Auth/CustomerLoginDto.cs` | 4-15 | DTO đăng nhập |
| `WebApp.Shared/Dtos/Customer/Auth/RefreshTokenRequestDto.cs` | 8-15 | DTO refresh |
| `WebApp.Shared/Dtos/Customer/Order/CreateReturnRequestDto.cs` | 10-90 | DTO trả hàng và summary |
| `WebApp.Shared/Validations/User/UpdateProfileDtoValidator.cs` | 13-34 | Rule hồ sơ |
| `WebApp.Shared/Validations/User/ChangePasswordDtoValidator.cs` | 10-20 | Rule đổi mật khẩu |
| `WebApp.Shared/Validations/Customer/Auth/RegisterDtoValidator.cs` | 10-31 | Rule đăng ký |
| `WebApp.Shared/Validations/Customer/Order/CreateReturnRequestDtoValidator.cs` | 14-56 | Rule trả hàng |
| `WebApp.Shared/Utilities/ImageSignatureHelper.cs` | 19-75 | Kiểm tra magic bytes |
| `WebApp.Api/appsettings.json` | 20-26 | JwtSettings |
| `app/.../core/network/ApiClient.java` | 48-75 | Khởi tạo Retrofit |
| | 53-54 | Log BODY |
| | 82-116 | Trust-all SSL |
| `app/.../core/network/AuthInterceptor.java` | 28-43 | Gắn Bearer |
| `app/.../core/network/TokenAuthenticator.java` | 43-98 | Refresh khi 401 |
| | 114-125 | Điều hướng Login |
| `app/.../core/local/TokenManager.java` | 36 | SharedPreferences |
| | 131-142 | isLoggedIn |
| | 148-167 | isAccessTokenExpired |
| | 172-174 | clearTokens |
| `app/.../core/network/AppApiService.java` | 18-44 | 7 endpoint auth |
| | 158-174 | 3 endpoint đơn/trả hàng |
| `app/src/main/AndroidManifest.xml` | 14, 22 | allowBackup, cleartext |

---

# PHỤ LỤC B — THUẬT NGỮ VÀ MÃ HTTP

## B.1. Thuật ngữ

| Thuật ngữ | Giải thích |
|---|---|
| Access Token (AT) | JWT ngắn hạn (5 phút) gửi kèm mọi request để chứng minh danh tính |
| Refresh Token (RT) | Chuỗi ngẫu nhiên dài hạn (14 ngày) dùng để xin AT mới |
| `jti` | JWT ID, định danh duy nhất của một AT |
| Rotation | Mỗi lần refresh, RT cũ bị thu hồi và RT mới được phát |
| SecurityStamp | Chuỗi trong `Users` đổi khi mật khẩu/2FA thay đổi; dùng để vô hiệu phiên cũ |
| PolicyScheme | Scheme "ảo" chọn scheme thật (Bearer hoặc Cookie) theo request |
| Fallback policy | Chính sách mặc định áp cho mọi endpoint không có `[Authorize]`/`[AllowAnonymous]` |
| IDOR | Insecure Direct Object Reference — truy cập dữ liệu người khác bằng cách đổi ID |
| CSRF | Cross-Site Request Forgery — lợi dụng cookie của nạn nhân để gửi request |
| Magic bytes | Vài byte đầu file dùng để nhận dạng định dạng thật (JPEG `FF D8 FF`) |
| HS256 | HMAC-SHA256, ký và xác thực bằng cùng một khóa đối xứng |
| Clock skew | Dung sai thời gian khi kiểm tra `exp`/`nbf`; hiện đặt 0 |

## B.2. Mã HTTP dùng trong phạm vi

| Mã | Ý nghĩa | Nơi phát sinh |
|---|---|---|
| 200 | Thành công | `Ok(response)` |
| 307 | Chuyển HTTP sang HTTPS | `UseHttpsRedirection` |
| 400 | Dữ liệu sai hoặc nghiệp vụ từ chối | Validation, service failure |
| 401 | Chưa đăng nhập hoặc token không hợp lệ | JwtBearer, `Unauthorized(...)` |
| 403 | Đã đăng nhập nhưng không đủ quyền | Cookie access denied |
| 404 | Không tìm thấy tài nguyên | `OrdersController.cs:86` |
| 500 | Lỗi không xử lý | Exception thoát ra ngoài |

## B.3. Bảng tra nhanh "triệu chứng → nguyên nhân"

| Triệu chứng | Nguyên nhân thường gặp | Nơi kiểm tra |
|---|---|---|
| Mọi request trả 401 dù vừa đăng nhập | Token không được gắn, hoặc hết hạn | `AuthInterceptor.java:32-40`, `Program.cs:188-195` |
| Đăng nhập đúng nhưng `role` rỗng | Role chưa gán khi seed/đăng ký | `CustomerAuthService.cs:244-248` |
| Refresh trả "không khớp Access Token" | Gửi AT khác lần với RT | `CustomerAuthService.cs:334-337` |
| Refresh trả "phiên hết hiệu lực" | Đã đổi mật khẩu, stamp đổi | `CustomerAuthService.cs:355-359` |
| Sửa SĐT không có tác dụng | `UpdateProfile` bỏ qua phone | `CustomerAuthService.cs:451` |
| Ảnh đại diện không đổi dù báo thành công | Base64 sai định dạng, exception bị nuốt | `CustomerAuthService.cs:467-497` |
| Gửi phiếu trả lần 2 trả 500 | Unique index ném exception chưa bắt | `CustomerReturnService.cs:188`, S-14 |
| MH13 không hiện sản phẩm | `order.items` rỗng do đơn không có OrderItems | `CustomerOrderService.cs:315-321` |
| Nút gửi trả hàng bị khóa | Đơn không ở `Status = 3` | `CustomerReturnService.cs:41-44` |
| Splash luôn về Login dù còn token | `isLoggedIn()` sai hoặc `/me` trả 401 | `TokenManager.java:131-142` |

---

**HẾT TÀI LIỆU**

*Tài liệu được lập bằng cách đọc trực tiếp mã nguồn tại thời điểm 23/11/2026. Nếu mã nguồn thay đổi, số dòng có thể lệch; khi đó cần đối chiếu lại theo tên symbol thay vì số dòng.*

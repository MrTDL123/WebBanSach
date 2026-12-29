Bước 1: Mấy cái cấu hình nhạy cảm (SecretKey, Password) nằm trong appsettings.json đã xóa rồi. Khi pull về thành công lưu ý thêm 2 cấu hình trên vào secret bằng 2 lệnh sau:

# Thay <JWT_SECRET_KEY_MOI_IT_NHAT_32_KY_TU> bằng khóa mới (>= 32 ký tự, sinh bằng RandomNumberGenerator)
dotnet user-secrets set "JwtSettings:SecretKey" "<JWT_SECRET_KEY_MOI_IT_NHAT_32_KY_TU>" --project "WebApp.Api\WebApp.Api.csproj"


# Thay <MAT_KHAU_UNG_DUNG_GMAIL_MOI> bằng App Password mới của Gmail
dotnet user-secrets set "MailSettings:Password" "<MAT_KHAU_UNG_DUNG_GMAIL_MOI>" --project "WebApp.Api\WebApp.Api.csproj"

Bước 2: Nhớ Update-Database vì đã thêm/sửa nhiều migrations

using WebApp.Api.Services.Interfaces;
using WebApp.Shared.Utilities;

namespace WebApp.Api.Services.Implementations
{
    public class FileStorageService : IFileStorageService
    {
        private readonly IWebHostEnvironment _environment;
        public FileStorageService(IWebHostEnvironment environment)
        {
            _environment = environment;
        }

        public async Task<string> SaveBase64ImageAsync(string base64Data, string subfolder, string prefix)
        {
            // Xử lý lưu File Ảnh An Toàn (Nếu có gửi dữ liệu Base64)
            var commaIndex = base64Data.IndexOf(',');
            var cleanBase64 = commaIndex >= 0 ? base64Data[(commaIndex + 1)..] : base64Data;
            var bytes = Convert.FromBase64String(cleanBase64);

            // Kiểm tra dung lượng tối đa 5MB
            if (bytes.Length > 5 * 1024 * 1024)
            {
                throw new InvalidOperationException("Kích thước ảnh không được vượt quá 5MB");
            }

            // Kiểm tra Magic Bytes nhị phân và xác định đuôi file thật (chống upload file độc giả dạng ảnh)
            var extension = ImageSignatureHelper.TryGetImageExtension(bytes);
            if (extension is null)
            {
                throw new InvalidOperationException("Định dạng của file không hợp lệ.");
            }

            var webRoot = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
            // Chuẩn hóa webRoot và kiểm tra canonical path để chặn Path Traversal
            var webRootFull = Path.GetFullPath(webRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var folderFull = Path.GetFullPath(Path.Combine(webRootFull, subfolder));
            if (!folderFull.StartsWith(webRootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Đường dẫn lưu trữ không hợp lệ.");
            }

            if (!Directory.Exists(folderFull))
            {
                Directory.CreateDirectory(folderFull);
            }

            // Đổi tên file thành GUID ngẫu nhiên + đúng đuôi thực tế (Chống Path Traversal)
            /*
                Ý nghĩa: Tạo ra một tên file hoàn toàn ngẫu nhiên và duy nhất 
                    bằng mã GUID.

                ⚠️ Nếu thiếu: Nếu dùng tên file do người dùng gửi lên, 
                    hacker có thể đặt tên file là ../../appsettings.json 
                    hoặc ../../Program.cs. Khi Server lưu file, nó sẽ 
                    ghi đè và phá hủy mã nguồn hoặc làm lộ mật khẩu Database của bạn!
             */
            var fileName = $"{prefix}_{Guid.NewGuid():N}{extension}";
            var filePath = Path.GetFullPath(Path.Combine(folderFull, fileName));
            if (!filePath.StartsWith(webRootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Đường dẫn lưu trữ không hợp lệ.");
            }

            await File.WriteAllBytesAsync(filePath, bytes);
            return $"/{subfolder.Replace("\\", "/").Trim('/')}/{fileName}";
        }

        // 🔥 BƯỚC DỌN RÁC TỰ ĐỘNG: Xóa ảnh cũ khỏi đĩa cứng (nếu đã từng có ảnh trước đó)
        public void DeletePhysicalFile(string? relativeUrl)
        {
            if (string.IsNullOrEmpty(relativeUrl)) return;

            var webRoot = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
            var webRootFull = Path.GetFullPath(webRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(webRootFull, relativeUrl.TrimStart('/')));

            // Chỉ xóa file nằm trong webRoot, chặn Path Traversal kiểu ../../appsettings.json
            if (!fullPath.StartsWith(webRootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (File.Exists(fullPath)) File.Delete(fullPath);
        }

        public void DeletePhysicalFolder(string? relativeFolderPath)
        {
            if (string.IsNullOrEmpty(relativeFolderPath)) return;

            var webRoot = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
            var webRootFull = Path.GetFullPath(webRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(webRootFull, relativeFolderPath.TrimStart('/')));

            // Chỉ xóa thư mục nằm trong webRoot, chặn Path Traversal
            if (!fullPath.StartsWith(webRootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (Directory.Exists(fullPath)) Directory.Delete(fullPath, recursive: true);
            // recursive: true nghĩa là xóa luôn cả thư mục và tất cả file bên trong!
        }
    }
}

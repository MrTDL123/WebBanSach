using FluentValidation;
using WebApp.Shared.Utilities;
using System;
using System.Collections.Generic;
using System.Text;
using WebApp.Shared.Dtos.Management.ContentAndMarketing;

namespace WebApp.Shared.Validations.Management.ContentAndMarketing
{
    public class CreateFreeBookDtoValidator : AbstractValidator<CreateFreeBookDto>
    {
        private const int MaxBase64ImageLength = 7 * 1024 * 1024; // ~5MB
        public CreateFreeBookDtoValidator()
        {
            RuleFor(x => x.Title)
                .NotEmpty().WithMessage("Tên sách 0 đồng không được để trống")
                .MaximumLength(255).WithMessage("Tên sách tối đa 255 ký tự");
            RuleFor(x => x.AuthorName)
                .NotEmpty().WithMessage("Tên tác giả không được để trống")
                .MaximumLength(150).WithMessage("Tên tác giả tối đa 150 ký tự");
            RuleFor(x => x.Condition)
                .NotEmpty().WithMessage("Vui lòng nhập tình trạng sách (ví dụ: Mới 100%, Cũ 90%...)")
                .MaximumLength(100).WithMessage("Tình trạng sách tối đa 100 ký tự");
            // Kiểm tra ảnh bìa upload (nếu có chọn ảnh)
            When(x => !string.IsNullOrEmpty(x.CoverImageBase64), () =>
            {
                RuleFor(x => x.CoverImageBase64)
                    .Must(base64 => base64!.Length <= MaxBase64ImageLength)
                    .WithMessage("Kích thước ảnh bìa không được vượt quá 5MB")
                    .Must(ImageSignatureHelper.IsValidImageBase64).WithMessage("Ảnh đại diện không hợp lệ hoặc không đúng định dạng (chỉ chấp nhận PNG, JPG, JPEG, WEBP)");
            });
        }
    }
}

using System.ComponentModel.DataAnnotations;

namespace DocSecureV2.Application.DTOs
{
    public class ResetPasswordDto
    {
        [Required(ErrorMessage = "Vui lòng nhập Email")]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Thiếu mã xác nhận (Token)")]
        public string Token { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới")]
        [MinLength(6, ErrorMessage = "Mật khẩu phải dài ít nhất 6 ký tự")]
        public string NewPassword { get; set; } = string.Empty;
    }
}
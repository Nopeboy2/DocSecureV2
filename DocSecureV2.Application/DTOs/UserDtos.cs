using System;
using System.ComponentModel.DataAnnotations;

namespace DocSecureV2.Application.DTOs
{
    // DTO dùng cho API Tạo mới User
    public class CreateUserDto
    {
        [Required(ErrorMessage = "Họ tên là bắt buộc")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email là bắt buộc")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Mật khẩu là bắt buộc")]
        [MinLength(6, ErrorMessage = "Mật khẩu phải có ít nhất 6 ký tự")]
        public string Password { get; set; } = string.Empty;

        public int DepartmentId { get; set; }

        public string Role { get; set; } = "Staff"; // Mặc định là Staff
    }

    // DTO dùng cho API Cập nhật User
    public class UpdateUserDto
    {
        public Guid Id { get; set; }

        [Required]
        public string FullName { get; set; } = string.Empty;

        public int DepartmentId { get; set; }

        public string Role { get; set; } = "Staff";
    }

    // DTO dùng cho API Admin đổi mật khẩu User
    public class AdminResetPasswordDto
    {
        [Required]
        [MinLength(6, ErrorMessage = "Mật khẩu mới phải có ít nhất 6 ký tự")]
        public string NewPassword { get; set; } = string.Empty;
    }
}
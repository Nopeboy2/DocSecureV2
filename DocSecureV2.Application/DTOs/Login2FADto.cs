using System.ComponentModel.DataAnnotations;

namespace DocSecureV2.Application.DTOs
{
    public class Login2FADto
    {
        [Required]
        public string TempToken { get; set; } = string.Empty; // SessionId tạm thời

        [Required]
        public string Code { get; set; } = string.Empty; // Mã PIN 6 số
    }

    public class Resend2FADto
    {
        [Required]
        public string TempToken { get; set; } = string.Empty;
    }
}
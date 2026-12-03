namespace DocSecureV2.Application.DTOs;

public static class DocumentUploadLimits
{
    public const int MaxFileBytes = 4 * 1024 * 1024;
    // Leave room for form fields and multipart headers below Vercel's request limit.
    public const int MaxRequestBytes = MaxFileBytes + 128 * 1024;
}

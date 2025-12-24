namespace DocSecureV2.Application.Interfaces
{
    public interface IFileStorageService
    {
        // Upload file và trả về tên file đã lưu
        Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType);

        // Lấy link download bảo mật (có hạn giờ)
        Task<string> GetPresignedUrlAsync(string objectName, bool isDownload = true);
        Task<Stream> GetFileStreamAsync(string objectName);
    }
}
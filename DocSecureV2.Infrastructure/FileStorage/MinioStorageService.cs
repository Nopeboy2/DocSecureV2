using DocSecureV2.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Minio;
using Minio.DataModel.Args;

namespace DocSecureV2.Infrastructure.FileStorage
{
    public class MinioStorageService : IFileStorageService
    {
        private readonly IMinioClient _minioClient;
        private readonly string _bucketName;

        public MinioStorageService(IConfiguration configuration)
        {
            var section = configuration.GetSection("MinioSettings");
            _bucketName = section["BucketName"]!;

            _minioClient = new MinioClient()
                .WithEndpoint(section["Endpoint"])
                .WithCredentials(section["AccessKey"], section["SecretKey"])
                .WithSSL(false) // Localhost không có SSL
                .Build();
        }

        private async Task EnsureBucketExistsAsync()
        {
            var found = await _minioClient.BucketExistsAsync(new BucketExistsArgs().WithBucket(_bucketName));
            if (!found)
            {
                await _minioClient.MakeBucketAsync(new MakeBucketArgs().WithBucket(_bucketName));

                // Set Policy để bucket này KHÔNG public (Chỉ authenticated user mới lấy được qua presigned url)
                // Mặc định MinIO là private rồi nên không cần set thêm cũng được.
            }
        }

        public async Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType)
        {
            await EnsureBucketExistsAsync();
            var extension = Path.GetExtension(fileName).ToLower();

            // 2. Tạo tên mới: GUID + Đuôi thật
            var objectName = $"{Guid.NewGuid()}{extension}";

            var putObjectArgs = new PutObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithStreamData(fileStream)
                .WithObjectSize(fileStream.Length)
                .WithContentType(contentType);

            await _minioClient.PutObjectAsync(putObjectArgs);
            return objectName;
        }

        public async Task<string> GetPresignedUrlAsync(string objectName, bool isDownload = true)
        {
            // Nếu isDownload = true -> attachment (Tải về)
            // Nếu isDownload = false -> inline (Xem trên trình duyệt)
            string dispositionType = isDownload ? "attachment" : "inline";

            var headers = new Dictionary<string, string>
            {
                { "response-content-disposition", $"{dispositionType}; filename=\"{objectName}\"" }
            };

            var args = new PresignedGetObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithExpiry(300) // Link sống 5 phút
                .WithHeaders(headers);

            return await _minioClient.PresignedGetObjectAsync(args);
        }
    }
}
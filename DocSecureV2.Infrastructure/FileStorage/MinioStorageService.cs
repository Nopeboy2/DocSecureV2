using DocSecureV2.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Minio;
using Minio.DataModel.Args;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace DocSecureV2.Infrastructure.FileStorage
{
    public class MinioStorageService : IFileStorageService
    {
        private readonly IMinioClient _minioClient;
        private readonly string _bucketName;

        public MinioStorageService(IConfiguration configuration)
        {
            var settings = MinioSettings.Load(configuration);
            _bucketName = settings.BucketName;

            _minioClient = new MinioClient()
                .WithEndpoint(settings.Endpoint)
                .WithCredentials(settings.AccessKey, settings.SecretKey)
                .WithSSL(settings.UseSSL);
            if (!string.IsNullOrWhiteSpace(settings.Region))
                _minioClient.WithRegion(settings.Region);
            _minioClient = _minioClient.Build();
        }

        public async Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType)
        {
            bool found = await _minioClient.BucketExistsAsync(
                new BucketExistsArgs().WithBucket(_bucketName));

            if (!found)
            {
                await _minioClient.MakeBucketAsync(
                    new MakeBucketArgs().WithBucket(_bucketName));
            }

            var objectName = $"{Guid.NewGuid()}{Path.GetExtension(fileName)}";

            var putObjectArgs = new PutObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithStreamData(fileStream)
                .WithObjectSize(fileStream.Length)
                .WithContentType(contentType);

            await _minioClient.PutObjectAsync(putObjectArgs);
            return objectName;
        }

        public async Task<string> GetPresignedUrlAsync(string objectName, bool isDownload)
        {
            var args = new PresignedGetObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithExpiry(60 * 60 * 24);

            if (isDownload)
            {
                args = args.WithHeaders(new Dictionary<string, string>
                {
                    { "response-content-disposition", $"attachment; filename=\"{objectName}\"" }
                });
            }

            return await _minioClient.PresignedGetObjectAsync(args);
        }

        public async Task DeleteFileAsync(string objectName)
        {
            await _minioClient.RemoveObjectAsync(
                new RemoveObjectArgs()
                    .WithBucket(_bucketName)
                    .WithObject(objectName));
        }

        // =================== FIX CHUẨN Ở ĐÂY ===================
        public async Task<Stream> GetFileStreamAsync(string objectName)
        {
            // Không dùng using – để controller dispose
            var memoryStream = new MemoryStream();

            var args = new GetObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithCallbackStream(stream =>
                {
                    // ❗ CALLBACK PHẢI SYNC
                    stream.CopyTo(memoryStream);
                });

            await _minioClient.GetObjectAsync(args);

            memoryStream.Position = 0;
            return memoryStream;
        }
    }
}

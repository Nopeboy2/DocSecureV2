using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using DocumentFormat.OpenXml.Packaging;

namespace DocSecureV2.Infrastructure.AI
{
    public interface IAiService
    {
        Task<string> AnalyzeContentAsync(Stream? fileStream, string contentType, string prompt);
        Task<string> ListAvailableModelsAsync();
    }

    public class GeminiService : IAiService
    {
        private readonly string _apiKey;
        private readonly string _modelId;
        private readonly HttpClient _httpClient;

        public GeminiService(IConfiguration configuration)
        {
            Console.WriteLine("=========== GEMINI SERVICE CONSTRUCTOR ===========");
            Console.WriteLine($">>> ProcessId              = {Environment.ProcessId}");
            Console.WriteLine($">>> MachineName            = {Environment.MachineName}");
            Console.WriteLine($">>> ASPNETCORE_ENVIRONMENT = {Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")}");

            // 🔍 LOG CONFIG NGUỒN
            Console.WriteLine(">>> CONFIG SOURCE CHECK");
            Console.WriteLine($">>> appsettings ModelId        = {configuration["GeminiSettings:ModelId"]}");
            Console.WriteLine($">>> ENV GeminiSettings__ModelId= {Environment.GetEnvironmentVariable("GeminiSettings__ModelId")}");

            _apiKey = configuration["GeminiSettings:ApiKey"] ?? "";

            var rawModel = configuration["GeminiSettings:ModelId"] ?? "gemini-1.5-flash";
            Console.WriteLine($">>> Model(raw)   = {rawModel}");

            _modelId = rawModel.Replace("models/", "").Trim();
            Console.WriteLine($">>> Model(final) = {_modelId}");

            Console.WriteLine("=================================================");

            _httpClient = new HttpClient();
        }
        private static string ExtractDocxText(Stream stream)
        {
            if (stream.CanSeek)
                stream.Position = 0;

            using var wordDoc = WordprocessingDocument.Open(stream, false);
            var body = wordDoc.MainDocumentPart?.Document.Body;
            return body?.InnerText ?? "";
        }

        public async Task<string> ListAvailableModelsAsync()
        {
            if (string.IsNullOrEmpty(_apiKey))
                return "Chưa có API Key.";

            var url = $"https://generativelanguage.googleapis.com/v1/models?key={_apiKey}";
            Console.WriteLine(">>> Listing available Gemini models");

            try
            {
                var response = await _httpClient.GetAsync(url);
                var text = await response.Content.ReadAsStringAsync();

                Console.WriteLine($">>> LIST MODELS STATUS = {(int)response.StatusCode} {response.StatusCode}");
                return text;
            }
            catch (Exception ex)
            {
                Console.WriteLine($">>> LIST MODELS ERROR = {ex}");
                return "Lỗi check model: " + ex.Message;
            }
        }

        public async Task<string> AnalyzeContentAsync(Stream? fileStream, string contentType, string prompt)
        {
            Console.WriteLine(">>> AnalyzeContentAsync CALLED");
            Console.WriteLine($">>> ProcessId   = {Environment.ProcessId}");
            Console.WriteLine($">>> Model       = {_modelId}");
            Console.WriteLine($">>> ContentType = {contentType}");
            Console.WriteLine($">>> HasFile     = {fileStream != null}");
            Console.WriteLine($">>> PromptLen   = {prompt?.Length}");

            if (string.IsNullOrEmpty(_apiKey))
                return "Chưa cấu hình Gemini API Key.";

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{_modelId}:generateContent?key={_apiKey}";
            Console.WriteLine($">>> GEMINI MODEL = {_modelId}");

            object payload;

            // =========================
            // 1️⃣ IMAGE (PNG, JPG...)
            // =========================
            if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && fileStream != null)
            {
                using var ms = new MemoryStream();
                await fileStream.CopyToAsync(ms);
                var base64 = Convert.ToBase64String(ms.ToArray());

                Console.WriteLine($">>> ImageSize   = {ms.Length}");

                payload = new
                {
                    contents = new[]
                    {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = contentType,
                                data = base64
                            }
                        }
                    }
                }
            }
                };
            }

            // =========================
            // 2️⃣ DOCX → EXTRACT TEXT
            // =========================
            else if (
                contentType ==
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                && fileStream != null
            )
            {
                Console.WriteLine(">>> DOCX detected → extracting text");

                var docText = ExtractDocxText(fileStream);

                Console.WriteLine($">>> ExtractedTextLength = {docText.Length}");

                if (string.IsNullOrWhiteSpace(docText))
                    return "Không đọc được nội dung DOCX (file rỗng hoặc lỗi).";

                payload = new
                {
                    contents = new[]
                    {
                new
                {
                    parts = new[]
                    {
                        new
                        {
                            text = $"{prompt}\n\nNội dung tài liệu:\n{docText}"
                        }
                    }
                }
            }
                };
            }

            // =========================
            // 3️⃣ TEXT FILE (txt, md…)
            // =========================
            else if (contentType.Contains("text") && fileStream != null)
            {
                if (fileStream.CanSeek)
                    fileStream.Position = 0;

                using var reader = new StreamReader(fileStream);
                var text = await reader.ReadToEndAsync();

                Console.WriteLine($">>> TextFileLength = {text.Length}");

                payload = new
                {
                    contents = new[]
                    {
                new
                {
                    parts = new[]
                    {
                        new
                        {
                            text = $"{prompt}\n\nNội dung văn bản:\n{text}"
                        }
                    }
                }
            }
                };
            }

            // =========================
            // 4️⃣ KHÔNG CÓ FILE
            // =========================
            else
            {
                payload = new
                {
                    contents = new[]
                    {
                new
                {
                    parts = new[]
                    {
                        new { text = prompt }
                    }
                }
            }
                };
            }

            var json = JsonSerializer.Serialize(payload);
            var httpContent = new StringContent(json, Encoding.UTF8, "application/json");

            try
            {
                var response = await _httpClient.PostAsync(url, httpContent);
                var responseText = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine(">>> GEMINI ERROR RESPONSE");
                    Console.WriteLine(responseText);

                    return $"Lỗi AI (Model: {_modelId}, Code: {response.StatusCode}): {responseText}";
                }

                using var doc = JsonDocument.Parse(responseText);

                return doc.RootElement
                           .GetProperty("candidates")[0]
                           .GetProperty("content")
                           .GetProperty("parts")[0]
                           .GetProperty("text")
                           .GetString()
                       ?? "AI không trả về nội dung.";
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> GEMINI EXCEPTION");
                Console.WriteLine(ex);

                return $"Lỗi HTTP khi gọi AI: {ex.Message}";
            }
        }


    }
}

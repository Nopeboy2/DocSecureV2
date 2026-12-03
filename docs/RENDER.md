# Triển khai DocSecureV2 trên Render

Ứng dụng chạy bằng Docker trên một Web Service gói Free tại Singapore. Blueprint `render.yaml` cấu hình cổng, kiểm tra `/health`, tự sinh khóa JWT và lấy URL Render để tạo link đặt lại mật khẩu. Database, kho tài liệu và email dùng các dịch vụ bên ngoài.

## Chuẩn bị dịch vụ

- PostgreSQL: tạo database, lấy kết nối **Direct**, bật TLS. Với Neon, tắt lựa chọn Connection pooling khi lấy thông tin kết nối. Code dùng biến phiên cho RLS nên không dùng endpoint transaction pooling.
- Kho tài liệu: tạo bucket `documents` và khóa đọc/ghi. Với Cloudflare R2, endpoint có dạng `ACCOUNT_ID.r2.cloudflarestorage.com`, region là `auto`.
- Email: tạo API key Resend và xác minh tên miền gửi. Để demo chỉ với tài khoản của bạn, có thể dùng `onboarding@resend.dev`; địa chỉ admin phải trùng email đăng ký Resend để nhận OTP.

Tham khảo: [Neon](https://neon.com/docs/connect/connection-pooling), [R2](https://developers.cloudflare.com/r2/api/s3/api/), [Resend](https://resend.com/docs/knowledge-base/403-error-resend-dev-domain).

## Khởi tạo database trên máy local

Mở PowerShell tại thư mục chứa `DocSecureV2.sln`:

```powershell
Copy-Item render.env.example .env.render
```

Mở `.env.render` và điền `ConnectionStrings__DefaultConnection`, `Seed__AdminEmail`, `Seed__AdminPassword`. Mật khẩu admin cần ít nhất 12 ký tự. File này được Git bỏ qua.

Chuỗi kết nối phải theo cú pháp Npgsql:

```text
Host=HOST_THAT;Port=5432;Database=TEN_DATABASE;Username=TEN_USER;Password=MAT_KHAU;SSL Mode=VerifyFull
```

Chạy một lần với database đích:

```powershell
.\scripts\Initialize-Database.ps1 -Seed
```

Script chạy migrations rồi tạo admin bằng thông tin bạn nhập. Các khóa email, MinIO và JWT chưa cần cho bước khởi tạo database. Script đọc file dưới dạng dữ liệu, không thực thi nội dung file, và khôi phục biến môi trường của PowerShell sau khi hoàn tất. Không chạy đồng thời nhiều tiến trình migrate.

Những lần cập nhật schema sau, chạy lại script không có `-Seed`. Seeder không đặt lại mật khẩu của admin đã tồn tại. Xóa giá trị `Seed__AdminPassword` trong file local sau khi tạo tài khoản.

## Tạo Blueprint trên Dashboard

1. Đăng nhập [Render Dashboard](https://dashboard.render.com/), chọn **New → Blueprint**.
2. Kết nối GitHub và chọn repo `Nopeboy2/DocSecureV2`.
3. Chọn nhánh `codex/render-deploy`, Blueprint Path là `render.yaml`.
4. Xác nhận danh sách tài nguyên chỉ có Web Service `docsecure-v2`, plan **Free**.
5. Điền các trường Render yêu cầu:

| Biến | Giá trị cần nhập |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | Cùng database đã migrate, theo cú pháp Npgsql ở trên |
| `MinioSettings__Endpoint` | Hostname S3 API công khai, bỏ `https://` và đường dẫn |
| `MinioSettings__AccessKey` | Access key của kho lưu trữ |
| `MinioSettings__SecretKey` | Secret key của kho lưu trữ |
| `MinioSettings__Region` | `auto` với R2, hoặc region của nhà cung cấp |
| `EmailSettings__ResendApiKey` | API key Resend |
| `EmailSettings__Mail` | Địa chỉ gửi thuộc tên miền đã xác minh, hoặc địa chỉ demo nêu trên |

6. Chọn **Deploy Blueprint** và xem log build/deploy.

Render tự sinh `JwtSettings__Key`. `App__BaseUrl` tự lấy `RENDER_EXTERNAL_URL`; bạn không cần đoán tên miền trước khi deploy. Không thêm `Seed__AdminPassword` vào Web Service. Nếu bật AI, thêm `GeminiSettings__ApiKey` trong mục Environment sau khi tạo service.

Khi có tên miền riêng cho website, đổi phần `App__BaseUrl` trong `render.yaml` thành `value: https://TEN_MIEN_THAT` rồi deploy lại. Các lần push vào nhánh Blueprint sẽ kích hoạt deploy.

## Kiểm tra sau khi deploy

- Mở URL service kèm `/health`: phải trả `{"status":"ok"}`. Đây là kiểm tra tiến trình đang chạy; chưa xác nhận database hoặc email hoạt động.
- Mở `/Login`, đăng nhập bằng admin vừa tạo và nhận OTP.
- Upload tệp nhỏ, xem trước và tải xuống để kiểm tra database và kho tài liệu. Giới hạn hiện tại là 4 MB mỗi tệp.
- Thử link quên mật khẩu: URL phải bắt đầu bằng địa chỉ HTTPS của website.

Render Free ngủ sau 15 phút không có truy cập, lần mở sau có thể chờ khoảng một phút. Migrations cần chạy từ máy local vì gói Free không có pre-deploy command hoặc shell. Không lưu tài liệu trong filesystem của Web Service; dùng bucket đã cấu hình.

Tài liệu Render: [Blueprint](https://render.com/docs/infrastructure-as-code), [biến môi trường](https://render.com/docs/environment-variables), [giới hạn gói Free](https://render.com/docs/free).

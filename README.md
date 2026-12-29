# CodeLearn Backend

Hệ thống API và xử lý nghiệp vụ cho nền tảng học tập, luyện tập lập trình trực tuyến, thi đấu Coding Contest chuẩn ICPC và trợ lý AI tích hợp RAG của **CodeLearn**.

Dự án được thiết kế theo kiến trúc **Modular Monolith** trên **.NET 10**, tách biệt ranh giới theo từng miền nghiệp vụ nhưng triển khai gọn nhẹ với Docker Compose.

---

## Kiến trúc hệ thống (Modular Monolith)

```text
CodeLearn.sln
├── CodeLearn.Api             # Composition root, Controllers, SignalR Hubs, Middleware, Swagger
├── CodeLearn.Identity        # Xác thực JWT + Refresh Token, phân quyền RBAC, quản lý tài khoản
├── CodeLearn.Learning        # Danh mục, khóa học, chương/bài học, quiz, lộ trình, ghi chú, bookmark
├── CodeLearn.Judge           # Ngân hàng bài tập, test case, hàng đợi & chấm bài sandbox (Judge0), kỳ thi ICPC
├── CodeLearn.AI              # Trợ lý AI học tập theo ngữ cảnh, đồng bộ RAG embedding với pgvector
├── CodeLearn.Analytics       # Thống kê học tập, heatmap hoạt động, bảng xếp hạng, huy hiệu, hồ sơ công khai
├── CodeLearn.CommunityChat   # Phòng chat cộng đồng real-time qua SignalR
└── CodeLearn.Shared          # Base entities, exceptions, shared contracts và các helper dùng chung
```

---

## Công nghệ sử dụng

- **Framework**: .NET 10 (`net10.0`), ASP.NET Core Web API, SignalR
- **Database & Vector Search**: PostgreSQL 16 + `pgvector` (`pgvector/pgvector:pg16`), Entity Framework Core 10
- **Cache**: Redis 7.4 (`redis:7.4-alpine`)
- **Code Execution Sandbox**: Judge0 1.13.1 (`judge0/judge0:1.13.1`)
- **Object Storage**: MinIO (lưu ảnh khóa học, avatar, tài nguyên học tập, icon huy hiệu SVG)
- **Authentication & Security**: JWT Bearer + Refresh Token Rotation, RBAC (`Admin` / `Learner`), Audit Logging
- **API Docs**: OpenAPI / Swagger (`Swashbuckle.AspNetCore`)

---

## Tính năng & bài toán kỹ thuật nổi bật

- **Chấm bài đa ngôn ngữ cô lập (Judge0 Sandbox)**: Hỗ trợ cấu hình ngôn ngữ từ Judge0 catalog, phân tách luồng **Chạy thử (test mẫu)** và **Nộp bài (full test cases)** với giới hạn thời gian & bộ nhớ.
- **Phân tách phạm vi bài tập (`ProblemScope`)**: Tách biệt hoàn toàn `Practice` (ngân hàng luyện tập), `Lesson` (bài tập gắn bài học), và `Contest` (bài thi), đảm bảo toàn vẹn dữ liệu khi đã có bài nộp.
- **Kỳ thi lập trình chuẩn ICPC & Real-time**: Quản lý trạng thái kỳ thi, đăng ký thí sinh, tính điểm AC & Penalty, cập nhật bảng xếp hạng và thông báo tức thời qua SignalR Hubs (`/hubs/notifications`, `/hubs/contests`, `/hubs/chat`).
- **Trợ lý AI tích hợp RAG (`pgvector`)**: Đồng bộ embedding nội dung bài học sang vector store, trả lời theo ngữ cảnh bài học/bài tập với cơ chế kiểm soát gợi ý (không đưa thẳng lời giải hoàn chỉnh).
- **Thành tích & Thống kê**: Tự động xét mở khóa huy hiệu (`SolvedCount`, `TotalPoints`, `LessonsCompleted`, `CoursesCompleted`), tính heatmap hoạt động 365 ngày và xuất hồ sơ năng lực công khai.

---

## Giao diện minh họa (tích hợp cùng CodeLearn Frontend)

### Trang chủ & Danh mục khóa học
| Trang chủ | Danh sách khóa học |
| :---: | :---: |
| ![Trang chủ](./docs/screenshots/home.png) | ![Khóa học](./docs/screenshots/courses.png) |

### Luyện tập thuật toán, IDE & Kỳ thi
| Ngân hàng bài tập | Không gian lập trình IDE |
| :---: | :---: |
| ![Bài tập](./docs/screenshots/problems.png) | ![Coding IDE](./docs/screenshots/coding-ide.png) |

| Kỳ thi lập trình | Thành tích & Huy hiệu |
| :---: | :---: |
| ![Kỳ thi](./docs/screenshots/contests.png) | ![Thành tích](./docs/screenshots/achievements.png) |

### Phân hệ Quản trị & Theo dõi RAG AI
| Tổng quan quản trị | Theo dõi AI & Đồng bộ RAG |
| :---: | :---: |
| ![Admin Dashboard](./docs/screenshots/admin-dashboard.png) | ![AI Monitoring](./docs/screenshots/admin-ai-monitoring.png) |

---

## Hướng dẫn chạy môi trường phát triển

### 1. Yêu cầu môi trường
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Docker & Docker Compose](https://www.docker.com/)

### 2. Cấu hình biến môi trường
Sao chép file mẫu và điền thông tin cấu hình cục bộ:

```bash
cp .env.example .env
```

Các biến quan trọng trong `.env`:
- `POSTGRES_PASSWORD`, `REDIS_PASSWORD`, `JUDGE0_DB_PASSWORD`, `MINIO_ROOT_PASSWORD`
- `JWT_SECRET_KEY` / `Jwt__SecretKey` (tối thiểu 32 ký tự)
- `ConnectionStrings__DefaultConnection`, `ConnectionStrings__Redis`
- `MinIO__Endpoint`, `MinIO__AccessKey`, `MinIO__SecretKey`, `MinIO__BucketName`

### 3. Khởi động hạ tầng bằng Docker Compose

Chạy PostgreSQL (`pgvector`), Redis và MinIO:

```bash
docker compose up -d
```

Nếu chạy kèm hệ thống chấm bài Judge0 (Server + Worker + DB + Redis):

```bash
docker compose --profile judge up -d
```

### 4. Chạy Backend API

```bash
dotnet restore
dotnet run --project CodeLearn.Api
```

Sau khi khởi động, truy cập Swagger UI tại địa chỉ cấu hình (mặc định `http://localhost:5010/swagger` ở môi trường Development).

# CodeLearn Backend

Hệ thống API và xử lý nghiệp vụ cho nền tảng học tập, luyện tập lập trình trực tuyến, thi đấu Coding Contest chuẩn ICPC và trợ lý AI tích hợp RAG của **CodeLearn**.

> **Frontend Repository:** [CodeLearn_Frontend (React 19 + TypeScript + Vite)](https://github.com/NguyenTheMinh030204/CodeLearn_Frontend)

Dự án được xây dựng theo kiến trúc **Modular Monolith** trên **.NET 10**, sử dụng Minimal APIs kết hợp phân tách rõ ranh giới module theo miền nghiệp vụ, tối ưu bảo mật (JWT + Redis session validation, Rate Limiting, Audit Logging) và đóng gói hạ tầng bằng Docker Compose.

---

## Kiến trúc hệ thống

### 1. Sơ đồ tổng quan (Architecture)

```mermaid
flowchart LR
    Client["CodeLearn Frontend<br/>(React + Monaco + SignalR)"] --> API["CodeLearn.Api<br/>(Middleware, Rate Limiter, JWT+Redis Sid)"]

    subgraph Modules["Modular Monolith (.NET 10)"]
        Identity["CodeLearn.Identity"]
        Learning["CodeLearn.Learning"]
        Judge["CodeLearn.Judge"]
        AI["CodeLearn.AI"]
        Analytics["CodeLearn.Analytics"]
        Chat["CodeLearn.CommunityChat"]
        Shared["CodeLearn.Shared"]
    end

    API --> Modules
    Modules --> PG[("PostgreSQL 16 + pgvector")]
    Modules --> Redis[("Redis 7.4<br/>Cache, Presence, Session")]
    Modules --> MinIO[("MinIO Object Storage")]
    Judge --> Judge0["Judge0 Sandbox 1.13.1<br/>(Server + Worker)"]
    AI --> Gemini["Gemini API<br/>(Embeddings & Streaming Chat)"]
```

### 2. Cấu trúc Solution

```text
CodeLearn.sln
├── CodeLearn.Api             # Composition root, Minimal API endpoints, SignalR Hubs, Swagger, Audit & RateLimit middleware
├── CodeLearn.Identity        # Xác thực JWT + Refresh Token rotation, kiểm tra phiên trên Redis, RBAC
├── CodeLearn.Learning        # Danh mục, khóa học, chương/bài học, quiz, lộ trình, ghi chú, bookmark
├── CodeLearn.Judge           # Ngân hàng bài tập (Practice/Lesson/Contest), test case, chấm bài Judge0, kỳ thi ICPC
├── CodeLearn.AI              # Trợ lý AI học tập theo ngữ cảnh, đồng bộ embedding bài học & truy vấn RAG (pgvector)
├── CodeLearn.Analytics       # Dashboard học tập, heatmap 365 ngày, bảng xếp hạng, huy hiệu, hồ sơ công khai
├── CodeLearn.CommunityChat   # Chat cộng đồng theo thời gian thực qua SignalR
└── CodeLearn.Shared          # Base entities, exceptions, ProblemDetails, cache & storage abstractions
```

---

## Công nghệ sử dụng

- **Runtime & Framework**: .NET 10 (`net10.0`), ASP.NET Core Minimal APIs, SignalR
- **Database & Vector Search**: PostgreSQL 16 + `pgvector` (`pgvector/pgvector:pg16`), Entity Framework Core 10
- **Caching & Session**: Redis 7.4 (`redis:7.4-alpine`) — lưu cache, user presence và xác thực `sid` của JWT theo thời gian thực
- **Code Execution Sandbox**: Judge0 1.13.1 (`judge0/judge0:1.13.1`)
- **Object Storage**: MinIO — lưu thumbnail khóa học, avatar, tài nguyên đính kèm và icon huy hiệu SVG
- **API Documentation**: OpenAPI / Swagger (`Swashbuckle.AspNetCore`), hỗ trợ JWT Bearer Authorization trên Swagger UI

---

## Điểm nhấn kỹ thuật

- **Pipeline bảo vệ & chuẩn hóa lỗi**:
  - `GlobalExceptionHandler` chuẩn hóa lỗi về RFC 7807 `ProblemDetails` kèm `errorCode` và `traceId`.
  - `RateLimiter` tách chính sách theo ngữ cảnh: `auth-sensitive` (`10 req/phút` theo IP), `judge-run` (`20 req/phút` theo user), `judge-submit` (`10 req/phút` theo user).
  - `AuditLoggingMiddleware` + `AuditSaveChangesInterceptor` đẩy nhật ký kiểm toán qua `AuditLogBackgroundService` (xử lý bất đồng bộ, kèm `AuditLogCleanupService` tự dọn log cũ).
- **Chấm bài cô lập với Judge0 & Phân tách `ProblemScope`**:
  - Tách biệt 3 phạm vi bài tập (`Practice`, `Lesson`, `Contest`), chặn đổi phạm vi trực tiếp nếu bài đã có bài nộp hoặc đang gắn khóa học/kỳ thi.
  - Phân tách **Chạy thử (test mẫu)** và **Nộp bài (`202 Accepted` + trả kết quả real-time qua `/hubs/judge`)**.
- **Real-time Hubs**: `/hubs/judge` (kết quả chấm bài & bảng xếp hạng kỳ thi), `/hubs/notifications` (thông báo), `/hubs/community-chat` (thảo luận).
- **RAG AI Tutor (`pgvector`)**: Chunk và embedding nội dung bài học sang `pgvector`, tìm ngữ cảnh liên quan và stream câu trả lời kèm cơ chế gợi ý sư phạm.

---

## Tài liệu API (Swagger / OpenAPI) & Health Check

| Nhóm Endpoint / Hub | Phạm vi chính |
| :--- | :--- |
| `/api/v1/auth/*`, `/api/v1/admin/users/*` | Đăng ký, đăng nhập, refresh token, hồ sơ, quản lý người dùng |
| `/api/v1/courses/*`, `/api/v1/lessons/*`, `/api/v1/roadmaps/*` | Khóa học, chương, bài học, quiz, lộ trình, ghi chú, bookmark |
| `/api/v1/problems/*`, `/api/v1/judge/*`, `/api/v1/contests/*` | Ngân hàng bài tập, chạy thử/nộp bài Judge0, kỳ thi ICPC |
| `/api/v1/ai/*`, `/api/v1/admin/ai/*` | Hội thoại AI streaming, đồng bộ & theo dõi RAG embeddings |
| `/api/v1/analytics/*`, `/api/v1/admin/audit-logs/*` | Dashboard, heatmap, bảng xếp hạng, huy hiệu, nhật ký kiểm toán |
| `/hubs/judge`, `/hubs/notifications`, `/hubs/community-chat` | Kết nối SignalR thời gian thực |
| `GET /health` | Kiểm tra trạng thái kết nối PostgreSQL và Redis |

### Ảnh chụp Swagger UI & Health Check thực tế

| Swagger UI — Danh sách API Groups (`CodeLearn API v1`) | Health Check (`GET /health`) |
| :---: | :---: |
| ![Swagger Overview](./docs/screenshots/swagger-overview.png) | ![Health Check](./docs/screenshots/health-check.png) |

| Judge API (`POST /api/v1/judge/submit` — `202 Accepted`) | AI RAG API (`POST /api/v1/ai/chat`) |
| :---: | :---: |
| ![Judge API](./docs/screenshots/swagger-judge.png) | ![AI API](./docs/screenshots/swagger-ai.png) |

| Analytics, Bookmarks & Community Chat APIs |
| :---: |
| ![Analytics API](./docs/screenshots/swagger-analytics.png) |

---

## Hướng dẫn chạy môi trường phát triển

### 1. Yêu cầu môi trường
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Docker & Docker Compose](https://www.docker.com/)

### 2. Cấu hình biến môi trường
Sao chép file mẫu và cập nhật thông tin cấu hình cục bộ:

```bash
cp .env.example .env
```

Các nhóm biến chính trong `.env`:
- **Database & Cache**: `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `ConnectionStrings__DefaultConnection`, `ConnectionStrings__Redis`
- **JWT**: `JWT_SECRET_KEY`, `Jwt__SecretKey` (tối thiểu 32 ký tự), `Jwt__Issuer`, `Jwt__Audience`
- **MinIO**: `MINIO_ROOT_USER`, `MINIO_ROOT_PASSWORD`, `MinIO__Endpoint`, `MinIO__AccessKey`, `MinIO__SecretKey`, `MinIO__BucketName`
- **Judge0 & AI**: `JUDGE0_DB_PASSWORD`, `Ai__ApiKey`

### 3. Khởi động hạ tầng Docker Compose

Khởi động PostgreSQL (`pgvector`), Redis và MinIO:

```bash
docker compose up -d
```

Hoặc chạy kèm đầy đủ Judge0 (Server + Worker + DB + Redis):

```bash
docker compose --profile judge up -d
```

### 4. Khởi chạy API

```bash
dotnet restore
dotnet run --project CodeLearn.Api
```

- API Base URL (Development): `http://localhost:5010`
- Swagger UI: `http://localhost:5010/swagger`
- Health Check: `http://localhost:5010/health`

---

## Liên kết hệ sinh thái CodeLearn
- **Backend API (Repo hiện tại):** [NguyenTheMinh030204/CodeLearn](https://github.com/NguyenTheMinh030204/CodeLearn)
- **Frontend Web App:** [NguyenTheMinh030204/CodeLearn_Frontend](https://github.com/NguyenTheMinh030204/CodeLearn_Frontend)

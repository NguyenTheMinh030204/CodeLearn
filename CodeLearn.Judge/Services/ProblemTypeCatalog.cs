namespace CodeLearn.Judge.Services;

public sealed record ProblemTypeMetaDto(
    string Code,
    string Label,
    string Description,
    string GradingMode,
    bool RequiresSqlInitScript,
    bool SupportsLivePreview);

// Single source of truth for supported problem types, aligned with ck_problems_type in ProblemConfiguration.
public static class ProblemTypeCatalog
{
    public static readonly IReadOnlyList<ProblemTypeMetaDto> All =
    [
        new(
            Code: "Algorithm",
            Label: "Thuật toán & Cấu trúc dữ liệu (Nhập/Xuất chuẩn)",
            Description: "Chấm tự động qua dữ liệu vào/ra chuẩn (stdin/stdout) trên Judge0.",
            GradingMode: "Judge0StdinStdout",
            RequiresSqlInitScript: false,
            SupportsLivePreview: false),
        new(
            Code: "DatabaseSQL",
            Label: "Truy vấn SQL (Cơ sở dữ liệu mẫu)",
            Description: "Chạy script khởi tạo CSDL mẫu rồi thực thi câu truy vấn SQL của học viên trên SQLite.",
            GradingMode: "Judge0Sqlite",
            RequiresSqlInitScript: true,
            SupportsLivePreview: false),
        new(
            Code: "FrontendLogic",
            Label: "Xử lý logic giao diện (JS/TS)",
            Description: "Xử lý logic JavaScript/TypeScript qua Node.js và so khớp kết quả đầu ra.",
            GradingMode: "Judge0StdinStdout",
            RequiresSqlInitScript: false,
            SupportsLivePreview: false),
        new(
            Code: "FrontendUI",
            Label: "Thiết kế giao diện Web (HTML/CSS/React)",
            Description: "Hiển thị khung xem trước trực tiếp HTML/CSS/React ngay trên trình duyệt.",
            GradingMode: "BrowserPreview",
            RequiresSqlInitScript: false,
            SupportsLivePreview: true),
        new(
            Code: "OOP",
            Label: "Lập trình hướng đối tượng (OOP)",
            Description: "Thiết kế lớp, đóng gói, kế thừa, đa hình và kiểm thử qua test case.",
            GradingMode: "Judge0StdinStdout",
            RequiresSqlInitScript: false,
            SupportsLivePreview: false),
        new(
            Code: "DebugFix",
            Label: "Tìm và sửa lỗi mã nguồn",
            Description: "Cung cấp mã nguồn có lỗi sẵn để học viên phát hiện và sửa cho vượt qua test case.",
            GradingMode: "Judge0StdinStdout",
            RequiresSqlInitScript: false,
            SupportsLivePreview: false),
        new(
            Code: "ApiBackend",
            Label: "Xử lý nghiệp vụ Backend / API",
            Description: "Bài toán xử lý nghiệp vụ Backend, phân trang, xác thực hoặc chuẩn hóa dữ liệu.",
            GradingMode: "Judge0StdinStdout",
            RequiresSqlInitScript: false,
            SupportsLivePreview: false)
    ];
}

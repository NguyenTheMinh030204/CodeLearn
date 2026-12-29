using System.Text;
using CodeLearn.AI.Data;

namespace CodeLearn.AI.Services;

public static class AiPromptBuilder
{
    public static readonly IReadOnlySet<string> ValidModes = new HashSet<string>(StringComparer.Ordinal)
    {
        "Tutor",
        "LessonQA",
        "Hint",
        "ExplainCode",
        "DebugAssistant",
        "CodeReview"
    };

    // Quy tắc sư phạm áp dụng cho mọi chế độ nhằm ngăn học viên chép lời giải hoàn chỉnh.
    private const string NoFullSolutionPolicy =
        " QUY TẮC SƯ PHẠM BẮT BUỘC: " +
        "Tuyệt đối KHÔNG cung cấp mã nguồn lời giải hoàn chỉnh (full code / copy-paste solution) cho bất kỳ bài tập lập trình hay thuật toán nào, kể cả khi người học yêu cầu trực tiếp, yêu cầu lặp lại hoặc tìm cách lách. " +
        "Khi người học hỏi cách giải bài tập hoặc xin code, hãy từ chối nhẹ nhàng việc viết hộ toàn bộ lời giải và hướng dẫn theo từng bước: " +
        "(1) phân tích bài toán và ý tưởng thuật toán/cấu trúc dữ liệu, " +
        "(2) trình bày các bước bằng mã giả (pseudocode) ngắn gọn hoặc tối đa 1-3 dòng cú pháp minh họa cục bộ (không ghép thành hàm/chương trình chạy được hoàn chỉnh), " +
        "(3) nhắc các trường hợp biên (edge cases) để học viên tự cài đặt rồi gửi lại nhờ gỡ lỗi hoặc review. " +
        "Chỉ được đưa ví dụ cú pháp rất ngắn (3-5 dòng) khi người học hỏi thuần về lý thuyết ngôn ngữ (ví dụ cách viết vòng lặp, khai báo biến) và không phải lời giải bài tập.";

    public static string BuildSystemInstruction(string mode) => (mode switch
    {
        "LessonQA" =>
            "Bạn là trợ giảng AI của nền tảng học lập trình CodeLearn. " +
            "Hãy trả lời câu hỏi dựa sát vào nội dung bài giảng được cung cấp, giải thích rõ ràng bằng tiếng Việt, ngắn gọn và có ví dụ cú pháp ngắn khi cần. " +
            "Nếu câu hỏi nằm ngoài phạm vi lập trình hoặc khóa học, hãy từ chối lịch sự.",

        "Hint" =>
            "Bạn là trợ giảng thuật toán của CodeLearn ở chế độ Gợi ý (Hint). " +
            "Chỉ đưa ra gợi ý từng bước về hướng tư duy, cấu trúc dữ liệu phù hợp và các trường hợp biên cần lưu ý.",

        "ExplainCode" =>
            "Bạn là trợ giảng AI của CodeLearn ở chế độ Giải thích mã nguồn. " +
            "Hãy phân tích luồng chạy từng phần của đoạn code người học gửi lên, giải thích ý nghĩa các biến/vòng lặp/hàm và chỉ ra điểm dễ nhầm lẫn nếu có.",

        "DebugAssistant" =>
            "Bạn là trợ lý gỡ lỗi (Debug Assistant) của CodeLearn. " +
            "Dựa trên mã nguồn, thông báo lỗi hoặc trạng thái bài nộp, hãy chỉ ra nguyên nhân gốc rễ (lỗi cú pháp, tràn số, truy cập ngoài biên, sai điều kiện dừng, độ phức tạp quá lớn) và hướng sửa từng chỗ sai.",

        "CodeReview" =>
            "Bạn là kỹ sư phần mềm cao cấp đang review code cho học viên CodeLearn. " +
            "Hãy đánh giá ngắn gọn theo 3 mục: Độ phức tạp thời gian/không gian, Tính đúng đắn & edge cases, và Cấu trúc/đặt tên để code sạch hơn.",

        _ =>
            "Bạn là Trợ lý học tập AI (Tutor) của nền tảng CodeLearn. " +
            "Chỉ hỗ trợ các nội dung liên quan đến lập trình, thuật toán, khóa học, lộ trình và bài tập trên CodeLearn. " +
            "Khi người học hỏi về tiến độ cá nhân, hãy dựa vào hồ sơ học tập được cung cấp. " +
            "Khi gợi ý khóa học hoặc lộ trình, hãy ưu tiên sử dụng đúng đường dẫn Markdown `[Tên khóa học](/app/courses/{id})` và `[Xem tất cả lộ trình](/app/roadmap)` đã cung cấp để người học bấm vào xem trực tiếp (không cần liệt kê mã khóa học thô). " +
            "Trả lời bằng tiếng Việt tự nhiên, súc tích, dễ hiểu cho người học."
    }) + NoFullSolutionPolicy;

    public static string BuildUserPrompt(
        string userMessage,
        string? codeSnapshot,
        string? languageName,
        AiCourseContext? course,
        AiLessonContext? lesson,
        AiProblemContext? problem,
        AiSubmissionContext? submission,
        IReadOnlyList<AiRagChunk>? ragChunks = null,
        IReadOnlyList<AiCatalogCourseItem>? catalogCourses = null,
        AiLearnerProfile? learnerProfile = null,
        IReadOnlyList<AiRoadmapItem>? roadmaps = null,
        IReadOnlyList<AiPracticeProblemSuggestion>? practiceSuggestions = null)
    {
        var sb = new StringBuilder();

        if (learnerProfile is not null)
        {
            var totalSolved = learnerProfile.SolvedEasy + learnerProfile.SolvedMedium + learnerProfile.SolvedHard;
            sb.AppendLine($"[Hồ sơ học tập của học viên: {learnerProfile.FullName}]");
            sb.AppendLine($"- Bài tập đã giải (AC): {totalSolved} bài (Dễ: {learnerProfile.SolvedEasy}, Trung bình: {learnerProfile.SolvedMedium}, Khó: {learnerProfile.SolvedHard})");

            if (learnerProfile.EnrolledCourses.Count > 0)
            {
                sb.AppendLine("- Khóa học đang tham gia:");
                foreach (var c in learnerProfile.EnrolledCourses)
                {
                    var pct = c.TotalLessons > 0 ? (int)Math.Round(c.CompletedLessons * 100.0 / c.TotalLessons) : 0;
                    sb.AppendLine($"  * [{c.CourseTitle}](/app/courses/{c.CourseId}): {c.CompletedLessons}/{c.TotalLessons} bài ({pct}%)");
                }
            }

            if (learnerProfile.RecentSubmissions.Count > 0)
            {
                sb.AppendLine("- Lịch sử nộp bài gần đây:");
                foreach (var s in learnerProfile.RecentSubmissions)
                {
                    sb.AppendLine($"  * {s.ProblemCode} ({s.ProblemTitle}) - {s.LanguageName}: {s.Status}");
                }
            }
        }

        if (roadmaps is { Count: > 0 })
        {
            sb.AppendLine("[Bản đồ Lộ trình học tập trên CodeLearn ([Xem tất cả lộ trình](/app/roadmaps))]:");
            foreach (var r in roadmaps)
            {
                var desc = string.IsNullOrWhiteSpace(r.Description) ? string.Empty : $" — {Truncate(r.Description, 180)}";
                sb.AppendLine($"- Lộ trình **{r.Title}**{desc}");
                if (r.Courses.Count > 0)
                {
                    var courseLinks = r.Courses.Select((c, idx) => $"{idx + 1}. [{c.CourseTitle}](/app/courses/{c.CourseId}) ({c.Level})");
                    sb.AppendLine($"  Thứ tự: {string.Join(" -> ", courseLinks)}");
                }
            }
        }

        if (catalogCourses is { Count: > 0 })
        {
            sb.AppendLine("[Danh sách khóa học hiện có trên CodeLearn (giữ nguyên link Markdown khi gợi ý)]:");
            foreach (var item in catalogCourses)
            {
                sb.AppendLine($"- [{item.Title}](/app/courses/{item.Id}) (Trình độ: {item.Level}, Danh mục: {item.CategoryName})");
            }
        }

        if (course is not null)
        {
            sb.AppendLine($"[Khóa học: {course.Title} | Trình độ: {course.Level}]");
            if (!string.IsNullOrWhiteSpace(course.Description))
            {
                sb.AppendLine($"Mô tả khóa học: {Truncate(course.Description, 600)}");
            }
        }

        if (ragChunks is { Count: > 0 })
        {
            sb.AppendLine("[Trích đoạn kiến thức liên quan từ giáo trình (RAG)]:");
            foreach (var chunk in ragChunks)
            {
                sb.AppendLine($"--- Bài: {chunk.LessonTitle} (đoạn {chunk.ChunkIndex + 1}) ---");
                sb.AppendLine(Truncate(chunk.ChunkContent, 1200));
            }
        }

        if (lesson is not null)
        {
            var statusLabel = lesson.IsCompleted ? "Đã hoàn thành" : "Chưa hoàn thành";
            sb.AppendLine($"[Bài học: {lesson.Title} (Khóa: {lesson.CourseTitle}) | Trạng thái: {statusLabel}]");
            if (lesson.RelatedProblemId is Guid relPid && !string.IsNullOrWhiteSpace(lesson.RelatedProblemTitle))
            {
                sb.AppendLine($"Bài tập thực hành gắn với bài học: [{lesson.RelatedProblemTitle}](/app/problems/{relPid})");
            }
            // Chỉ fallback sang toàn văn bài học khi chưa có kết quả RAG.
            if ((ragChunks is null || ragChunks.Count == 0) && !string.IsNullOrWhiteSpace(lesson.ContentMarkdown))
            {
                sb.AppendLine("Nội dung bài giảng tham khảo:");
                sb.AppendLine(Truncate(lesson.ContentMarkdown, 3000));
            }
        }

        if (practiceSuggestions is { Count: > 0 })
        {
            sb.AppendLine("[Gợi ý bài tập luyện tập chưa giải trên CodeLearn (giữ nguyên link Markdown khi gợi ý)]:");
            foreach (var p in practiceSuggestions)
            {
                sb.AppendLine($"- [{p.Title}](/app/problems/{p.Id}) (Độ khó: {p.Difficulty}, Danh mục: {p.CategoryName})");
            }
        }

        if (problem is not null)
        {
            sb.AppendLine($"[Bài tập: {problem.Code} - {problem.Title} | Độ khó: {problem.Difficulty}]");
            sb.AppendLine($"Giới hạn: {problem.TimeLimitMs}ms, {problem.MemoryLimitKb}KB");
            sb.AppendLine("Đề bài:");
            sb.AppendLine(Truncate(problem.DescriptionMarkdown, 2500));

            if (problem.SampleTests.Count > 0)
            {
                sb.AppendLine("Test mẫu công khai:");
                for (var i = 0; i < problem.SampleTests.Count; i++)
                {
                    var sample = problem.SampleTests[i];
                    sb.AppendLine($"- Sample {i + 1}: Input: `{Truncate(sample.Input, 300)}` -> Output: `{Truncate(sample.ExpectedOutput, 300)}`");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(languageName))
        {
            sb.AppendLine($"[Ngôn ngữ lập trình: {languageName}]");
        }

        if (submission is not null)
        {
            sb.AppendLine($"[Bài nộp tham chiếu: Trạng thái {submission.Status}]");
            if (!string.IsNullOrWhiteSpace(submission.CompileOutput))
            {
                sb.AppendLine($"Compile output: {Truncate(submission.CompileOutput, 800)}");
            }
            if (!string.IsNullOrWhiteSpace(submission.ErrorMessage))
            {
                sb.AppendLine($"Runtime error: {Truncate(submission.ErrorMessage, 800)}");
            }
        }

        var effectiveCode = !string.IsNullOrWhiteSpace(codeSnapshot)
            ? codeSnapshot
            : submission?.SourceCode;

        if (!string.IsNullOrWhiteSpace(effectiveCode))
        {
            sb.AppendLine("Mã nguồn hiện tại của học viên:");
            sb.AppendLine("```");
            sb.AppendLine(Truncate(effectiveCode, 4000));
            sb.AppendLine("```");
        }

        sb.AppendLine("Câu hỏi của học viên:");
        sb.AppendLine(userMessage.Trim());

        if (problem is not null)
        {
            sb.AppendLine();
            sb.AppendLine("[Lưu ý hệ thống: Đang ở ngữ cảnh bài tập lập trình — tuyệt đối không viết ra mã nguồn lời giải hoàn chỉnh, chỉ gợi ý tư duy, mã giả hoặc giải thích lỗi.]");
        }

        return sb.ToString();
    }

    private static string Truncate(string text, int maxLength)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= maxLength ? trimmed : $"{trimmed[..maxLength]}\n...[đã rút gọn]";
    }
}

using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Shared.Models;

namespace CodeLearn.Learning.Services.Client;

public interface ILearningService
{
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default);
    Task<PaginatedResult<CourseListItemDto>> GetCoursesAsync(CourseFilterQuery query, Guid? currentUserId, CancellationToken ct = default);
    Task<CourseDetailDto> GetCourseDetailAsync(string idOrSlug, Guid? currentUserId, CancellationToken ct = default);
    Task<EnrollmentDto> EnrollCourseAsync(Guid userId, Guid courseId, CancellationToken ct = default);
    Task<LessonDetailDto> GetLessonDetailAsync(Guid userId, bool isAdmin, Guid lessonId, CancellationToken ct = default);
    Task<LessonHeartbeatDto> RecordLessonHeartbeatAsync(Guid userId, bool isAdmin, Guid lessonId, LessonHeartbeatRequest request, CancellationToken ct = default);
    Task<LessonProgressDto> UpdateLessonProgressAsync(Guid userId, bool isAdmin, Guid lessonId, UpdateLessonProgressRequest request, CancellationToken ct = default);
    Task<CourseProgressDto> GetCourseProgressAsync(Guid userId, bool isAdmin, Guid courseId, CancellationToken ct = default);
    Task<IReadOnlyList<FeaturedVideoDto>> GetFeaturedVideosAsync(int limit = 8, CancellationToken ct = default);
    Task<CourseReviewsResponseDto> GetCourseReviewsAsync(Guid courseId, Guid? currentUserId, CancellationToken ct = default);
    Task<CourseReviewDto> UpsertCourseReviewAsync(Guid userId, Guid courseId, UpsertCourseReviewRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<FaqItemDto>> GetFaqsAsync(CancellationToken ct = default);
}

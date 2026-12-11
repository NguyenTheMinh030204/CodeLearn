using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.DTOs.Client;

namespace CodeLearn.Learning.Services.Admin;

public interface IAdminLearningService
{
    Task<IReadOnlyList<AdminCategoryDto>> GetCategoriesAsync(CancellationToken ct = default);
    Task<AdminCategoryDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct = default);
    Task<AdminCategoryDto> UpdateCategoryAsync(Guid categoryId, UpdateCategoryRequest request, CancellationToken ct = default);
    Task DeleteCategoryAsync(Guid categoryId, CancellationToken ct = default);

    Task<IReadOnlyList<AdminCourseDto>> GetCoursesAsync(AdminCourseFilterQuery query, CancellationToken ct = default);
    Task<AdminCourseDto> CreateCourseAsync(Guid adminUserId, UpsertCourseRequest request, CancellationToken ct = default);
    Task<AdminCourseDto> UpdateCourseAsync(Guid courseId, UpsertCourseRequest request, CancellationToken ct = default);
    Task<AdminCourseDto> UpdateCoursePublishAsync(Guid courseId, bool isPublished, CancellationToken ct = default);
    Task SoftDeleteCourseAsync(Guid courseId, CancellationToken ct = default);
    Task<AdminCourseDto> RestoreCourseAsync(Guid courseId, CancellationToken ct = default);
    Task<IReadOnlyList<AdminCourseEnrollmentDto>> GetCourseEnrollmentsAsync(
        Guid courseId,
        AdminCourseEnrollmentFilterQuery query,
        CancellationToken ct = default);
    Task RemoveCourseEnrollmentAsync(Guid courseId, Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<AdminChapterDto>> GetChaptersAsync(Guid? courseId, CancellationToken ct = default);
    Task<AdminChapterDto> CreateChapterAsync(UpsertChapterRequest request, CancellationToken ct = default);
    Task<AdminChapterDto> UpdateChapterAsync(Guid chapterId, UpsertChapterRequest request, CancellationToken ct = default);
    Task DeleteChapterAsync(Guid chapterId, CancellationToken ct = default);

    Task<IReadOnlyList<AdminLessonDto>> GetLessonsAsync(Guid? chapterId, CancellationToken ct = default);
    Task<AdminLessonDto> CreateLessonAsync(UpsertLessonRequest request, CancellationToken ct = default);
    Task<AdminLessonDto> UpdateLessonAsync(Guid lessonId, UpsertLessonRequest request, CancellationToken ct = default);
    Task<AdminLessonDto> UpdateLessonPublishAsync(Guid lessonId, bool isPublished, CancellationToken ct = default);
    Task DeleteLessonAsync(Guid lessonId, CancellationToken ct = default);
    Task<LessonEmbedResponse> EmbedLessonAsync(Guid lessonId, CancellationToken ct = default);

    Task<IReadOnlyList<AdminLearningResourceDto>> GetResourcesAsync(Guid? lessonId, CancellationToken ct = default);
    Task<AdminLearningResourceDto> CreateResourceAsync(UpsertResourceRequest request, CancellationToken ct = default);
    Task<AdminLearningResourceDto> UpdateResourceAsync(Guid resourceId, UpsertResourceRequest request, CancellationToken ct = default);
    Task DeleteResourceAsync(Guid resourceId, CancellationToken ct = default);

    Task<UploadThumbnailResponse> UploadThumbnailAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        long fileSize,
        CancellationToken ct = default);
}

using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CodeLearn.Learning.Data;

public interface ILearningDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Course> Courses { get; }
    DbSet<Chapter> Chapters { get; }
    DbSet<Lesson> Lessons { get; }
    DbSet<QuizQuestion> QuizQuestions { get; }
    DbSet<QuizOption> QuizOptions { get; }
    DbSet<QuizAttempt> QuizAttempts { get; }
    DbSet<LearningResource> LearningResources { get; }
    DbSet<Enrollment> Enrollments { get; }
    DbSet<LessonProgress> LessonProgresses { get; }
    DbSet<CourseReview> CourseReviews { get; }
    DbSet<FaqItem> FaqItems { get; }
    DbSet<Roadmap> Roadmaps { get; }
    DbSet<RoadmapCourse> RoadmapCourses { get; }
    DatabaseFacade Database { get; }

    Task<IReadOnlyList<RelatedProblemDto>> GetPublishedRelatedProblemsAsync(Guid lessonId, CancellationToken ct = default);
    Task<bool> HasRelatedProblemsAsync(Guid lessonId, CancellationToken ct = default);
    Task<bool> ProblemExistsAsync(Guid problemId, CancellationToken ct = default);
    Task<bool> IsProblemValidForLessonAsync(Guid problemId, CancellationToken ct = default);
    Task AttachProblemToLessonAsync(Guid problemId, Guid lessonId, CancellationToken ct = default);
    Task<bool> CategoryHasProblemsAsync(Guid categoryId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, EnrolledLearnerSummary>> GetEnrolledLearnerSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default);
    Task ReplaceLessonEmbeddingsAsync(
        Guid lessonId,
        IReadOnlyList<(int ChunkIndex, string ChunkContent, float[] Embedding)> chunks,
        CancellationToken ct = default);
    Task<IReadOnlyList<(Guid BadgeId, string Code, string Name)>> EvaluateAndUnlockBadgesForLearningAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

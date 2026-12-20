using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using CodeLearn.Learning.Services.Admin;
using CodeLearn.Learning.Services.Client;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using CodeLearn.Shared.Storage;
using CodeLearn.UnitTests.TestHelpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace CodeLearn.UnitTests.Learning;

public sealed class LearningIntegrityTests
{
    [Fact]
    public async Task AdminLearningService_UpdateAndDeleteResourceWithMismatchedLessonId_ThrowsNotFound()
    {
        var db = Substitute.For<ILearningDbContext>();
        var actualLessonId = Guid.NewGuid();
        var wrongLessonId = Guid.NewGuid();
        var resourceId = Guid.NewGuid();

        var resource = new LearningResource
        {
            Id = resourceId,
            LessonId = actualLessonId,
            Title = "Slides",
            ResourceType = "PDF",
            Url = "https://example.com/slides.pdf"
        };

        var resources = MockDbSetFactory.Create(resource);
        db.LearningResources.Returns(resources);

        var sut = new AdminLearningService(
            db,
            new ConfigurationBuilder().Build(),
            Substitute.For<IStorageService>(),
            Substitute.For<ILessonEmbeddingClient>(),
            Substitute.For<INotificationDispatcher>());

        var updateEx = await Assert.ThrowsAsync<NotFoundException>(() =>
            sut.UpdateResourceAsync(wrongLessonId, resourceId, new UpsertResourceRequest(wrongLessonId, "New", "PDF", "https://example.com/new.pdf", null)));
        Assert.Equal("RESOURCE_NOT_FOUND", updateEx.ErrorCode);

        var deleteEx = await Assert.ThrowsAsync<NotFoundException>(() =>
            sut.DeleteResourceAsync(wrongLessonId, resourceId));
        Assert.Equal("RESOURCE_NOT_FOUND", deleteEx.ErrorCode);
    }

    [Fact]
    public async Task AdminLearningService_CreateLessonWithInvalidLessonType_ThrowsValidationError()
    {
        var db = Substitute.For<ILearningDbContext>();
        var course = new Course { Id = Guid.NewGuid(), Title = "C#", DeletedAt = null };
        var chapter = new Chapter { Id = Guid.NewGuid(), CourseId = course.Id, Course = course, Title = "Ch1", OrderIndex = 1 };

        var chapters = MockDbSetFactory.Create(chapter);
        var lessons = MockDbSetFactory.Create<Lesson>();
        db.Chapters.Returns(chapters);
        db.Lessons.Returns(lessons);

        var sut = new AdminLearningService(
            db,
            new ConfigurationBuilder().Build(),
            Substitute.For<IStorageService>(),
            Substitute.For<ILessonEmbeddingClient>(),
            Substitute.For<INotificationDispatcher>());

        var req = new UpsertLessonRequest(
            chapter.Id,
            "Lesson 1",
            "lesson-1",
            "Markdown content",
            null,
            10,
            1,
            true,
            LessonType: "Quiz");

        var ex = await Assert.ThrowsAsync<AppException>(() => sut.CreateLessonAsync(req));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }

    [Fact]
    public async Task LearningService_RecordLessonHeartbeatOnLockedLesson_ThrowsForbiddenLessonLocked()
    {
        var db = Substitute.For<ILearningDbContext>();
        var userId = Guid.NewGuid();
        var course = new Course { Id = Guid.NewGuid(), Title = "Algorithms", IsPublished = true, DeletedAt = null };
        var chapter = new Chapter { Id = Guid.NewGuid(), CourseId = course.Id, Course = course, OrderIndex = 1 };

        var lesson1 = new Lesson { Id = Guid.NewGuid(), ChapterId = chapter.Id, Chapter = chapter, OrderIndex = 1, IsPublished = true, DurationMinutes = 5 };
        var lesson2 = new Lesson { Id = Guid.NewGuid(), ChapterId = chapter.Id, Chapter = chapter, OrderIndex = 2, IsPublished = true, DurationMinutes = 5 };
        var enrollment = new Enrollment { UserId = userId, CourseId = course.Id };

        var lessons = MockDbSetFactory.Create(lesson1, lesson2);
        var enrollments = MockDbSetFactory.Create(enrollment);
        var progresses = MockDbSetFactory.Create<LessonProgress>();
        db.Lessons.Returns(lessons);
        db.Enrollments.Returns(enrollments);
        db.LessonProgresses.Returns(progresses);

        var sut = new LearningService(
            db,
            Substitute.For<IRedisCacheService>(),
            Substitute.For<IYouTubeStatsClient>(),
            Substitute.For<INotificationDispatcher>());

        var ex = await Assert.ThrowsAsync<ForbiddenException>(() =>
            sut.RecordLessonHeartbeatAsync(userId, isAdmin: false, lesson2.Id, new LessonHeartbeatRequest()));

        Assert.Equal("LESSON_LOCKED", ex.ErrorCode);
    }
}

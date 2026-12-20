using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Judge.DTOs.Contest;
using CodeLearn.Judge.Entities;
using CodeLearn.Judge.Services.Admin;
using CodeLearn.Judge.Services.Client;
using CodeLearn.Judge.Services.Contest;
using CodeLearn.Judge.Services.Judge;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using CodeLearn.UnitTests.TestHelpers;
using NSubstitute;

namespace CodeLearn.UnitTests.Judge;

public sealed class ContestAndAdminIntegrityTests
{
    [Fact]
    public void RankStandings_AssignsStandardCompetitionTieRanks()
    {
        var u1 = Guid.NewGuid();
        var u2 = Guid.NewGuid();
        var u3 = Guid.NewGuid();
        var u4 = Guid.NewGuid();

        var rows = new[]
        {
            new ContestService.RawStandingRow(u1, "Alice", 2, 45, 25, []),
            new ContestService.RawStandingRow(u2, "Bob", 2, 45, 25, []),
            new ContestService.RawStandingRow(u3, "Charlie", 2, 60, 30, []),
            new ContestService.RawStandingRow(u4, "Dave", 1, 10, 10, [])
        };

        var ranked = ContestService.RankStandings(rows, u2);

        Assert.Equal([1, 1, 3, 4], ranked.Select(r => r.Rank).ToArray());
        Assert.True(ranked[1].IsCurrentUser);
    }

    [Fact]
    public async Task ContestService_UpcomingPublishedContest_HidesProblemsInSummaryAndStandings()
    {
        var db = Substitute.For<IJudgeDbContext>();
        var notifications = Substitute.For<INotificationDispatcher>();

        var problem = new Problem
        {
            Id = Guid.NewGuid(),
            Code = "PRB-SEC-1",
            Title = "Secret Contest Problem",
            Difficulty = "Hard",
            IsPublished = true
        };
        var contest = new Contest
        {
            Id = Guid.NewGuid(),
            Code = "CT-001",
            Title = "Upcoming Contest",
            StartAt = DateTimeOffset.UtcNow.AddHours(2),
            EndAt = DateTimeOffset.UtcNow.AddHours(4),
            PenaltyMinutes = 20,
            IsPublished = true,
            Problems =
            [
                new ContestProblem
                {
                    ProblemId = problem.Id,
                    Problem = problem,
                    Label = "A",
                    OrderIndex = 1,
                    Points = 100
                }
            ]
        };

        var contests = MockDbSetFactory.Create(contest);
        var participants = MockDbSetFactory.Create<ContestParticipant>();
        var submissions = MockDbSetFactory.Create<Submission>();
        db.Contests.Returns(contests);
        db.ContestParticipants.Returns(participants);
        db.Submissions.Returns(submissions);
        db.GetUserSummariesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, JudgeUserSummary>());

        var sut = new ContestService(db, notifications);

        var summaryList = await sut.GetPublishedContestsAsync(null);
        var standings = await sut.GetStandingsAsync(contest.Id, null);

        Assert.Single(summaryList);
        Assert.Equal("Upcoming", summaryList[0].Status);
        Assert.Equal(1, summaryList[0].ProblemCount);
        Assert.Empty(summaryList[0].Problems);
        Assert.Empty(standings.Problems);
    }

    [Fact]
    public async Task ContestService_UpdateStartedContestStructure_ThrowsConflict()
    {
        var db = Substitute.For<IJudgeDbContext>();
        var notifications = Substitute.For<INotificationDispatcher>();

        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var contestId = Guid.NewGuid();
        var startAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var endAt = DateTimeOffset.UtcNow.AddHours(2);

        var contest = new Contest
        {
            Id = contestId,
            Code = "CT-002",
            Title = "Running Contest",
            StartAt = startAt,
            EndAt = endAt,
            PenaltyMinutes = 20,
            IsPublished = true
        };
        var existingCp = new ContestProblem { ContestId = contestId, ProblemId = p1, Label = "A", OrderIndex = 1, Points = 100 };
        var prob1 = new Problem { Id = p1, Code = "P1", Title = "P1" };
        var prob2 = new Problem { Id = p2, Code = "P2", Title = "P2" };

        var contests = MockDbSetFactory.Create(contest);
        var contestProblems = MockDbSetFactory.Create(existingCp);
        var problems = MockDbSetFactory.Create(prob1, prob2);
        db.Contests.Returns(contests);
        db.ContestProblems.Returns(contestProblems);
        db.Problems.Returns(problems);

        var sut = new ContestService(db, notifications);
        var req = new UpsertContestRequest(
            "Running Contest",
            null,
            startAt,
            endAt,
            20,
            true,
            [new UpsertContestProblemInput(p2, 100)]);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => sut.UpdateContestAsync(contestId, req));

        Assert.Equal("CONTEST_ALREADY_STARTED", ex.ErrorCode);
    }

    [Fact]
    public async Task JudgeService_ProblemLockedByUpcomingContest_ThrowsNotFound()
    {
        var db = Substitute.For<IJudgeDbContext>();
        var judge0 = Substitute.For<IJudge0Client>();
        var queue = Substitute.For<IJudgeSubmissionQueue>();

        var problemId = Guid.NewGuid();
        var problem = new Problem { Id = problemId, Code = "PRB-UP", Slug = "prb-up", Title = "Hidden", IsPublished = true };
        var upcomingContest = new Contest
        {
            Id = Guid.NewGuid(),
            IsPublished = true,
            StartAt = DateTimeOffset.UtcNow.AddHours(1),
            EndAt = DateTimeOffset.UtcNow.AddHours(3)
        };
        var cp = new ContestProblem { ContestId = upcomingContest.Id, Contest = upcomingContest, ProblemId = problemId };

        var problems = MockDbSetFactory.Create(problem);
        var contestProblems = MockDbSetFactory.Create(cp);
        db.Problems.Returns(problems);
        db.ContestProblems.Returns(contestProblems);

        var sut = new JudgeService(db, judge0, queue);

        var ex = await Assert.ThrowsAsync<NotFoundException>(() => sut.GetProblemDetailAsync(problemId.ToString(), null));

        Assert.Equal("PROBLEM_NOT_FOUND", ex.ErrorCode);
    }

    [Fact]
    public async Task JudgeService_RunCodeOnFrontendUiProblem_ThrowsUnsupportedProblemType()
    {
        var db = Substitute.For<IJudgeDbContext>();
        var judge0 = Substitute.For<IJudge0Client>();
        var queue = Substitute.For<IJudgeSubmissionQueue>();

        var problemId = Guid.NewGuid();
        var problem = new Problem
        {
            Id = problemId,
            Code = "UI-001",
            Title = "Build a Button",
            ProblemType = "FrontendUI",
            IsPublished = true
        };

        var problems = MockDbSetFactory.Create(problem);
        var contestProblems = MockDbSetFactory.Create<ContestProblem>();
        db.Problems.Returns(problems);
        db.ContestProblems.Returns(contestProblems);

        var sut = new JudgeService(db, judge0, queue);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            sut.RunCodeAsync(Guid.NewGuid(), new RunCodeRequest(problemId, Guid.NewGuid(), "<button>Hi</button>", null)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("UNSUPPORTED_PROBLEM_TYPE", ex.ErrorCode);
    }

    [Fact]
    public async Task AdminJudgeService_UpdateTestCase_RejectsProblemReassignmentAndContentChangeWithSubmissions()
    {
        var db = Substitute.For<IJudgeDbContext>();
        var judge0 = Substitute.For<IJudge0Client>();

        var problemId = Guid.NewGuid();
        var tcId = Guid.NewGuid();
        var tc = new TestCase
        {
            Id = tcId,
            ProblemId = problemId,
            Input = "1 2",
            ExpectedOutput = "3",
            IsSample = true,
            OrderIndex = 1
        };
        var problem = new Problem { Id = problemId, Code = "P1", Title = "Sum" };
        var existingSub = new Submission { Id = Guid.NewGuid(), ProblemId = problemId };

        var testCases = MockDbSetFactory.Create(tc);
        var problems = MockDbSetFactory.Create(problem);
        var subResults = MockDbSetFactory.Create<SubmissionTestResult>();
        var submissions = MockDbSetFactory.Create(existingSub);
        db.TestCases.Returns(testCases);
        db.Problems.Returns(problems);
        db.SubmissionTestResults.Returns(subResults);
        db.Submissions.Returns(submissions);

        var sut = new AdminJudgeService(db, judge0);

        var wrongProblemEx = await Assert.ThrowsAsync<AppException>(() =>
            sut.UpdateTestCaseAsync(tcId, new UpsertTestCaseRequest(Guid.NewGuid(), "1 2", "3", true, null, 1)));
        Assert.Equal(400, wrongProblemEx.StatusCode);

        var hasHistoryEx = await Assert.ThrowsAsync<ConflictException>(() =>
            sut.UpdateTestCaseAsync(tcId, new UpsertTestCaseRequest(problemId, "10 20", "30", true, null, 1)));
        Assert.Equal("TEST_CASE_HAS_SUBMISSIONS", hasHistoryEx.ErrorCode);
    }

    [Fact]
    public async Task AdminJudgeService_DeleteProblemInContest_ThrowsConflict()
    {
        var db = Substitute.For<IJudgeDbContext>();
        var judge0 = Substitute.For<IJudge0Client>();

        var problemId = Guid.NewGuid();
        var problem = new Problem { Id = problemId, Code = "P-CONTEST", Title = "Contest Problem" };
        var cp = new ContestProblem { ContestId = Guid.NewGuid(), ProblemId = problemId };

        var problems = MockDbSetFactory.Create(problem);
        var submissions = MockDbSetFactory.Create<Submission>();
        var contestProblems = MockDbSetFactory.Create(cp);
        db.Problems.Returns(problems);
        db.Submissions.Returns(submissions);
        db.ContestProblems.Returns(contestProblems);

        var sut = new AdminJudgeService(db, judge0);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => sut.DeleteProblemAsync(problemId));

        Assert.Equal("PROBLEM_IN_CONTEST", ex.ErrorCode);
    }
}

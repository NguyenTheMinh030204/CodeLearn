namespace CodeLearn.Judge.DTOs.Contest;

public sealed record ContestProblemItemDto(
    Guid ProblemId,
    string Label,
    int OrderIndex,
    int Points,
    string ProblemCode,
    string ProblemTitle,
    string Difficulty,
    string MyStatus,
    int MyWrongAttempts,
    int? MyAcMinutes);

public sealed record ContestSummaryDto(
    Guid Id,
    string Code,
    string Title,
    string? Description,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int PenaltyMinutes,
    bool IsPublished,
    string Status,
    int ProblemCount,
    int ParticipantCount,
    bool IsRegistered,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ContestProblemItemDto> Problems);

public sealed record ContestStandingProblemCellDto(
    Guid ProblemId,
    string Label,
    bool IsAccepted,
    int? AcMinutes,
    int WrongAttempts,
    int Penalty);

public sealed record ContestStandingRowDto(
    int Rank,
    Guid UserId,
    string FullName,
    int SolvedCount,
    int TotalPenalty,
    bool IsCurrentUser,
    IReadOnlyList<ContestStandingProblemCellDto> ProblemCells);

public sealed record ContestStandingsDto(
    Guid ContestId,
    string ContestCode,
    string ContestTitle,
    string Status,
    int PenaltyMinutes,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    IReadOnlyList<ContestProblemItemDto> Problems,
    IReadOnlyList<ContestStandingRowDto> Rows);

public sealed record UpsertContestProblemInput(
    Guid ProblemId,
    int Points = 100);

public sealed record UpsertContestRequest(
    string Title,
    string? Description,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int PenaltyMinutes,
    bool IsPublished,
    IReadOnlyList<UpsertContestProblemInput> Problems);

public sealed record AdminContestParticipantDto(
    Guid UserId,
    string FullName,
    string Email,
    DateTimeOffset RegisteredAt,
    int SolvedCount,
    int TotalProblems,
    int TotalPoints,
    int TotalPenalty,
    int SubmissionCount,
    DateTimeOffset? LastSubmittedAt);

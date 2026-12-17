using CodeLearn.Learning.DTOs;

namespace CodeLearn.Learning.Services.Roadmap;

public interface IRoadmapService
{
    Task<IReadOnlyList<RoadmapDto>> GetPublishedRoadmapsAsync(Guid? currentUserId, CancellationToken ct = default);
    Task<IReadOnlyList<RoadmapDto>> GetAdminRoadmapsAsync(CancellationToken ct = default);
    Task<RoadmapDto> CreateRoadmapAsync(Guid adminUserId, UpsertRoadmapRequest request, CancellationToken ct = default);
    Task<RoadmapDto> UpdateRoadmapAsync(Guid roadmapId, UpsertRoadmapRequest request, CancellationToken ct = default);
    Task DeleteRoadmapAsync(Guid roadmapId, CancellationToken ct = default);
}

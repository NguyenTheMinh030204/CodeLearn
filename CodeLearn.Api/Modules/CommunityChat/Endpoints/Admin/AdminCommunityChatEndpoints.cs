using System.Security.Claims;
using CodeLearn.CommunityChat.DTOs;
using CodeLearn.CommunityChat.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.CommunityChat.Endpoints.Admin;

public static class AdminCommunityChatEndpoints
{
    public static IEndpointRouteBuilder MapCommunityChatAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/community-chat")
            .WithTags("Admin - Community Chat")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        group.MapGet("/messages", async (
            string? search,
            bool? includeModerated,
            int page,
            int pageSize,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.AdminGetMessagesAsync(
                search,
                includeModerated ?? true,
                page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                ct)))
            .Produces<PagedAdminChatMessagesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/messages/{messageId:guid}/remove", async (
            ClaimsPrincipal user,
            Guid messageId,
            AdminRemoveMessageRequest request,
            ICommunityChatService service,
            CancellationToken ct) =>
        {
            var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(raw, out var adminId))
            {
                throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
            }

            return Results.Ok(await service.AdminRemoveMessageAsync(adminId, messageId, request, ct));
        })
        .Produces<CommunityChatMessageDto>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/members/{userId:guid}/mute", async (
            Guid userId,
            AdminMuteMemberRequest request,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.AdminSetMuteAsync(userId, request, ct)))
            .Produces<CommunityChatStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/members", async (
            string? search,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.AdminGetMembersAsync(search, ct)))
            .Produces<IReadOnlyList<CommunityChatMemberDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPut("/members/{userId:guid}/appearance", async (
            Guid userId,
            AdminUpdateMemberAppearanceRequest request,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.AdminUpdateMemberAppearanceAsync(userId, request, ct)))
            .Produces<CommunityChatMemberDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}

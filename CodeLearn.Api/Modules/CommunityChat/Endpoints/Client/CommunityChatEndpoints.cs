using System.Security.Claims;
using CodeLearn.CommunityChat.DTOs;
using CodeLearn.CommunityChat.Services;
using CodeLearn.Shared.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace CodeLearn.Api.Modules.CommunityChat.Endpoints.Client;

public static class CommunityChatEndpoints
{
    public static IEndpointRouteBuilder MapCommunityChatClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/community-chat")
            .WithTags("Client - Community Chat")
            .RequireAuthorization();

        group.MapGet("/status", async (
            ClaimsPrincipal user,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetStatusAsync(GetRequiredUserId(user), ct)))
            .Produces<CommunityChatStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/join", async (
            ClaimsPrincipal user,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.JoinAsync(GetRequiredUserId(user), ct)))
            .Produces<CommunityChatStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/read", async (
            ClaimsPrincipal user,
            ICommunityChatService service,
            CancellationToken ct) =>
        {
            await service.MarkAsReadAsync(GetRequiredUserId(user), ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/members", async (
            ClaimsPrincipal user,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetMembersAsync(GetRequiredUserId(user), user.IsInRole("Admin"), ct)))
            .Produces<IReadOnlyList<CommunityChatMemberDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/messages", async (
            ClaimsPrincipal user,
            Guid? beforeId,
            int limit,
            ICommunityChatService service,
            CancellationToken ct) =>
        {
            var isAdmin = user.IsInRole("Admin");
            return Results.Ok(await service.GetMessagesAsync(
                GetRequiredUserId(user),
                isAdmin,
                beforeId,
                limit <= 0 ? 40 : limit,
                ct));
        })
        .Produces<IReadOnlyList<CommunityChatMessageDto>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/upload-image", async (
            ClaimsPrincipal user,
            IFormFile file,
            ICommunityChatService service,
            CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            var result = await service.UploadImageAsync(
                GetRequiredUserId(user),
                user.IsInRole("Admin"),
                stream,
                file.ContentType,
                file.Length,
                ct);
            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithMetadata(new RequestSizeLimitAttribute(5 * 1024 * 1024))
        .Produces<UploadChatImageResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/messages", async (
            ClaimsPrincipal user,
            SendCommunityMessageRequest request,
            ICommunityChatService service,
            CancellationToken ct) =>
        {
            var created = await service.SendMessageAsync(
                GetRequiredUserId(user),
                user.IsInRole("Admin"),
                request,
                ct);
            return Results.Created($"/api/v1/community-chat/messages/{created.Id}", created);
        })
        .Produces<CommunityChatMessageDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/messages/{messageId:guid}/recall", async (
            ClaimsPrincipal user,
            Guid messageId,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.RecallMessageAsync(GetRequiredUserId(user), messageId, ct)))
            .Produces<CommunityChatMessageDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/messages/{messageId:guid}/reactions", async (
            ClaimsPrincipal user,
            Guid messageId,
            ToggleReactionRequest request,
            ICommunityChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.ToggleReactionAsync(
                GetRequiredUserId(user),
                user.IsInRole("Admin"),
                messageId,
                request,
                ct)))
            .Produces<CommunityChatMessageDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static Guid GetRequiredUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
    }
}

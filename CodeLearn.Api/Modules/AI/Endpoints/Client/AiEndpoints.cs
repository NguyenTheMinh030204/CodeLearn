using System.Security.Claims;
using CodeLearn.AI.DTOs;
using CodeLearn.AI.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.AI.Endpoints.Client;

public static class AiEndpoints
{
    public static IEndpointRouteBuilder MapAiClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/ai")
            .WithTags("Client - AI")
            .RequireAuthorization();

        group.MapGet("/quota", async (
            ClaimsPrincipal user,
            IAiChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetQuotaAsync(GetRequiredUserId(user), ct)))
            .Produces<AiQuotaDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/conversations", async (
            ClaimsPrincipal user,
            IAiChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetConversationsAsync(GetRequiredUserId(user), ct)))
            .Produces<IReadOnlyList<AiConversationDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/conversations/{conversationId:guid}/messages", async (
            ClaimsPrincipal user,
            Guid conversationId,
            IAiChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetMessagesAsync(conversationId, GetRequiredUserId(user), ct)))
            .Produces<IReadOnlyList<AiMessageDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/chat", async (
            ClaimsPrincipal user,
            SendAiMessageRequest request,
            IAiChatService service,
            CancellationToken ct) =>
            Results.Ok(await service.SendMessageAsync(GetRequiredUserId(user), request, ct)))
            .Produces<SendAiMessageResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapDelete("/conversations/{conversationId:guid}", async (
            ClaimsPrincipal user,
            Guid conversationId,
            IAiChatService service,
            CancellationToken ct) =>
        {
            await service.DeleteConversationAsync(conversationId, GetRequiredUserId(user), ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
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

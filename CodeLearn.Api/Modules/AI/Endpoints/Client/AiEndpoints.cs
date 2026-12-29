using System.Security.Claims;
using System.Text.Json;
using CodeLearn.AI.DTOs;
using CodeLearn.AI.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.AI.Endpoints.Client;

public static class AiEndpoints
{
    private static readonly JsonSerializerOptions SseJsonOptions = new(JsonSerializerDefaults.Web);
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

        group.MapPost("/chat/stream", async (
            HttpContext httpContext,
            ClaimsPrincipal user,
            SendAiMessageRequest request,
            IAiChatService service,
            CancellationToken ct) =>
        {
            var userId = GetRequiredUserId(user);
            await using var enumerator = service.StreamMessageAsync(userId, request, ct).GetAsyncEnumerator(ct);

            // Chờ phần tử đầu tiên trước khi ghi header SSE để lỗi validate/quota vẫn trả đúng mã HTTP ProblemDetails.
            if (!await enumerator.MoveNextAsync())
            {
                return;
            }

            httpContext.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
            httpContext.Response.Headers.CacheControl = "no-cache";
            httpContext.Response.Headers["X-Accel-Buffering"] = "no";

            try
            {
                do
                {
                    var ev = enumerator.Current;
                    var payload = ev.EventType == "done"
                        ? JsonSerializer.Serialize(ev.Completed, SseJsonOptions)
                        : JsonSerializer.Serialize(new { delta = ev.Delta }, SseJsonOptions);

                    await httpContext.Response.WriteAsync($"event: {ev.EventType}\ndata: {payload}\n\n", ct);
                    await httpContext.Response.Body.FlushAsync(ct);
                }
                while (await enumerator.MoveNextAsync());
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Client chủ động đóng/dừng stream.
            }
            catch (AppException ex)
            {
                var errPayload = JsonSerializer.Serialize(new { message = ex.Message, errorCode = ex.ErrorCode }, SseJsonOptions);
                await httpContext.Response.WriteAsync($"event: error\ndata: {errPayload}\n\n", CancellationToken.None);
                await httpContext.Response.Body.FlushAsync(CancellationToken.None);
            }
            catch (Exception)
            {
                var errPayload = JsonSerializer.Serialize(
                    new { message = "Đã xảy ra lỗi trong quá trình phản hồi AI.", errorCode = "AI_STREAM_ERROR" },
                    SseJsonOptions);
                await httpContext.Response.WriteAsync($"event: error\ndata: {errPayload}\n\n", CancellationToken.None);
                await httpContext.Response.Body.FlushAsync(CancellationToken.None);
            }
        })
        .Produces(StatusCodes.Status200OK, contentType: "text/event-stream")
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

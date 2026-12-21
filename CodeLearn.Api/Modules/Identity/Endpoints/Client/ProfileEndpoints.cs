using System.Security.Claims;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Services.Client;
using CodeLearn.Shared.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace CodeLearn.Api.Modules.Identity.Endpoints.Client;

public static class ProfileEndpoints
{
    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users/me")
            .WithTags("Client - Profile")
            .RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, IProfileService profileService, CancellationToken ct) =>
            Results.Ok(await profileService.GetMeAsync(GetUserId(user), ct)))
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/", async (ClaimsPrincipal user, UpdateProfileRequest req, IProfileService profileService, CancellationToken ct) =>
            Results.Ok(await profileService.UpdateMeAsync(GetUserId(user), req, ct)))
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/avatar", async (
            ClaimsPrincipal user,
            IFormFile file,
            IProfileService profileService,
            CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            var result = await profileService.UploadAvatarAsync(
                GetUserId(user),
                stream,
                file.FileName,
                file.ContentType,
                file.Length,
                ct);
            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithMetadata(new RequestSizeLimitAttribute(3 * 1024 * 1024))
        .Produces<UploadAvatarResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/password", async (
            ClaimsPrincipal user,
            ChangePasswordRequest req,
            IProfileService profileService,
            CancellationToken ct) =>
        {
            await profileService.ChangePasswordAsync(GetUserId(user), req, ct);
            return Results.NoContent();
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return app;
    }

    private static Guid GetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
    }
}

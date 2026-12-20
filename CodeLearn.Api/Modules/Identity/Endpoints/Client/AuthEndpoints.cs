using System.Security.Claims;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Services.Client;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Identity.Endpoints.Client;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Auth");

        group.MapPost("/register", async (RegisterRequest req, IAuthService authService, CancellationToken ct) =>
        {
            var result = await authService.RegisterAsync(req, ct);
            return Results.Accepted(value: result);
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces<RegisterResponse>(StatusCodes.Status202Accepted)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/verify-email", async (VerifyEmailRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.VerifyEmailAsync(req, ct);
            return Results.Ok(new { message = "Xác thực email thành công. Bạn có thể đăng nhập ngay bây giờ." });
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/resend-otp", async (ResendOtpRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.ResendOtpAsync(req, ct);
            return Results.Ok(new
            {
                message = "Nếu tài khoản chưa xác thực, mã OTP mới (hiệu lực 2 phút) đã được gửi.",
                otpExpiresInSeconds = 120
            });
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/login", async (HttpContext httpContext, LoginRequest req, IAuthService authService, CancellationToken ct) =>
            Results.Ok(await authService.LoginAsync(req, httpContext.Connection.RemoteIpAddress?.ToString(), ct)))
        .RequireRateLimiting("auth-sensitive")
        .Produces<LoginResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/refresh", async (RefreshTokenRequest req, IAuthService authService, CancellationToken ct) =>
            Results.Ok(await authService.RefreshTokenAsync(req, ct)))
        .RequireRateLimiting("auth-sensitive")
        .Produces<TokenResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", async (ClaimsPrincipal user, LogoutRequest req, IAuthService authService, CancellationToken ct) =>
        {
            var rawId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(rawId, out var userId))
            {
                throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
            }

            await authService.LogoutAsync(userId, req, ct);
            return Results.NoContent();
        })
        .RequireAuthorization()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/forgot-password", async (ForgotPasswordRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.ForgotPasswordAsync(req, ct);
            return Results.Ok(new
            {
                message = "Nếu email tồn tại, mã OTP đặt lại mật khẩu (hiệu lực 2 phút) đã được gửi.",
                otpExpiresInSeconds = 120
            });
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/verify-reset-otp", async (VerifyResetOtpRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.VerifyResetOtpAsync(req, ct);
            return Results.Ok(new { message = "Mã OTP hợp lệ. Vui lòng nhập mật khẩu mới." });
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/reset-password", async (ResetPasswordRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.ResetPasswordAsync(req, ct);
            return Results.Ok(new { message = "Đặt lại mật khẩu thành công." });
        })
        .RequireRateLimiting("auth-sensitive")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return app;
    }
}

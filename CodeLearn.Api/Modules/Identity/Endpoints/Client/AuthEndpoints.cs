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
            return Results.Created("/api/v1/auth/verify-email", result);
        });

        group.MapPost("/verify-email", async (VerifyEmailRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.VerifyEmailAsync(req, ct);
            return Results.Ok(new { message = "Xác thực email thành công. Bạn có thể đăng nhập ngay bây giờ." });
        });

        group.MapPost("/resend-otp", async (ResendOtpRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.ResendOtpAsync(req, ct);
            return Results.Ok(new
            {
                message = "Nếu tài khoản chưa xác thực, mã OTP mới (hiệu lực 2 phút) đã được gửi.",
                otpExpiresInSeconds = 120
            });
        });

        group.MapPost("/login", async (LoginRequest req, IAuthService authService, CancellationToken ct) =>
            Results.Ok(await authService.LoginAsync(req, ct)));

        group.MapPost("/refresh", async (RefreshTokenRequest req, IAuthService authService, CancellationToken ct) =>
            Results.Ok(await authService.RefreshTokenAsync(req, ct)));

        group.MapPost("/logout", async (ClaimsPrincipal user, LogoutRequest req, IAuthService authService, CancellationToken ct) =>
        {
            var rawId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(rawId, out var userId))
            {
                throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
            }

            await authService.LogoutAsync(userId, req, ct);
            return Results.NoContent();
        }).RequireAuthorization();

        group.MapPost("/forgot-password", async (ForgotPasswordRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.ForgotPasswordAsync(req, ct);
            return Results.Ok(new
            {
                message = "Nếu email tồn tại, mã OTP đặt lại mật khẩu (hiệu lực 2 phút) đã được gửi.",
                otpExpiresInSeconds = 120
            });
        });

        group.MapPost("/reset-password", async (ResetPasswordRequest req, IAuthService authService, CancellationToken ct) =>
        {
            await authService.ResetPasswordAsync(req, ct);
            return Results.Ok(new { message = "Đặt lại mật khẩu thành công." });
        });

        return app;
    }
}

namespace CodeLearn.Identity.DTOs.Client;

public sealed record RegisterRequest(string FullName, string Email, string Password);

public sealed record RegisterResponse(
    string PendingEmail,
    string Message,
    int OtpExpiresInSeconds);

public sealed record VerifyEmailRequest(string Email, string Otp);

public sealed record ResendOtpRequest(string Email);

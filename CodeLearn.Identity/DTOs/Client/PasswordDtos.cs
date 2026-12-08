namespace CodeLearn.Identity.DTOs.Client;

public sealed record ForgotPasswordRequest(string Email);

public sealed record VerifyResetOtpRequest(string Email, string Otp);

public sealed record ResetPasswordRequest(string Email, string Otp, string NewPassword);

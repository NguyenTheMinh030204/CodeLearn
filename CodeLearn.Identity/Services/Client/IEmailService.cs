namespace CodeLearn.Identity.Services.Client;

public interface IEmailService
{
    Task SendOtpEmailAsync(string toEmail, string subject, string otp, string purpose, CancellationToken ct = default);
}

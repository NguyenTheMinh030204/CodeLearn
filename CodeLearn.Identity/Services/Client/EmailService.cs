using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace CodeLearn.Identity.Services.Client;

public sealed class EmailService(
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<EmailService> logger) : IEmailService
{
    public async Task SendOtpEmailAsync(
        string toEmail,
        string subject,
        string otp,
        string purpose,
        CancellationToken ct = default)
    {
        var username = configuration["Smtp:Username"];
        var password = configuration["Smtp:Password"];

        if (environment.IsDevelopment())
        {
            logger.LogInformation("[DEV OTP] ({Purpose}) {Email} -> {Otp}", purpose, toEmail, otp);
        }

        // Cho phép chạy thử nghiệm cục bộ khi chưa cấu hình mật khẩu ứng dụng Gmail SMTP.
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Chưa cấu hình Smtp:Username/Password nên bỏ qua gửi email thật.");
            return;
        }

        var host = configuration["Smtp:Host"] ?? "smtp.gmail.com";
        var port = configuration.GetValue("Smtp:Port", 587);
        var senderEmail = configuration["Smtp:SenderEmail"] ?? username;
        var senderName = configuration["Smtp:SenderName"] ?? "CodeLearn";

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(senderName, senderEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new TextPart("html")
        {
            Text = $"""
                <div style="font-family: Arial, sans-serif; line-height: 1.6;">
                    <h2>CodeLearn — {purpose}</h2>
                    <p>Mã xác thực OTP của bạn là:</p>
                    <p style="font-size: 24px; font-weight: bold; letter-spacing: 4px; color: #1769D2;">{otp}</p>
                    <p>Mã có hiệu lực trong 2 phút. Vui lòng không chia sẻ mã này cho người khác.</p>
                </div>
                """
        };

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, SecureSocketOptions.StartTls, ct);
        await client.AuthenticateAsync(username, password, ct);
        await client.SendAsync(FormatOptions.Default, new SendRequest(message), ct);
        await client.DisconnectAsync(true, ct);
    }
}

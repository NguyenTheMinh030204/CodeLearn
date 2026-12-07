using CodeLearn.Shared.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CodeLearn.Api.Middlewares;

// Bắt toàn bộ exception và trả về JSON chuẩn ProblemDetails thay vì lộ stack trace.
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, errorCode, detail) = exception switch
        {
            AppException appEx => (appEx.StatusCode, "Yêu cầu không hợp lệ", appEx.ErrorCode, appEx.Message),
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Chưa xác thực", "UNAUTHORIZED", "Bạn cần đăng nhập để thực hiện thao tác này."),
            _ => (StatusCodes.Status500InternalServerError, "Lỗi hệ thống", "INTERNAL_SERVER_ERROR", "Đã xảy ra lỗi ngoài ý muốn trên máy chủ.")
        };

        if (statusCode >= 500)
        {
            logger.LogError(exception, "Unhandled exception at {Path} (TraceId: {TraceId})",
                httpContext.Request.Path, httpContext.TraceIdentifier);
        }
        else
        {
            logger.LogWarning("Handled AppException {ErrorCode} at {Path}: {Message}",
                errorCode, httpContext.Request.Path, exception.Message);
        }

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };
        problemDetails.Extensions["errorCode"] = errorCode;
        problemDetails.Extensions["traceId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}

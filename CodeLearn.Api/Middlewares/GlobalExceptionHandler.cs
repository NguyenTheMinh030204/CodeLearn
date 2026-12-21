using CodeLearn.Shared.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Middlewares;

// Bắt toàn bộ exception và trả về JSON chuẩn ProblemDetails thay vì lộ stack trace.
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Client aborted request at {Path} (TraceId: {TraceId})",
                httpContext.Request.Path, httpContext.TraceIdentifier);
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = 499;
            }
            return true;
        }

        var (statusCode, title, errorCode, detail) = exception switch
        {
            AppException appEx => (appEx.StatusCode, GetTitleForStatus(appEx.StatusCode), appEx.ErrorCode, appEx.Message),
            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                GetTitleForStatus(StatusCodes.Status409Conflict),
                "CONCURRENCY_CONFLICT",
                "Dữ liệu vừa được cập nhật bởi thao tác khác. Vui lòng tải lại trang và thử lại."),
            BadHttpRequestException badReqEx => (badReqEx.StatusCode, GetTitleForStatus(badReqEx.StatusCode), "INVALID_REQUEST", "Yêu cầu hoặc tham số truyền lên không hợp lệ."),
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

        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }

    private static string GetTitleForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Yêu cầu không hợp lệ",
        StatusCodes.Status401Unauthorized => "Chưa xác thực",
        StatusCodes.Status403Forbidden => "Không có quyền truy cập",
        StatusCodes.Status404NotFound => "Không tìm thấy tài nguyên",
        StatusCodes.Status409Conflict => "Xung đột dữ liệu",
        StatusCodes.Status429TooManyRequests => "Quá nhiều yêu cầu",
        StatusCodes.Status503ServiceUnavailable => "Dịch vụ tạm thời gián đoạn",
        _ => "Lỗi hệ thống"
    };
}

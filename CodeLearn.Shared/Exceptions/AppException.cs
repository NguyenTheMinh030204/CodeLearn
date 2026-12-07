namespace CodeLearn.Shared.Exceptions;

// Tập hợp các exception dùng chung để GlobalExceptionHandler map sang HTTP status code tương ứng.
public class AppException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }

    public AppException(string message, int statusCode = 400, string errorCode = "BAD_REQUEST")
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }
}

public sealed class NotFoundException(string message, string errorCode = "NOT_FOUND")
    : AppException(message, 404, errorCode);

public sealed class ConflictException(string message, string errorCode = "CONFLICT")
    : AppException(message, 409, errorCode);

public sealed class ForbiddenException(string message, string errorCode = "FORBIDDEN")
    : AppException(message, 403, errorCode);

public sealed class UnauthorizedException(string message, string errorCode = "UNAUTHORIZED")
    : AppException(message, 401, errorCode);

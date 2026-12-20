// backend_dotnet9/Middleware/AgentExceptionHandler.cs
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace backend_dotnet9;

public sealed class AgentExceptionHandler(
    ILogger<AgentExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, detail) = exception switch
        {
            ArgumentException ex => (
                StatusCodes.Status400BadRequest,
                "Bad Request",
                ex.Message),
            UnauthorizedAccessException ex => (
                StatusCodes.Status403Forbidden,
                "Forbidden",
                ex.Message),
            KeyNotFoundException ex => (
                StatusCodes.Status404NotFound,
                "Not Found",
                ex.Message),
            _ => (0, string.Empty, string.Empty),
        };

        if (statusCode == 0)
        {
            return false;
        }

        logger.LogWarning(
            exception,
            "Mapped exception {ExceptionType} to HTTP {StatusCode} for {Method} {Path}",
            exception.GetType().Name,
            statusCode,
            httpContext.Request.Method,
            httpContext.Request.Path);

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path,
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}
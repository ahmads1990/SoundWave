using FluentValidation;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.API.Middlewares;

public class GlobalExceptionHandlerMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionHandlerMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionHandlerMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionHandlerMiddleware> logger,
        IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug("Request aborted by client on {Method} {Path}", context.Request.Method, context.Request.Path);
        }
        catch (ValidationException ex)
        {
            await HandleValidationException(context, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            await HandleUnauthorizedException(context, ex);
        }
        catch (KeyNotFoundException ex)
        {
            await HandleNotFoundException(context, ex);
        }
        catch (Exception ex)
        {
            await HandleGenericException(context, ex);
        }
    }

    private async Task HandleValidationException(HttpContext context, ValidationException ex)
    {
        _logger.LogWarning(ex, "Validation error occurred");
        if (context.Response.HasStarted)
        {
            _logger.LogWarning("Response has already started; skipping validation error payload");
            return;
        }

        // FluentValidation provides detailed error messages
        var errors = ex.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).ToArray()
            );

        var response = new
        {
            Success = false,
            Data = (object?)null,
            Message = ApiErrorCode.ValidationFailed.GetErrorMessage(),
            ErrorCode = ApiErrorCode.ValidationFailed,
            ValidationErrors = errors,
            Timestamp = DateTime.UtcNow
        };

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(response);
    }

    private async Task HandleUnauthorizedException(HttpContext context, UnauthorizedAccessException ex)
    {
        _logger.LogWarning(ex, "Unauthorized access attempt");
        if (context.Response.HasStarted)
        {
            _logger.LogWarning("Response has already started; skipping unauthorized error payload");
            return;
        }

        var response = new FailureResponse<object>(ApiErrorCode.Unauthorized);

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(response);
    }

    private async Task HandleNotFoundException(HttpContext context, KeyNotFoundException ex)
    {
        _logger.LogWarning(ex, "Resource not found");
        if (context.Response.HasStarted)
        {
            _logger.LogWarning("Response has already started; skipping not-found error payload");
            return;
        }

        var response = new FailureResponse<object>(ApiErrorCode.ResourceNotFound);

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(response);
    }

    private async Task HandleGenericException(HttpContext context, Exception ex)
    {
        _logger.LogError(ex, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
        if (context.Response.HasStarted)
        {
            _logger.LogWarning("Response has already started; skipping generic error payload");
            return;
        }

        // Hide details in production, show in development
        var message = _env.IsDevelopment()
            ? $"{ex.Message}\n{ex.StackTrace}"
            : null;

        var response = new FailureResponse<object>(ApiErrorCode.InternalServerError, message);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(response);
    }
}
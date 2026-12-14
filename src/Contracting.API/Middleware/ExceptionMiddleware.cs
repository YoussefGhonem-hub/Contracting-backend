using Contracting.Domain.Entities.helper;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Resources;
using Microsoft.Extensions.Localization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Storage.AWS3.Models;

namespace Contracting.API.Middleware;

public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;
    private readonly IStringLocalizer<SharedResources> _localizer;
    private readonly IWebHostEnvironment _env;


    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger, IStringLocalizer<SharedResources> localizer, IWebHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _localizer = localizer;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context, ApplicationDbContext db)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            // A storage failure is not a bug in the request the user made — it is the file
            // transfer itself failing, and retrying the same request can succeed. Answering 503
            // with a message that says so lets the client offer "try again" instead of showing the
            // generic error that a 500 gets, which tells the user nothing and is indistinguishable
            // from a broken endpoint.
            var isUploadFailure = ex is StorageUploadException;
            var statusCode = isUploadFailure
                ? (int)HttpStatusCode.ServiceUnavailable
                : (int)HttpStatusCode.InternalServerError;

            _logger.LogError(ex, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
            await LogExceptionAsync(db, context, ex, statusCode);

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "application/json";

                var message = isUploadFailure
                    ? "The file could not be uploaded. Please check your connection and try again."
                    : _localizer[SharedResourcesKeys.GlobalException].Value;

                object problem;
                if (_env.IsDevelopment())
                {
                    problem = new
                    {
                        message,
                        code = isUploadFailure ? "Storage.UploadFailed" : null,
                        error = ex.Message,
                        type = ex.GetType().FullName,
                        inner = ex.InnerException?.Message,
                        stackTrace = ex.StackTrace
                    };
                }
                else
                {
                    problem = isUploadFailure
                        ? new { message, code = "Storage.UploadFailed" }
                        : (object)new { message };
                }

                await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
            }
        }
    }

    private async Task LogExceptionAsync(ApplicationDbContext db, HttpContext context, Exception ex, int statusCode)
    {
        try
        {
            var exceptionLog = new ExceptionLog
            {
                Message = ex.Message,
                StackTrace = ex.StackTrace,
                ExceptionType = ex.GetType().FullName,
                InnerExceptionMessage = ex.InnerException?.Message,
                InnerExceptionStackTrace = ex.InnerException?.StackTrace,
                HttpMethod = context.Request.Method,
                RequestPath = context.Request.Path,
                QueryString = context.Request.QueryString.ToString(),
                UserAgent = context.Request.Headers.UserAgent.ToString(),
                IpAddress = context.Connection.RemoteIpAddress?.ToString(),
                UserId = context.User?.FindFirst("sub")?.Value ?? context.User?.FindFirst("nameid")?.Value,
                StatusCode = statusCode
            };

            db.ExceptionLogs.Add(exceptionLog);
            await db.SaveChangesAsync();
        }
        catch (Exception logEx)
        {
            _logger.LogError(logEx, "Failed to log exception to database");
        }
    }
}

using FreelanceLedger.Domain.Common;
using FreelanceLedger.Infrastructure.Payments;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FreelanceLedger.Api.Middleware;

public sealed class ErrorHandler(IProblemDetailsService problems, ILogger<ErrorHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, detail) = exception switch
        {
            NotFoundException e => (404, e.Message),
            TooManyRequestsException e => (429, e.Message),
            StaleVersionException e => (409, e.Message),
            DomainException e => (422, e.Message),
            BadHttpRequestException e => (e.StatusCode, "The request could not be read."),
            DbUpdateConcurrencyException => (409, "This record changed in the meantime. Reload and try again."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (409, "This record already exists."),
            _ => (500, "Something went wrong on our side."),
        };
        if (status == 500) log.LogError(exception, "Unhandled error");

        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = context,
            ProblemDetails = { Status = status, Detail = detail },
        });
    }
}

using System.Diagnostics;
using System.Security.Claims;
using FoodRedistribution.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.API.Middleware;

/// <summary>
/// Rejects authenticated requests whose account has been deactivated (403) or deleted (401),
/// regardless of the remaining JWT lifetime. Runs for every authenticated request so endpoints
/// using role policies cannot bypass the check.
/// </summary>
public class ActiveAccountMiddleware
{
    private readonly RequestDelegate _next;

    public ActiveAccountMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IApplicationDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var rawUserId = context.User.FindFirstValue("sub")
                            ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(rawUserId, out var userId))
            {
                await WriteProblemAsync(
                    context,
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "The access token does not contain a valid user identifier.",
                    "INVALID_TOKEN");
                return;
            }

            var isActive = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => (bool?)u.IsActive)
                .SingleOrDefaultAsync(context.RequestAborted);

            if (isActive is null)
            {
                await WriteProblemAsync(
                    context,
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "The authenticated account no longer exists.",
                    "ACCOUNT_NOT_FOUND");
                return;
            }

            if (isActive == false)
            {
                await WriteProblemAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "Account inactive",
                    "This account has been deactivated. Contact an administrator.",
                    "ACCOUNT_INACTIVE");
                return;
            }
        }

        await _next(context);
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int status,
        string title,
        string detail,
        string code)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        problem.Extensions["code"] = code;

        await context.Response.WriteAsJsonAsync(problem);
    }
}

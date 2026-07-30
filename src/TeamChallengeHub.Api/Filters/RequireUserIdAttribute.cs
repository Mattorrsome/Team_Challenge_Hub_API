using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;

namespace TeamChallengeHub.Api.Filters;

public class RequireUserIdAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.HttpContext.Request.Headers.TryGetValue("X-User-Id", out var header) ||
            !int.TryParse(header, out var userId))
        {
            context.Result = new BadRequestObjectResult(new { error = "X-User-Id header is required and must be an integer." });
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var exists = await db.Users.AnyAsync(u => u.Id == userId);
        if (!exists)
        {
            context.Result = new BadRequestObjectResult(new { error = $"Unknown user id: {userId}" });
            return;
        }

        context.HttpContext.Items["UserId"] = userId;
        await next();
    }
}

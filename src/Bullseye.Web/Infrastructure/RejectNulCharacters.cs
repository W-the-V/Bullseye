using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Bullseye.Web.Infrastructure;

/// <summary>PostgreSQL cannot store the NUL character, and no browser sends it. Refused here, so no form has to think of it.</summary>
public sealed class RejectNulCharacters : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        // The error page is drawn within the failed request, and must not stumble over the same form again.
        var features = context.HttpContext.Features;
        var isErrorPage = features.Get<IExceptionHandlerFeature>() is not null || features.Get<IStatusCodeReExecuteFeature>() is not null;
        var request = context.HttpContext.Request;
        if (!isErrorPage && request.HasFormContentType
            && (await request.ReadFormAsync(context.HttpContext.RequestAborted)).Any(f => f.Value.Any(v => v?.Contains('\0') == true)))
        {
            context.Result = new BadRequestResult();
            return;
        }

        await next();
    }
}

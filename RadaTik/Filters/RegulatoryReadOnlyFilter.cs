using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadaTik.Security;

namespace RadaTik.Filters;

/// <summary>يفرض القراءة فقط على دور الهيئة الناظمة (يرفض أي طلب غير GET/HEAD).</summary>
public sealed class RegulatoryReadOnlyFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.HttpContext.User.IsInRole(RoleNames.RegulatoryViewer))
        {
            string method = context.HttpContext.Request.Method;
            if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method))
            {
                context.Result = new ContentResult
                {
                    StatusCode = StatusCodes.Status403Forbidden,
                    ContentType = "text/plain; charset=utf-8",
                    Content = "حساب الهيئة الناظمة للقراءة فقط. التعديل غير مسموح."
                };
                return;
            }
        }

        await next();
    }
}

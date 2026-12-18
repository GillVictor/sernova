using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace ServNova.SharedKernel.Web;

/// <summary>
/// Admin route: the caller must be authenticated (401 <c>UNAUTHENTICATED</c>) and hold the permission
/// (403 <c>FORBIDDEN</c>). Permissions are read on the server, never trusted from the client (D33).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(string code) : AuthorizeAttribute, IAsyncAuthorizationFilter
{
    public string Code { get; } = code;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        if (!user.IsAuthenticated)
            return; // the [Authorize] part answers 401
        var permissions = await user.GetPermissionsAsync(context.HttpContext.RequestAborted);
        if (!permissions.Contains(Code))
            context.Result = new StatusCodeResult(403);
    }
}

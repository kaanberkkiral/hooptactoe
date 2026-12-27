using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HoopTacToe.Web.Security;

/// <summary>
/// Requires a valid anti-forgery token (header <c>X-XSRF-TOKEN</c>) on every POST, PUT, PATCH and DELETE.
/// MVC's own AutoValidateAntiforgeryToken filter needs the Razor view services, which this API does not register.
/// </summary>
internal sealed class ValidateAntiforgeryFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method)
            || HttpMethods.IsHead(context.HttpContext.Request.Method)
            || HttpMethods.IsOptions(context.HttpContext.Request.Method))
        {
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = new BadRequestObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Missing or invalid anti-forgery token.",
                Detail = $"Get a token from GET /api/auth/antiforgery and send it as {SecurityServiceCollectionExtensions.AntiforgeryHeaderName}.",
            });
        }
    }
}

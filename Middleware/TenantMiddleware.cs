namespace TushGptBackend.Middleware
{
    public class TenantMiddleware
    {
        private readonly RequestDelegate _next;

        public TenantMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            // Extract ClientCode and Role from JWT claims (if present)
            if (context.User.Identity?.IsAuthenticated == true)
            {
                var clientCodeClaim = context.User.FindFirst("ClientCode");
                if (clientCodeClaim != null)
                {
                    context.Items["ClientCode"] = clientCodeClaim.Value;
                }

                var roleClaim = context.User.FindFirst("Role") ?? context.User.FindFirst(System.Security.Claims.ClaimTypes.Role);
                if (roleClaim != null)
                {
                    context.Items["UserRole"] = roleClaim.Value;
                }

                var userIdClaim = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
                if (userIdClaim != null)
                {
                    context.Items["UserId"] = userIdClaim.Value;
                }
            }

            await _next(context);
        }
    }
}

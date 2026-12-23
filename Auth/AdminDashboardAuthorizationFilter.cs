using Hangfire.Dashboard;
using TayinSepeti.Hangfire.Data;

namespace TayinSepeti.Hangfire.Auth;

public sealed class AdminDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        return httpContext.User.Identity?.IsAuthenticated == true
            && httpContext.User.IsInRole(RoleNames.Admin);
    }
}

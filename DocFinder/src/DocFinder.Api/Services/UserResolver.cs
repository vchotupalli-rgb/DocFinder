using DocFinder.Core.Models;

namespace DocFinder.Api.Services;

/// <summary>
/// Resolves the caller's identity and groups. In production, groups come only from
/// authenticated SSO claims. The X-Dev-Groups header is honored ONLY in Development.
/// </summary>
public static class UserResolver
{
    public const string DevGroupsHeader = "X-Dev-Groups";

    public static UserContext? Resolve(HttpContext http, IWebHostEnvironment env)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var claimGroups = http.User.Claims
                .Where(c => c.Type == "groups")
                .Select(c => c.Value)
                .ToList();

            return new UserContext(http.User.Identity.Name ?? "unknown", claimGroups);
        }

        if (env.IsDevelopment() && http.Request.Headers.TryGetValue(DevGroupsHeader, out var header))
        {
            var devGroups = header.ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new UserContext("dev-user", devGroups);
        }

        return null;
    }
}

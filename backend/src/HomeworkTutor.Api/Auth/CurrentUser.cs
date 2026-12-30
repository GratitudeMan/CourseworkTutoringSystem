using System.Security.Claims;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Infrastructure.Auth;

namespace HomeworkTutor.Api.Auth;

public class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public long UserId => ReadLong(AuthClaimTypes.UserId, ClaimTypes.NameIdentifier, "sub");

    public long StudentId => ReadLong(AuthClaimTypes.StudentId);

    public string? OpenId => Principal?.FindFirstValue(AuthClaimTypes.OpenId);

    private long ReadLong(params string[] claimTypes)
    {
        var p = Principal;
        if (p is null) return 0;
        foreach (var t in claimTypes)
        {
            var v = p.FindFirstValue(t);
            if (long.TryParse(v, out var id)) return id;
        }
        return 0;
    }
}

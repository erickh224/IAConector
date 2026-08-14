using IAConector.Domain.Services.Security;
using Microsoft.AspNetCore.Http;

namespace IAConector.Api.Services.Security;

public sealed class CurrentUserContext : ICurrentUserContext {
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserContext(IHttpContextAccessor httpContextAccessor) {
        _httpContextAccessor = httpContextAccessor;
    }

    public int? UserId {
        get {
            var user = _httpContextAccessor.HttpContext?.User;
            if(user?.Identity?.IsAuthenticated != true) {
                return null;
            }

            var claim = user.FindFirst("sub") ?? user.FindFirst("user_id") ?? user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            return claim != null && int.TryParse(claim.Value, out var userId) ? userId : null;
        }
    }

    public string? ClientIp => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}

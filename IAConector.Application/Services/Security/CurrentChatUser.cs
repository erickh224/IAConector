using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;

namespace IAConector.Application.Services.Security;

/// <summary>Portador scoped del remitente autorizado. Se registra por scope, uno por mensaje entrante.</summary>
public sealed class CurrentChatUser : ICurrentChatUser {

    private ChatUserContext? _context;

    public bool IsAuthenticated => _context != null;
    public string? Channel => _context?.Channel;
    public string? ExternalUserId => _context?.ExternalUserId;
    public string? DisplayName => _context?.DisplayName;
    public Guid? PrincipalId => _context?.PrincipalId;
    public string Role => _context?.Role ?? ChatRoles.Guest;
    public string? ConversationId => _context?.ConversationId;
    public bool IsGroupConversation => _context?.IsGroupConversation ?? false;

    public bool IsAtLeast(string minimumRole) {
        return IsAuthenticated && ChatRoles.IsAtLeast(Role, minimumRole);
    }

    public void Set(ChatUserContext context) {
        _context = context;
    }

    public void Clear() {
        _context = null;
    }
}

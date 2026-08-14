using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Persistence;
using Maxxa.Shared.Abstractions.Persistence.Specifications;

namespace IAConector.Application.Modules.Identity;

internal class ChatIdentityManager : IChatIdentityManager {

    private readonly IUnitOfWork _unitOfWork;

    public ChatIdentityManager(IUnitOfWork unitOfWork) {
        _unitOfWork = unitOfWork;
    }

    public async Task<ChatIdentity?> ResolveIdentityAsync(string channel, string externalUserId, string? displayName, bool autoRegister, CancellationToken cancellationToken = default) {
        var identity = await FindIdentityAsync(channel, externalUserId, cancellationToken);
        if(identity != null) {
            if(!string.IsNullOrWhiteSpace(displayName) && !string.Equals(identity.DisplayName, displayName, StringComparison.Ordinal)) {
                identity.DisplayName = displayName;
                await _unitOfWork.Repository<ChatIdentity>().UpdateAsync(identity, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            return identity;
        }

        if(!autoRegister) {
            return null;
        }

        identity = new ChatIdentity {
            Id = Guid.NewGuid(),
            Channel = channel,
            ExternalUserId = externalUserId,
            DisplayName = displayName,
            Status = ChatIdentityStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _unitOfWork.Repository<ChatIdentity>().AddAsync(identity, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return identity;
    }

    public async Task<ChatIdentity> EnsureOwnerAsync(string channel, string externalUserId, string? displayName, CancellationToken cancellationToken = default) {
        var identity = await FindIdentityAsync(channel, externalUserId, cancellationToken);
        var utcNow = DateTime.UtcNow;

        if(identity == null) {
            var principal = new ChatPrincipal {
                Id = Guid.NewGuid(),
                DisplayName = displayName,
                Role = ChatRoles.Owner,
                Status = ChatPrincipalStatus.Active,
                IsSystemManaged = true,
                Notes = "Owner declarado en ChatAccess:Owners",
                CreatedAt = utcNow,
                ApprovedBy = "configuration",
                ApprovedAt = utcNow
            };
            await _unitOfWork.Repository<ChatPrincipal>().AddAsync(principal, cancellationToken);

            identity = new ChatIdentity {
                Id = Guid.NewGuid(),
                Channel = channel,
                ExternalUserId = externalUserId,
                DisplayName = displayName,
                Status = ChatIdentityStatus.Active,
                PrincipalId = principal.Id,
                CreatedAt = utcNow
            };
            await _unitOfWork.Repository<ChatIdentity>().AddAsync(identity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            identity.Principal = principal;
            return identity;
        }

        var changed = false;
        if(identity.Status != ChatIdentityStatus.Active) {
            identity.Status = ChatIdentityStatus.Active;
            changed = true;
        }

        if(identity.PrincipalId == null) {
            var principal = new ChatPrincipal {
                Id = Guid.NewGuid(),
                DisplayName = displayName ?? identity.DisplayName,
                Role = ChatRoles.Owner,
                Status = ChatPrincipalStatus.Active,
                IsSystemManaged = true,
                Notes = "Owner declarado en ChatAccess:Owners",
                CreatedAt = utcNow,
                ApprovedBy = "configuration",
                ApprovedAt = utcNow
            };
            await _unitOfWork.Repository<ChatPrincipal>().AddAsync(principal, cancellationToken);
            identity.PrincipalId = principal.Id;
            identity.Principal = principal;
            changed = true;
        } else if(identity.Principal != null && identity.Principal.Role != ChatRoles.Owner) {
            identity.Principal.Role = ChatRoles.Owner;
            identity.Principal.Status = ChatPrincipalStatus.Active;
            await _unitOfWork.Repository<ChatPrincipal>().UpdateAsync(identity.Principal, cancellationToken);
            changed = true;
        }

        if(changed) {
            await _unitOfWork.Repository<ChatIdentity>().UpdateAsync(identity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return identity;
    }

    public Task<List<ChatIdentity>> GetPendingIdentitiesAsync(int limit, CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<ChatIdentity>(x => x.Status == ChatIdentityStatus.Pending, limit: limit);
        spec.AddOrderByDescending(x => x.LastSeenAt);
        return _unitOfWork.Repository<ChatIdentity>().ListAsync(spec, cancellationToken);
    }

    public Task<ChatConversation?> GetConversationAsync(string channel, string externalConversationId, CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<ChatConversation>(x =>
            x.Channel == channel && x.ExternalConversationId == externalConversationId, limit: 1);
        return _unitOfWork.Repository<ChatConversation>().FirstOrDefaultAsync(spec, cancellationToken);
    }

    public async Task<ChatConversation> UpsertConversationAsync(string channel, string externalConversationId, string kind, string status, string? title, string? minimumRole, CancellationToken cancellationToken = default) {
        var conversation = await GetConversationAsync(channel, externalConversationId, cancellationToken);
        if(conversation == null) {
            conversation = new ChatConversation {
                Id = Guid.NewGuid(),
                Channel = channel,
                ExternalConversationId = externalConversationId,
                Kind = kind,
                Status = status,
                Title = title,
                MinimumRole = minimumRole,
                CreatedAt = DateTime.UtcNow
            };
            await _unitOfWork.Repository<ChatConversation>().AddAsync(conversation, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return conversation;
        }

        if(conversation.Kind == kind && conversation.Status == status && conversation.MinimumRole == minimumRole && conversation.Title == title) {
            return conversation;
        }

        conversation.Kind = kind;
        conversation.Status = status;
        conversation.MinimumRole = minimumRole;
        conversation.Title = title ?? conversation.Title;
        await _unitOfWork.Repository<ChatConversation>().UpdateAsync(conversation, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return conversation;
    }

    public async Task TrackAccessAsync(ChatIdentity identity, bool allowed, string outcome, CancellationToken cancellationToken = default) {
        var utcNow = DateTime.UtcNow;
        identity.LastSeenAt = utcNow;

        if(allowed) {
            identity.MessageCount++;
            identity.LastDeniedOutcome = null;
            identity.LastDeniedAt = null;
        } else {
            identity.LastDeniedOutcome = outcome;
            identity.LastDeniedAt = utcNow;
        }

        await _unitOfWork.Repository<ChatIdentity>().UpdateAsync(identity, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private Task<ChatIdentity?> FindIdentityAsync(string channel, string externalUserId, CancellationToken cancellationToken) {
        var spec = new GenericSpecification<ChatIdentity>(x =>
            x.Channel == channel && x.ExternalUserId == externalUserId, limit: 1);
        spec.AddIncludes(x => x.Principal!);
        return _unitOfWork.Repository<ChatIdentity>().FirstOrDefaultAsync(spec, cancellationToken);
    }
}

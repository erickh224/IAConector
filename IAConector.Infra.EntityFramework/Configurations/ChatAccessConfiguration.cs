using IAConector.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IAConector.Infra.EntityFramework.Configurations;

/// <summary>
/// Índices del modelo de acceso. Las entidades usan Data Annotations (convención del template);
/// acá van sólo los índices, que Data Annotations no cubre sin referenciar EF Core desde Domain.
/// </summary>
public class ChatIdentityConfiguration : IEntityTypeConfiguration<ChatIdentity> {
    public void Configure(EntityTypeBuilder<ChatIdentity> builder) {
        builder.HasIndex(x => new { x.Channel, x.ExternalUserId }).IsUnique();
        builder.HasIndex(x => x.PrincipalId);
        builder.HasIndex(x => x.Status);
        builder.HasOne(x => x.Principal)
            .WithMany(x => x.Identities)
            .HasForeignKey(x => x.PrincipalId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatPrincipalConfiguration : IEntityTypeConfiguration<ChatPrincipal> {
    public void Configure(EntityTypeBuilder<ChatPrincipal> builder) {
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.Role);
    }
}

public class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation> {
    public void Configure(EntityTypeBuilder<ChatConversation> builder) {
        builder.HasIndex(x => new { x.Channel, x.ExternalConversationId }).IsUnique();
        builder.HasIndex(x => x.Status);
    }
}

public class ChatInteractionConfiguration : IEntityTypeConfiguration<ChatInteraction> {
    public void Configure(EntityTypeBuilder<ChatInteraction> builder) {
        builder.HasIndex(x => new { x.Channel, x.SenderId });
        builder.HasIndex(x => x.CreatedAt);
    }
}

public class AgentSessionConfiguration : IEntityTypeConfiguration<AgentSession> {
    public void Configure(EntityTypeBuilder<AgentSession> builder) {
        // Busqueda caliente: la sesión activa de un chat, en cada mensaje.
        builder.HasIndex(x => new { x.Channel, x.ConversationId, x.Status });
        builder.HasIndex(x => x.PrincipalId);
    }
}

public class McpServerConfigConfiguration : IEntityTypeConfiguration<McpServerConfig> {
    public void Configure(EntityTypeBuilder<McpServerConfig> builder) {
        builder.HasIndex(x => x.Name).IsUnique();
        // Sin MaxLength: un token cifrado con DataProtection puede crecer bastante más que el
        // original — un varchar(N) corto revienta al guardar, igual que nos pasó con closed_reason.
        builder.Property(x => x.ProtectedAuthorizationToken).HasColumnType("text");
        builder.Property(x => x.ProtectedRefreshToken).HasColumnType("text");
        builder.Property(x => x.ProtectedOAuthClientSecret).HasColumnType("text");
    }
}

public class AgentJobConfiguration : IEntityTypeConfiguration<AgentJob> {
    public void Configure(EntityTypeBuilder<AgentJob> builder) {
        // El claim ordena por created_at dentro de status=queued; el reaper filtra por status+locked_until.
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.Status, x.LockedUntil });
    }
}

public class AgentMessageConfiguration : IEntityTypeConfiguration<AgentMessage> {
    public void Configure(EntityTypeBuilder<AgentMessage> builder) {
        builder.HasIndex(x => new { x.SessionId, x.Sequence }).IsUnique();
        // Sin OnDelete acá: DisabledDeleteCascade() del DbContext corre después de las configuraciones
        // y fuerza Restrict en todo el modelo. Declararlo Cascade daría una impresión falsa.
        builder.HasOne(x => x.Session)
            .WithMany(x => x.Messages)
            .HasForeignKey(x => x.SessionId);
    }
}

public class ToolExecutionAuditConfiguration : IEntityTypeConfiguration<ToolExecutionAudit> {
    public void Configure(EntityTypeBuilder<ToolExecutionAudit> builder) {
        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => new { x.Channel, x.ConversationId, x.CreatedAt });
        builder.Property(x => x.ArgumentsSummary).HasColumnType("text");
        builder.Property(x => x.ResultSummary).HasColumnType("text");
    }
}

public class AgentModeStateConfiguration : IEntityTypeConfiguration<AgentModeState> {
    public void Configure(EntityTypeBuilder<AgentModeState> builder) {
        builder.HasIndex(x => new { x.Channel, x.ConversationId }).IsUnique();
    }
}

public class SessionTopicConfiguration : IEntityTypeConfiguration<SessionTopic> {
    public void Configure(EntityTypeBuilder<SessionTopic> builder) {
        builder.HasIndex(x => new { x.Channel, x.ChatId, x.TerminalId }).IsUnique().HasFilter("terminal_id IS NOT NULL");
        builder.HasIndex(x => new { x.Channel, x.ChatId, x.PaneId });
        builder.HasIndex(x => new { x.Channel, x.ChatId, x.ThreadId });
    }
}

public class HerdrDelegationRecordConfiguration : IEntityTypeConfiguration<HerdrDelegationRecord> {
    public void Configure(EntityTypeBuilder<HerdrDelegationRecord> builder) {
        builder.HasIndex(x => x.EndedAt);
    }
}

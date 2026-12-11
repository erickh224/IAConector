using System.Reflection;
using IAConector.Domain.Models;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Services.Security;
using IAConector.Infra.EntityFramework.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework;

public class IAConectorDbContext : DbContext {

    private readonly ICurrentUserContext? _currentUserContext;

    public IAConectorDbContext(DbContextOptions<IAConectorDbContext> options) : base(options) {
    }

    public IAConectorDbContext(DbContextOptions<IAConectorDbContext> options, ICurrentUserContext currentUserContext) : base(options) {
        _currentUserContext = currentUserContext;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        DisabledDeleteCascade(modelBuilder);
        base.OnModelCreating(modelBuilder);
    }

    private void DisabledDeleteCascade(ModelBuilder builder) {
        var cascadeFKs = builder.Model.GetEntityTypes()
               .SelectMany(t => t.GetForeignKeys())
               .Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade);

        foreach(var fk in cascadeFKs)
            fk.DeleteBehavior = DeleteBehavior.Restrict;
    }

    #region Entities
    public DbSet<DataLog> DataLogs { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<ChatInteraction> ChatInteractions { get; set; }
    public DbSet<ChatPrincipal> ChatPrincipals { get; set; }
    public DbSet<ChatIdentity> ChatIdentities { get; set; }
    public DbSet<ChatConversation> ChatConversations { get; set; }
    public DbSet<AgentSession> AgentSessions { get; set; }
    public DbSet<AgentMessage> AgentMessages { get; set; }
    public DbSet<AgentJob> AgentJobs { get; set; }
    public DbSet<McpServerConfig> McpServerConfigs { get; set; }
    public DbSet<ToolExecutionAudit> ToolExecutionAudits { get; set; }
    public DbSet<AgentModeState> AgentModeStates { get; set; }
    public DbSet<SessionTopic> SessionTopics { get; set; }
    public DbSet<HerdrDelegationRecord> HerdrDelegations { get; set; }
    public DbSet<HerdrTranscriptMarkRecord> HerdrTranscriptMarks { get; set; }

    #endregion

    public override int SaveChanges() {
        ApplyAuditInfo();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) {
        ApplyAuditInfo();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void ApplyAuditInfo() {
        var utcNow = DateTime.UtcNow;
        var currentUserId = _currentUserContext?.UserId;

        foreach(var entry in ChangeTracker.Entries()) {
            if(entry.Entity is IHasCreationTime hasCreation && entry.State == EntityState.Added) {
                if(hasCreation.CreatedAt == default) {
                    hasCreation.CreatedAt = utcNow;
                }
            }

            if(entry.Entity is ICreationAudited creationAudited && entry.State == EntityState.Added) {
                creationAudited.CreatorUserId = currentUserId;
            }

            if(entry.Entity is IHasModificationTime hasModification && entry.State == EntityState.Modified) {
                hasModification.UpdatedAt = utcNow;
            }

            if(entry.Entity is IModificationAudited modificationAudited && entry.State == EntityState.Modified) {
                modificationAudited.LastModifiedUserId = currentUserId;
            }

            if(entry.Entity is ISoftDelete softDelete && entry.State == EntityState.Deleted) {
                entry.State = EntityState.Modified;
                softDelete.IsDeleted = true;

                if(entry.Entity is IHasDeletionTime hasDeletion) {
                    hasDeletion.DeletedAt = utcNow;
                }
            }
        }
    }
}

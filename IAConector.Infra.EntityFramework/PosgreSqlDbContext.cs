using System.Reflection;
using IAConector.Domain.Models;
using IAConector.Domain.Models.Auditing;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace IAConector.Infra.EntityFramework;

public class PosgreSqlDbContext : DbContext {

    private readonly ICurrentUserContext? _currentUserContext;

    public PosgreSqlDbContext() {
    }

    public PosgreSqlDbContext(DbContextOptions<PosgreSqlDbContext> options) : base(options) {
    }

    public PosgreSqlDbContext(DbContextOptions<PosgreSqlDbContext> options, ICurrentUserContext currentUserContext) : base(options) {
        _currentUserContext = currentUserContext;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) {
        if(!optionsBuilder.IsConfigured) {
            var builder = new ConfigurationBuilder()
                .AddEnvironmentVariables();

            var searchPath = Directory.GetCurrentDirectory();
            var apiAppsettingsPath = string.Empty;

            while(searchPath != null) {
                var testApiPath = Path.Combine(searchPath, ServiceInfo.ApiProjectFolder, "appsettings.json");
                if(File.Exists(testApiPath)) {
                    apiAppsettingsPath = testApiPath;
                    break;
                }
                var parent = Directory.GetParent(searchPath);
                if(parent == null || parent.FullName == searchPath) break;
                searchPath = parent.FullName;
            }

            if(!string.IsNullOrEmpty(apiAppsettingsPath)) {
                var apiPath = Path.GetDirectoryName(apiAppsettingsPath);
                if(!string.IsNullOrEmpty(apiPath)) {
                    builder.SetBasePath(apiPath)
                        .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
                        .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true);
                }
            }

            var currentDir = Directory.GetCurrentDirectory();
            var currentAppsettingsPath = Path.Combine(currentDir, "appsettings.json");
            if(File.Exists(currentAppsettingsPath)) {
                builder.SetBasePath(currentDir)
                    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
                    .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true);
            }

            var configuration = builder.Build();
            var connectionString = configuration.GetConnectionString("DefaultConnection");

            if(string.IsNullOrEmpty(connectionString)) {
                connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
            }

            if(string.IsNullOrEmpty(connectionString)) {
                throw new InvalidOperationException(
                    "ConnectionStrings:DefaultConnection is required for design-time DbContext (appsettings.json or env ConnectionStrings__DefaultConnection).");
            }

            PostgreSqlOptionsConfigurator.UseIAConectorPostgreSql(optionsBuilder, connectionString);
        }
        base.OnConfiguring(optionsBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        modelBuilder.HasDefaultSchema("api");
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        ConfigureDefaultDateTimeType(modelBuilder);
        ConfigureDefaultDecimalPrecision(modelBuilder);
        DisabledDeleteCascade(modelBuilder);
        base.OnModelCreating(modelBuilder);
    }

    private void ConfigureDefaultDateTimeType(ModelBuilder modelBuilder) {
        foreach(var entityType in modelBuilder.Model.GetEntityTypes()) {
            foreach(var property in entityType.GetProperties()) {
                if(property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?)) {
                    if(string.IsNullOrEmpty(property.GetColumnType())) {
                        property.SetColumnType("timestamp with time zone");
                    }
                }
            }
        }
    }

    private void ConfigureDefaultDecimalPrecision(ModelBuilder modelBuilder) {
        foreach(var entityType in modelBuilder.Model.GetEntityTypes()) {
            foreach(var property in entityType.GetProperties()) {
                if(property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?)) {
                    if(string.IsNullOrEmpty(property.GetColumnType())) {
                        property.SetColumnType("numeric(19,4)");
                    }
                }
            }
        }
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

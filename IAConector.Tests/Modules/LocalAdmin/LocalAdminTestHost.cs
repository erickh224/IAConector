using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Diagnostics;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.LocalControl;
using IAConector.Abstractions.Pairing;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Modules.Pairing;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.EntityFramework.UnitOfWorks;
using IAConector.Tests.Infra.Persistence;
using IAConector.Tests.Modules.Forum;
using IAConector.Tests.Modules.Pairing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.LocalAdmin;

internal sealed class LocalAdminTestHost : IDisposable {

    public const string OwnerId = "1001";

    private readonly SqliteTestDatabase _database = new();
    private readonly ServiceProvider _services;

    public LocalAdminTestHost() {
        Directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));
        Pin = new AdminPinFile(AdminPinFile.PathIn(Directory), Time, 1_000);
        Herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<TimeProvider>(Time);
        services.AddSingleton(Health);
        services.AddSingleton(Pin);
        services.AddSingleton(new AdminSessions(Time, Microsoft.Extensions.Options.Options.Create(new LocalControlOptions())));
        services.AddSingleton<ILocalControlHandler, LocalAdminRequestHandler>();
        services.AddSingleton<ITelegramPairingApi>(PairingApi);
        services.AddSingleton<IPairingConfigWriter>(ConfigWriter);
        services.AddSingleton<PairingCoordinator>();
        services.AddSingleton<IOptions<ChatAccessOptions>>(Microsoft.Extensions.Options.Options.Create(AccessOptions));
        services.AddSingleton<IOptionsMonitor<HerdrSessionsOptions>>(new StaticOptions<HerdrSessionsOptions>(HerdrOptions));
        services.AddSingleton(new HerdrControllerIdentity());
        services.AddSingleton(Herdr.Object);
        services.AddSingleton<IEnumerable<IChatOutboundClient>>([Outbound]);
        services.AddScoped(_ => _database.CreateContext());
        services.AddScoped<IUnitOfWork>(sp => new UnitOfWork(sp.GetRequiredService<IAConectorDbContext>()));
        services.AddScoped<IChatIdentityManager, ChatIdentityManager>();
        services.AddScoped<IAccessAdministrationManager, AccessAdministrationManager>();
        services.AddScoped<IBotStatusManager, BotStatusManager>();
        _services = services.BuildServiceProvider();
    }

    public string Directory { get; }

    public ManualTimeProvider Time { get; } = new();

    public BotHealth Health { get; } = new();

    public AdminPinFile Pin { get; }

    public Mock<IHerdrClient> Herdr { get; } = new();

    public HerdrSessionsOptions HerdrOptions { get; } = new();

    public RecordingOutbound Outbound { get; } = new();

    public FakePairingApi PairingApi { get; } = new();

    public RecordingConfigWriter ConfigWriter { get; } = new();

    public PairingCoordinator Pairing => _services.GetRequiredService<PairingCoordinator>();

    public ChatAccessOptions AccessOptions { get; } = new() {
        Owners = [new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = OwnerId }]
    };

    public ILocalControlHandler Handler => _services.GetRequiredService<ILocalControlHandler>();

    public HerdrControllerIdentity Controller => _services.GetRequiredService<HerdrControllerIdentity>();

    public Task<LocalControlResponse> SendAsync(string op, string? token = null, string? pin = null, string? newPin = null, Guid? personId = null, string? role = null, string? kind = null, string? pairingId = null) {
        return Handler.HandleAsync(new LocalControlRequest { Id = "t", Op = op, Token = token, Pin = pin, NewPin = newPin, PersonId = personId, Role = role, Kind = kind, PairingId = pairingId });
    }

    public async Task<string> LoginAsync(string pin = "2468") {
        if(!Pin.State().Configured) {
            Pin.Set(pin);
        }

        var response = await SendAsync(LocalControlOperations.PinVerify, pin: pin);
        return response.Session!.Token;
    }

    public async Task<Guid> AddPersonAsync(string externalUserId, string name, string status = ChatIdentityStatus.Pending) {
        await using var context = _database.CreateContext();
        var identity = new ChatIdentity { Id = Guid.NewGuid(), Channel = "Telegram", ExternalUserId = externalUserId, DisplayName = name, Status = status, CreatedAt = DateTime.UtcNow };
        context.ChatIdentities.Add(identity);
        await context.SaveChangesAsync();
        return identity.Id;
    }

    public async Task<Guid> AddOwnerAsync() {
        await using var context = _database.CreateContext();
        return (await new ChatIdentityManager(new UnitOfWork(context)).EnsureOwnerAsync("Telegram", OwnerId, "Dueño")).Id;
    }

    public void Dispose() {
        _services.Dispose();
        _database.Dispose();
        if(System.IO.Directory.Exists(Directory)) {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }

    internal sealed class RecordingOutbound : IChatOutboundClient {
        public List<OutboundChatMessage> Sent { get; } = [];

        public ChatChannel Channel => ChatChannel.Telegram;

        public Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default) {
            lock(Sent) {
                Sent.Add(message);
            }

            return Task.CompletedTask;
        }

        public Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

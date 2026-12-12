using Ardalis.Specification;
using AwesomeAssertions;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Moq;

namespace IAConector.Tests.Modules.Mcp;

public class McpServerManagerTests {

    private const string _protectionPurpose = "IAConector.McpServerConfig.AuthorizationToken.v1";

    private readonly List<McpServerConfig> _servers = [];
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IRepositoryAsync<McpServerConfig>> _repository = new();
    private readonly RecordingLogger _logger = new();
    private readonly EphemeralDataProtectionProvider _dataProtection = new();
    private readonly McpOptions _options = new();

    public McpServerManagerTests() {
        _unitOfWork.Setup(x => x.Repository<McpServerConfig>()).Returns(_repository.Object);
        _repository.Setup(x => x.ListAsync(It.IsAny<ISpecification<McpServerConfig>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ISpecification<McpServerConfig> spec, CancellationToken _) => spec.Evaluate(_servers).ToList());
        _repository.Setup(x => x.FirstOrDefaultAsync(It.IsAny<ISpecification<McpServerConfig>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ISpecification<McpServerConfig> spec, CancellationToken _) => spec.Evaluate(_servers).FirstOrDefault());
    }

    [Fact]
    public async Task GetTurnServersAsync_SendsOnlyServersWithCredentials() {
        _servers.Add(Server("interno", token: "secreto"));
        _servers.Add(Server("linear", token: null));
        _servers.Add(Server("google", token: "otro", needsReconnect: true));
        _servers.Add(Server("apagado", token: "x", enabled: false));

        var turn = await Sut().GetTurnServersAsync();

        var ready = turn.Ready.Should().ContainSingle().Subject;
        ready.Name.Should().Be("interno");
        ready.AuthorizationToken.Should().Be("secreto");
        turn.Unavailable.Should().BeEquivalentTo(["linear", "google"]);
    }

    [Fact]
    public async Task MarkNeedsReconnectAsync_PersistsTheFlagSoTheServerIsNotSentAgain() {
        _servers.Add(Server("linear", token: "vencido"));
        var sut = Sut();

        await sut.MarkNeedsReconnectAsync("linear");
        var turn = await sut.GetTurnServersAsync();

        _servers[0].NeedsReconnect.Should().BeTrue();
        _servers[0].AuthFailedAtUtc.Should().NotBeNull();
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        turn.Ready.Should().BeEmpty();
        turn.Unavailable.Should().Equal("linear");
    }

    [Fact]
    public async Task BootstrapAsync_WarnsOnceAboutAnEnabledServerWithoutCredentials() {
        _servers.Add(Server("linear", token: null));
        _options.Servers = [Configured("")];

        await Sut().BootstrapAsync();

        _logger.Warnings.Should().ContainSingle(w => w.Contains("'linear' está habilitado pero sin credenciales"));
    }

    [Fact]
    public async Task BootstrapAsync_WithANewTokenInConfig_ClearsTheReconnectFlag() {
        _servers.Add(Server("linear", token: "viejo", needsReconnect: true));
        _options.Servers = [Configured("nuevo")];

        await Sut().BootstrapAsync();

        _servers[0].NeedsReconnect.Should().BeFalse();
    }

    [Fact]
    public async Task BootstrapAsync_WithTheSameTokenInConfig_KeepsTheReconnectFlag() {
        _servers.Add(Server("linear", token: "viejo", needsReconnect: true));
        _options.Servers = [Configured("viejo")];

        await Sut().BootstrapAsync();

        _servers[0].NeedsReconnect.Should().BeTrue();
    }

    private McpServerManager Sut() {
        return new McpServerManager(_unitOfWork.Object, _dataProtection, Microsoft.Extensions.Options.Options.Create(_options), new HttpClient(), _logger);
    }

    private static McpServerBootstrapOptions Configured(string token) {
        return new McpServerBootstrapOptions { Name = "linear", Url = "https://mcp.linear.app/mcp", Enabled = true, AuthorizationToken = token };
    }

    private McpServerConfig Server(string name, string? token, bool needsReconnect = false, bool enabled = true) {
        return new McpServerConfig {
            Id = Guid.NewGuid(),
            Name = name,
            Url = $"https://{name}.example/mcp",
            Enabled = enabled,
            AuthKind = McpAuthKind.Static,
            NeedsReconnect = needsReconnect,
            ProtectedAuthorizationToken = token == null ? null : _dataProtection.CreateProtector(_protectionPurpose).Protect(token)
        };
    }

    private sealed class RecordingLogger : ILogger<McpServerManager> {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            if(logLevel == LogLevel.Warning) {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}

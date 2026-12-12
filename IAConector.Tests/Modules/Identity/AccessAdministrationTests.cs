using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework.UnitOfWorks;
using IAConector.Tests.Infra.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.Identity;

public class AccessAdministrationTests : IDisposable {

    private const string _owner = "1001";
    private const string _otherOwner = "1002";

    private readonly SqliteTestDatabase _database = new();
    private readonly RecordingOutbound _outbound = new();
    private readonly ChatAccessOptions _options = new() {
        Owners = [
            new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _owner },
            new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _otherOwner }
        ]
    };

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task The_local_admin_approves_a_pending_person_who_gets_welcomed_and_owners_are_told() {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Pending);

        var change = await ApplyAsync(new AccessCommand(ana, AccessOperation.Approve, ChatRoles.Reader), AccessActor.LocalAdmin);

        change.Outcome.Should().Be(AccessChangeOutcome.Changed);
        change.WasWaiting.Should().BeTrue();
        change.Person!.State.Should().Be(AccessStates.Active);
        change.Person.Role.Should().Be(ChatRoles.Reader);
        (await PrincipalOfAsync("5005")).ApprovedBy.Should().Be("local admin");
        _outbound.Sent.Should().Contain(x => x.ConversationId == "5005" && x.Text.Contains("Ya tienes acceso"));
        _outbound.Sent.Where(x => x.Text.StartsWith("🖥️")).Select(x => x.ConversationId).Should().Equal(_owner, _otherOwner);
        _outbound.Sent.Single(x => x.ConversationId == _owner).Text.Should().Contain("Ana").And.Contain("lector");
    }

    [Fact]
    public async Task A_change_made_from_a_chat_does_not_send_the_PC_notice() {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Pending);

        await ApplyAsync(new AccessCommand(ana, AccessOperation.SetRole, ChatRoles.Operator), AccessActor.ChatOwner("Telegram", _owner, null));

        _outbound.Sent.Should().OnlyContain(x => x.ConversationId == "5005");
    }

    [Fact]
    public async Task Approve_only_works_on_pending_people_and_change_role_only_on_active_ones() {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Pending);

        (await ApplyAsync(new AccessCommand(ana, AccessOperation.ChangeRole, ChatRoles.Operator), AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.InvalidState);
        (await ApplyAsync(new AccessCommand(ana, AccessOperation.Approve, ChatRoles.Reader), AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.Changed);
        (await ApplyAsync(new AccessCommand(ana, AccessOperation.Approve, ChatRoles.Reader), AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.InvalidState);
        (await ApplyAsync(new AccessCommand(ana, AccessOperation.ChangeRole, ChatRoles.Reader), AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.Unchanged);

        var promoted = await ApplyAsync(new AccessCommand(ana, AccessOperation.ChangeRole, ChatRoles.Operator), AccessActor.LocalAdmin);

        promoted.Outcome.Should().Be(AccessChangeOutcome.Changed);
        promoted.Person!.Role.Should().Be(ChatRoles.Operator);
    }

    [Theory]
    [InlineData(ChatRoles.Owner)]
    [InlineData(ChatRoles.Guest)]
    [InlineData("root")]
    [InlineData(null)]
    public async Task Nobody_can_be_made_owner_or_given_an_unknown_role(string? role) {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Pending);

        var change = await ApplyAsync(new AccessCommand(ana, AccessOperation.Approve, role), AccessActor.LocalAdmin);

        change.Outcome.Should().Be(AccessChangeOutcome.InvalidRole);
        (await IdentityAsync("5005")).PrincipalId.Should().BeNull();
    }

    [Fact]
    public async Task Block_and_unblock_bring_an_approved_person_back_with_the_same_role() {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Pending);
        await ApplyAsync(new AccessCommand(ana, AccessOperation.Approve, ChatRoles.Operator), AccessActor.LocalAdmin);

        var blocked = await ApplyAsync(new AccessCommand(ana, AccessOperation.Block), AccessActor.LocalAdmin);
        var again = await ApplyAsync(new AccessCommand(ana, AccessOperation.Block), AccessActor.LocalAdmin);
        var unblocked = await ApplyAsync(new AccessCommand(ana, AccessOperation.Unblock), AccessActor.LocalAdmin);

        blocked.Person!.State.Should().Be(AccessStates.Blocked);
        again.Outcome.Should().Be(AccessChangeOutcome.Unchanged);
        unblocked.Outcome.Should().Be(AccessChangeOutcome.Changed);
        unblocked.Person!.State.Should().Be(AccessStates.Active);
        unblocked.Person.Role.Should().Be(ChatRoles.Operator);
        _outbound.Sent.Last().Text.Should().Contain("desbloqueado").And.Contain("operador");
    }

    [Fact]
    public async Task Unblocking_someone_never_approved_puts_the_request_back_to_pending() {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Blocked);

        var change = await ApplyAsync(new AccessCommand(ana, AccessOperation.Unblock), AccessActor.LocalAdmin);

        change.Person!.State.Should().Be(AccessStates.Pending);
        (await IdentityAsync("5005")).Status.Should().Be(ChatIdentityStatus.Pending);
        (await ApplyAsync(new AccessCommand(ana, AccessOperation.Unblock), AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.InvalidState);
    }

    [Fact]
    public async Task Configured_owners_are_read_only_for_everyone() {
        var owner = await AddOwnerAsync(_otherOwner);

        foreach(var command in new[] {
            new AccessCommand(owner, AccessOperation.Block),
            new AccessCommand(owner, AccessOperation.ChangeRole, ChatRoles.Reader),
            new AccessCommand(owner, AccessOperation.SetRole, ChatRoles.Reader)
        }) {
            (await ApplyAsync(command, AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.Protected);
            (await ApplyAsync(command, AccessActor.ChatOwner("Telegram", _owner, null))).Outcome.Should().Be(AccessChangeOutcome.Protected);
        }

        (await IdentityAsync(_otherOwner)).Status.Should().Be(ChatIdentityStatus.Active);
        _outbound.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_configured_owner_still_shows_as_owner_even_if_the_database_says_otherwise() {
        var id = await AddAsync(_otherOwner, "Otro", ChatIdentityStatus.Pending);

        var people = await AdministrationAsync(admin => admin.ListAsync(pendingOnly: false, 10));

        people.Single(x => x.Id == id).IsOwner.Should().BeTrue();
        (await ApplyAsync(new AccessCommand(id, AccessOperation.Approve, ChatRoles.Reader), AccessActor.LocalAdmin)).Outcome.Should().Be(AccessChangeOutcome.Protected);
    }

    [Fact]
    public async Task Nobody_can_change_their_own_access() {
        var bea = await AddAsync("6006", "Bea", ChatIdentityStatus.Pending);
        await ApplyAsync(new AccessCommand(bea, AccessOperation.Approve, ChatRoles.Operator), AccessActor.LocalAdmin);
        var principal = (await IdentityAsync("6006")).PrincipalId;

        var byChannel = await ApplyAsync(new AccessCommand(bea, AccessOperation.Block), AccessActor.ChatOwner("Telegram", "6006", null));
        var byPrincipal = await ApplyAsync(new AccessCommand(bea, AccessOperation.Block), AccessActor.ChatOwner("WhatsApp", "56900000000", principal));

        byChannel.Outcome.Should().Be(AccessChangeOutcome.Protected);
        byPrincipal.Outcome.Should().Be(AccessChangeOutcome.Protected);
    }

    [Fact]
    public async Task A_stale_version_or_an_unknown_person_changes_nothing() {
        var ana = await AddAsync("5005", "Ana", ChatIdentityStatus.Pending);

        var stale = await ApplyAsync(new AccessCommand(ana, AccessOperation.Block, ExpectedVersion: "old"), AccessActor.LocalAdmin);
        var missing = await ApplyAsync(new AccessCommand(Guid.NewGuid(), AccessOperation.Block), AccessActor.LocalAdmin);

        stale.Outcome.Should().Be(AccessChangeOutcome.Stale);
        missing.Outcome.Should().Be(AccessChangeOutcome.NotFound);
        (await IdentityAsync("5005")).Status.Should().Be(ChatIdentityStatus.Pending);
    }

    [Fact]
    public async Task The_list_carries_what_the_desktop_needs() {
        await AddAsync("5005", "Ana", ChatIdentityStatus.Pending, "anap");
        var bea = await AddAsync("6006", "Bea", ChatIdentityStatus.Pending);
        await ApplyAsync(new AccessCommand(bea, AccessOperation.Approve, ChatRoles.Reader), AccessActor.LocalAdmin);

        var all = await AdministrationAsync(admin => admin.ListAsync(pendingOnly: false, 10));
        var pending = await AdministrationAsync(admin => admin.ListAsync(pendingOnly: true, 10));
        var count = await AdministrationAsync(admin => admin.CountPendingAsync());

        all.Should().HaveCount(2);
        var ana = all.Single(x => x.ExternalUserId == "5005");
        ana.Should().BeEquivalentTo(new { DisplayName = "Ana", Username = "anap", Channel = "Telegram", State = AccessStates.Pending, Role = (string?)null, IsOwner = false });
        pending.Select(x => x.ExternalUserId).Should().Equal("5005");
        count.Should().Be(1);
    }

    [Fact]
    public async Task A_button_pressed_while_the_PC_changes_the_same_person_sees_the_change_and_does_nothing() {
        using var file = new SqliteTestFile();
        var ana = new ChatIdentity { Id = Guid.NewGuid(), Channel = "Telegram", ExternalUserId = "5005", DisplayName = "Ana", Status = ChatIdentityStatus.Pending, CreatedAt = DateTime.UtcNow };
        var shownVersion = AccessPerson.VersionOf(ana);
        await using(var setup = file.CreateContext()) {
            await setup.Database.MigrateAsync();
            setup.ChatIdentities.Add(ana);
            await setup.SaveChangesAsync();
        }

        var paused = new PausingIdentityManager(new ChatIdentityManager(new UnitOfWork(file.CreateContext())));
        var fromPc = Manager(paused).ApplyAsync(new AccessCommand(ana.Id, AccessOperation.Block), AccessActor.LocalAdmin);
        await paused.Reached.WaitAsync(TimeSpan.FromSeconds(10));
        var fromButton = Manager(new ChatIdentityManager(new UnitOfWork(file.CreateContext())))
            .ApplyAsync(new AccessCommand(ana.Id, AccessOperation.SetRole, ChatRoles.Operator, shownVersion), AccessActor.ChatOwner("Telegram", _owner, null));
        await Task.WhenAny(fromButton, Task.Delay(300));
        paused.Release.SetResult();

        (await fromPc).Outcome.Should().Be(AccessChangeOutcome.Changed);
        (await fromButton).Outcome.Should().Be(AccessChangeOutcome.Stale);
        await using var check = file.CreateContext();
        var stored = await check.ChatIdentities.SingleAsync(x => x.Id == ana.Id);
        stored.Status.Should().Be(ChatIdentityStatus.Blocked);
        stored.PrincipalId.Should().BeNull();
    }

    private AccessAdministrationManager Manager(IChatIdentityManager identities) {
        return new AccessAdministrationManager(identities, [_outbound], MsOptions.Create(_options), NullLogger<AccessAdministrationManager>.Instance);
    }

    private async Task<AccessChange> ApplyAsync(AccessCommand command, AccessActor actor) {
        return await AdministrationAsync(admin => admin.ApplyAsync(command, actor));
    }

    private async Task<T> AdministrationAsync<T>(Func<AccessAdministrationManager, Task<T>> action) {
        await using var context = _database.CreateContext();
        var admin = new AccessAdministrationManager(new ChatIdentityManager(new UnitOfWork(context)), [_outbound], MsOptions.Create(_options), NullLogger<AccessAdministrationManager>.Instance);
        return await action(admin);
    }

    private async Task<Guid> AddAsync(string externalUserId, string name, string status, string? username = null) {
        await using var context = _database.CreateContext();
        var identity = new ChatIdentity { Id = Guid.NewGuid(), Channel = "Telegram", ExternalUserId = externalUserId, DisplayName = name, Username = username, Status = status, CreatedAt = DateTime.UtcNow };
        context.ChatIdentities.Add(identity);
        await context.SaveChangesAsync();
        return identity.Id;
    }

    private async Task<Guid> AddOwnerAsync(string externalUserId) {
        await using var context = _database.CreateContext();
        var identity = await new ChatIdentityManager(new UnitOfWork(context)).EnsureOwnerAsync("Telegram", externalUserId, "Owner");
        return identity.Id;
    }

    private async Task<ChatIdentity> IdentityAsync(string externalUserId) {
        await using var context = _database.CreateContext();
        return await context.ChatIdentities.Include(x => x.Principal).SingleAsync(x => x.ExternalUserId == externalUserId);
    }

    private async Task<ChatPrincipal> PrincipalOfAsync(string externalUserId) {
        return (await IdentityAsync(externalUserId)).Principal!;
    }

    private sealed class PausingIdentityManager(IChatIdentityManager inner) : IChatIdentityManager {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task BlockAsync(ChatIdentity identity, CancellationToken cancellationToken = default) {
            _reached.TrySetResult();
            await Release.Task;
            await inner.BlockAsync(identity, cancellationToken);
        }

        public Task<ChatIdentity?> FindIdentityAsync(string channel, string externalUserId, string? displayName, string? username, CancellationToken cancellationToken = default) => inner.FindIdentityAsync(channel, externalUserId, displayName, username, cancellationToken);

        public Task<ChatIdentity> RegisterPendingAsync(string channel, string externalUserId, string? displayName, string? username, CancellationToken cancellationToken = default) => inner.RegisterPendingAsync(channel, externalUserId, displayName, username, cancellationToken);

        public Task<int> CountPendingAsync(CancellationToken cancellationToken = default) => inner.CountPendingAsync(cancellationToken);

        public Task<ChatIdentity?> GetIdentityAsync(Guid identityId, CancellationToken cancellationToken = default) => inner.GetIdentityAsync(identityId, cancellationToken);

        public Task<List<ChatIdentity>> ListIdentitiesAsync(bool pendingOnly, int limit, CancellationToken cancellationToken = default) => inner.ListIdentitiesAsync(pendingOnly, limit, cancellationToken);

        public Task ApplyRoleAsync(ChatIdentity identity, string role, string approvedBy, CancellationToken cancellationToken = default) => inner.ApplyRoleAsync(identity, role, approvedBy, cancellationToken);

        public Task UnblockAsync(ChatIdentity identity, CancellationToken cancellationToken = default) => inner.UnblockAsync(identity, cancellationToken);

        public Task<ChatIdentity> EnsureOwnerAsync(string channel, string externalUserId, string? displayName, CancellationToken cancellationToken = default) => inner.EnsureOwnerAsync(channel, externalUserId, displayName, cancellationToken);

        public Task<ChatConversation?> GetConversationAsync(string channel, string externalConversationId, CancellationToken cancellationToken = default) => inner.GetConversationAsync(channel, externalConversationId, cancellationToken);

        public Task<ChatConversation> UpsertConversationAsync(string channel, string externalConversationId, string kind, string status, string? title, string? minimumRole, CancellationToken cancellationToken = default) => inner.UpsertConversationAsync(channel, externalConversationId, kind, status, title, minimumRole, cancellationToken);

        public Task TrackAccessAsync(ChatIdentity identity, bool allowed, string outcome, CancellationToken cancellationToken = default) => inner.TrackAccessAsync(identity, allowed, outcome, cancellationToken);
    }

    private sealed class RecordingOutbound : IChatOutboundClient {
        public List<OutboundChatMessage> Sent { get; } = [];

        public ChatChannel Channel => ChatChannel.Telegram;

        public Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default) {
            Sent.Add(message);
            return Task.CompletedTask;
        }

        public Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

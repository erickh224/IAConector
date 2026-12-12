using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Options;
using IAConector.Application.Services.Security;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.EntityFramework.UnitOfWorks;
using IAConector.Tests.Infra.Persistence;
using IAConector.Tests.Modules.Forum;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.Identity;

public class AccessApprovalTests : IDisposable {

    private const string _owner = "1001";
    private const string _otherOwner = "1002";
    private const string _stranger = "5005";
    private const string _allowedGroup = "-100777";

    private readonly SqliteTestDatabase _database = new();
    private readonly ManualTimeProvider _time = new();
    private readonly RecordingKeyboard _keyboard = new();
    private readonly RecordingOutbound _outbound = new();
    private readonly AccessButtons _buttons;
    private readonly ChatAccessOptions _options = new() {
        Owners = [
            new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _owner },
            new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _otherOwner },
            new ChatAccessOwnerOptions { Channel = "WhatsApp", ExternalUserId = "56911111111" }
        ]
    };
    private readonly AccessRequestNotifier _notifier;

    public AccessApprovalTests() {
        _buttons = new AccessButtons(_time);
        _notifier = new AccessRequestNotifier(new StaticOptions<ChatAccessOptions>(_options), [_keyboard], _buttons, NullLogger<AccessRequestNotifier>.Instance);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_stranger_is_registered_once_and_every_Telegram_owner_gets_the_buttons() {
        var first = await AuthorizeAsync(Private(_stranger, "Ana Pérez", "anap"));
        var second = await AuthorizeAsync(Private(_stranger, "Ana Pérez", "anap"));

        first.Allowed.Should().BeFalse();
        first.ReplyText.Should().Contain("pendiente de aprobación");
        second.ReplyText.Should().BeNull();
        await using var context = _database.CreateContext();
        var identity = await context.ChatIdentities.SingleAsync(x => x.ExternalUserId == _stranger);
        identity.Status.Should().Be(ChatIdentityStatus.Pending);
        identity.Username.Should().Be("anap");
        _keyboard.Sent.Select(x => x.ConversationId).Should().Equal(_owner, _otherOwner);
        _keyboard.Sent[0].Text.Should().Contain("Ana Pérez").And.Contain("@anap").And.Contain(_stranger).And.Contain("Telegram");
        _keyboard.Sent[0].Rows.Single().Select(b => b.Text).Should().Equal("Lector", "Operador", "Bloquear");
    }

    [Fact]
    public async Task The_pending_reply_comes_back_after_a_day_without_notifying_owners_again() {
        await AuthorizeAsync(Private(_stranger));
        await using(var context = _database.CreateContext()) {
            var identity = await context.ChatIdentities.SingleAsync(x => x.ExternalUserId == _stranger);
            identity.PendingNoticeAt = DateTime.UtcNow.AddHours(-25);
            await context.SaveChangesAsync();
        }

        var decision = await AuthorizeAsync(Private(_stranger));

        decision.ReplyText.Should().Contain("pendiente de aprobación");
        _keyboard.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_stranger_in_a_group_that_is_not_allowed_is_ignored_without_registering() {
        var decision = await AuthorizeAsync(Group(_stranger, "-100999"));

        decision.Outcome.Should().Be(ChatAccessOutcome.ConversationNotAllowed);
        decision.ReplyText.Should().BeNull();
        (await CountIdentitiesAsync(_stranger)).Should().Be(0);
        _keyboard.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_stranger_in_an_allowed_group_is_registered() {
        await AllowGroupAsync();

        var decision = await AuthorizeAsync(Group(_stranger, _allowedGroup));

        decision.Outcome.Should().Be(ChatAccessOutcome.Pending);
        (await CountIdentitiesAsync(_stranger)).Should().Be(1);
        _keyboard.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task With_auto_register_off_strangers_are_ignored_silently() {
        _options.AutoRegisterUnknown = false;

        var decision = await AuthorizeAsync(Private(_stranger));

        decision.Outcome.Should().Be(ChatAccessOutcome.Unknown);
        decision.ReplyText.Should().BeNull();
        (await CountIdentitiesAsync(_stranger)).Should().Be(0);
        _keyboard.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Once_the_pending_list_is_full_new_strangers_are_not_registered() {
        await using(var context = _database.CreateContext()) {
            for(var i = 0; i < ChatIdentityLimits.MaxPending; i++) {
                context.ChatIdentities.Add(new ChatIdentity { Id = Guid.NewGuid(), Channel = "Telegram", ExternalUserId = $"90{i}", CreatedAt = DateTime.UtcNow });
            }
            await context.SaveChangesAsync();
        }

        var decision = await AuthorizeAsync(Private(_stranger));

        decision.Allowed.Should().BeFalse();
        decision.ReplyText.Should().BeNull();
        (await CountIdentitiesAsync(_stranger)).Should().Be(0);
        _keyboard.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task The_owner_approves_with_a_button_and_the_person_gets_in() {
        await AuthorizeAsync(Private(_stranger));

        var outcome = await PressAsync(_owner, ButtonFor(_owner, "Lector"));

        outcome.Ack.Should().Be("Listo.");
        outcome.ReplacementText.Should().Contain("ahora es lector");
        var decision = await AuthorizeAsync(Private(_stranger));
        decision.Allowed.Should().BeTrue();
        decision.Role.Should().Be(ChatRoles.Reader);
        await using var context = _database.CreateContext();
        (await context.ChatPrincipals.SingleAsync(x => x.Role == ChatRoles.Reader)).ApprovedBy.Should().Be(_owner);
        _outbound.Sent.Should().ContainSingle(x => x.ConversationId == _stranger);
    }

    [Fact]
    public async Task Someone_who_is_not_an_owner_cannot_use_an_access_button() {
        await AuthorizeAsync(Private(_stranger));
        await PressAsync(_owner, ButtonFor(_owner, "Operador"));
        await AuthorizeAsync(Private("6006"));

        var outcome = await PressAsync(_stranger, _buttons.For(await IdentityAsync("6006"), _stranger)[0].CallbackData);

        outcome.Ack.Should().Be("Este botón no es para ti.");
        (await IdentityAsync("6006")).Status.Should().Be(ChatIdentityStatus.Pending);
    }

    [Fact]
    public async Task An_owner_cannot_press_the_buttons_sent_to_another_owner() {
        await AuthorizeAsync(Private(_stranger));

        var outcome = await PressAsync(_otherOwner, ButtonFor(_owner, "Bloquear"));

        outcome.Ack.Should().Be("Este botón no es para ti.");
        (await IdentityAsync(_stranger)).Status.Should().Be(ChatIdentityStatus.Pending);
    }

    [Fact]
    public async Task An_expired_button_does_nothing() {
        await AuthorizeAsync(Private(_stranger));
        var button = ButtonFor(_owner, "Lector");
        _time.Advance(AccessButtons.Lifetime + TimeSpan.FromMinutes(1));

        var outcome = await PressAsync(_owner, button);

        outcome.Ack.Should().Contain("venció");
        (await IdentityAsync(_stranger)).Status.Should().Be(ChatIdentityStatus.Pending);
    }

    [Fact]
    public async Task A_button_shown_before_another_owner_decided_does_not_undo_that_decision() {
        await AuthorizeAsync(Private(_stranger));
        await PressAsync(_otherOwner, ButtonFor(_otherOwner, "Bloquear"));

        var outcome = await PressAsync(_owner, ButtonFor(_owner, "Lector"));

        outcome.Ack.Should().Be("Esto ya cambió.");
        outcome.ReplacementText.Should().Contain("bloqueado");
        (await IdentityAsync(_stranger)).Status.Should().Be(ChatIdentityStatus.Blocked);
    }

    [Fact]
    public async Task A_blocked_person_is_ignored_silently() {
        await AuthorizeAsync(Private(_stranger));
        await PressAsync(_owner, ButtonFor(_owner, "Bloquear"));

        var decision = await AuthorizeAsync(Private(_stranger));

        decision.Outcome.Should().Be(ChatAccessOutcome.Blocked);
        decision.ReplyText.Should().BeNull();
        _outbound.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Owners_cannot_change_themselves_or_another_owner() {
        await AuthorizeAsync(Private(_otherOwner));
        await AuthorizeAsync(Private(_owner));

        var other = await PressAsync(_owner, _buttons.For(await IdentityAsync(_otherOwner), _owner).Single(b => b.Text == "Bloquear").CallbackData);
        var self = await PressAsync(_owner, _buttons.For(await IdentityAsync(_owner), _owner).Single(b => b.Text == "Bloquear").CallbackData);

        other.Ack.Should().Contain("No puedes");
        self.Ack.Should().Contain("No puedes");
        (await IdentityAsync(_otherOwner)).Status.Should().Be(ChatIdentityStatus.Active);
        (await IdentityAsync(_owner)).Status.Should().Be(ChatIdentityStatus.Active);
    }

    [Fact]
    public async Task Access_command_lists_people_with_buttons_only_for_the_ones_an_owner_can_change() {
        await AuthorizeAsync(Private(_otherOwner));
        await AuthorizeAsync(Private(_stranger, "Ana"));

        var result = await CommandAsync(Private(_owner), "");

        result.Reply.Should().Contain("Ana").And.Contain(_otherOwner).And.Contain("pendiente");
        var row = result.Keyboard.Should().ContainSingle().Which;
        var number = result.Reply!.Split('\n').Single(line => line.Contains("Ana")).Split('.')[0];
        row.Select(b => b.Text).Should().Equal($"{number} · Lector", $"{number} · Operador", $"{number} · Bloquear");
    }

    [Fact]
    public async Task A_list_button_keeps_the_list_and_answers_in_the_ack() {
        await AuthorizeAsync(Private(_stranger, "Ana"));
        await AuthorizeAsync(Private("6006", "Beto"));
        var list = await CommandAsync(Private(_owner), "pendientes");
        var anaRow = list.Keyboard!.Single(row => row[0].Text.StartsWith(list.Reply!.Split('\n').Single(line => line.Contains("Ana")).Split('.')[0] + " ·"));

        var outcome = await PressAsync(_owner, anaRow.Single(b => b.Text.EndsWith("Lector")).CallbackData);
        var again = await PressAsync(_owner, anaRow.Single(b => b.Text.EndsWith("Operador")).CallbackData);

        outcome.ReplacementText.Should().BeNull();
        outcome.Ack.Should().Contain("Ana").And.Contain("ahora es lector");
        again.ReplacementText.Should().BeNull();
        again.Ack.Should().StartWith("Esto ya cambió");
        (await IdentityAsync("6006")).Status.Should().Be(ChatIdentityStatus.Pending);
    }

    [Fact]
    public async Task Access_pending_lists_only_the_requests() {
        await AuthorizeAsync(Private(_otherOwner));
        await AuthorizeAsync(Private(_stranger, "Ana"));

        var result = await CommandAsync(Private(_owner), "pendientes");

        result.Reply.Should().Contain("Ana").And.NotContain(_otherOwner);
    }

    [Fact]
    public async Task Access_command_is_only_for_owners_and_only_in_private() {
        await AuthorizeAsync(Private(_stranger));
        await PressAsync(_owner, ButtonFor(_owner, "Operador"));

        (await CommandAsync(Private(_stranger), "")).Reply.Should().Be("Solo un owner puede administrar el acceso.");
        await AllowGroupAsync();
        (await CommandAsync(Group(_owner, _allowedGroup), "")).Reply.Should().Contain("chat privado");
    }

    private async Task AllowGroupAsync() {
        await using var context = _database.CreateContext();
        context.ChatConversations.Add(new ChatConversation { Id = Guid.NewGuid(), Channel = "Telegram", ExternalConversationId = _allowedGroup, Status = ChatConversationStatus.Allowed, CreatedAt = DateTime.UtcNow });
        await context.SaveChangesAsync();
    }

    private string ButtonFor(string ownerId, string label) {
        return _keyboard.Sent.Last(x => x.ConversationId == ownerId).Rows.Single().Single(b => b.Text == label).CallbackData;
    }

    private async Task<Application.Modules.Identity.Dtos.ChatAccessDecision> AuthorizeAsync(InboundChatMessage message) {
        using var scope = Scope();
        return await scope.Access.AuthorizeAsync(message);
    }

    private async Task<Application.Modules.ChatAssistant.ChatButtonOutcome> PressAsync(string presserId, string callbackData) {
        using var scope = Scope();
        var presser = Private(presserId);
        (await scope.Access.AuthorizeAsync(presser)).Allowed.Should().BeTrue("solo llega al botón quien pasa el control de acceso");
        return await scope.Admin.HandleButtonAsync(presser, callbackData);
    }

    private async Task<Application.Modules.ChatAssistant.ChatCommandResult> CommandAsync(InboundChatMessage message, string arguments) {
        using var scope = Scope();
        await scope.Access.AuthorizeAsync(message);
        return await scope.Admin.ExecuteAsync(arguments, message);
    }

    private async Task<ChatIdentity> IdentityAsync(string externalUserId) {
        await using var context = _database.CreateContext();
        return await context.ChatIdentities.Include(x => x.Principal).SingleAsync(x => x.ExternalUserId == externalUserId);
    }

    private async Task<int> CountIdentitiesAsync(string externalUserId) {
        await using var context = _database.CreateContext();
        return await context.ChatIdentities.CountAsync(x => x.ExternalUserId == externalUserId);
    }

    private AccessScope Scope() {
        var context = _database.CreateContext();
        var identities = new ChatIdentityManager(new UnitOfWork(context));
        var user = new CurrentChatUser();
        var access = new ChatAccessAppService(identities, _notifier, user, MsOptions.Create(_options), MsOptions.Create(new TelegramForumOptions()), NullLogger<ChatAccessAppService>.Instance);
        var admin = new AccessAdminManager(new AccessAdministrationManager(identities, [_outbound], MsOptions.Create(_options), NullLogger<AccessAdministrationManager>.Instance), _buttons, user);
        return new AccessScope(context, access, admin);
    }

    private static InboundChatMessage Private(string senderId, string? name = null, string? username = null) {
        return new InboundChatMessage {
            MessageId = Guid.NewGuid().ToString("N"),
            Channel = ChatChannel.Telegram,
            ConversationId = senderId,
            Sender = new ChatUser { Id = senderId, DisplayName = name, Username = username },
            Text = "hola"
        };
    }

    private static InboundChatMessage Group(string senderId, string chatId) {
        return new InboundChatMessage {
            MessageId = Guid.NewGuid().ToString("N"),
            Channel = ChatChannel.Telegram,
            ConversationId = chatId,
            IsGroupConversation = true,
            Sender = new ChatUser { Id = senderId },
            Text = "hola"
        };
    }

    private sealed record AccessScope(IAConectorDbContext Context, ChatAccessAppService Access, AccessAdminManager Admin) : IDisposable {
        public void Dispose() => Context.Dispose();
    }

    private sealed class RecordingKeyboard : IChatKeyboardPrompt {
        public List<(string ConversationId, string Text, IReadOnlyList<IReadOnlyList<ChatButton>> Rows)> Sent { get; } = [];

        public ChatChannel Channel => ChatChannel.Telegram;

        public Task SendKeyboardAsync(string conversationId, string text, IReadOnlyList<IReadOnlyList<ChatButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default) {
            Sent.Add((conversationId, text, rows));
            return Task.CompletedTask;
        }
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

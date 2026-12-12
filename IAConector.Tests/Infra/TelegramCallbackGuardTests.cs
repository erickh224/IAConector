using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Infra.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramCallbackGuardTests {

    private const string _ownerId = "1001";
    private const string _forumChatId = "-1009876543210";

    private readonly Mock<IChatIdentityManager> _identities = new();
    private readonly TelegramForumOptions _forum = new() { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };

    public TelegramCallbackGuardTests() {
        _identities.Setup(x => x.EnsureOwnerAsync("Telegram", _ownerId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Identity(_ownerId, ChatRoles.Owner, ChatIdentityStatus.Active));
    }

    [Theory]
    [InlineData("approval:approve:" + "6f1c3c9e-1111-4c4c-9a9a-123456789abc")]
    [InlineData("hd:1:w1:p1")]
    [InlineData("ha:v:w1:p1")]
    public async Task Owner_button_in_the_forum_passes(string data) {
        var verdict = await Guard().AuthorizeAsync(Callback(_ownerId, _forumChatId, data, threadId: 45), CancellationToken.None);

        verdict.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Owner_button_in_the_private_chat_passes() {
        var verdict = await Guard().AuthorizeAsync(Callback(_ownerId, _ownerId, "ha:v:w1:p1"), CancellationToken.None);

        verdict.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Unknown_prefix_is_rejected_even_for_the_owner() {
        var verdict = await Guard().AuthorizeAsync(Callback(_ownerId, _ownerId, "nuevo:algo"), CancellationToken.None);

        verdict.Should().Be(TelegramCallbackVerdict.Deny(TelegramCallbackGuard.UnknownButtonAck));
    }

    [Fact]
    public async Task Button_in_another_group_is_rejected() {
        var verdict = await Guard().AuthorizeAsync(Callback(_ownerId, "-1005555", "ha:v:w1:p1"), CancellationToken.None);

        verdict.Should().Be(TelegramCallbackVerdict.Deny(TelegramCallbackGuard.WrongChatAck));
    }

    [Fact]
    public async Task Button_in_someone_elses_private_chat_is_rejected() {
        var verdict = await Guard().AuthorizeAsync(Callback(_ownerId, "2002", "ha:v:w1:p1"), CancellationToken.None);

        verdict.Allowed.Should().BeFalse();
    }

    [Fact]
    public async Task Stranger_in_the_forum_is_rejected() {
        var verdict = await Guard().AuthorizeAsync(Callback("2002", _forumChatId, "ha:v:w1:p1", threadId: 45), CancellationToken.None);

        verdict.Should().Be(TelegramCallbackVerdict.Deny(TelegramCallbackGuard.NotAllowedAck));
    }

    [Fact]
    public async Task Blocked_user_is_rejected_in_its_own_private_chat() {
        _identities.Setup(x => x.FindIdentityAsync("Telegram", "3003", It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Identity("3003", ChatRoles.Owner, ChatIdentityStatus.Blocked));

        var verdict = await Guard().AuthorizeAsync(Callback("3003", "3003", "approval:approve:x"), CancellationToken.None);

        verdict.Should().Be(TelegramCallbackVerdict.Deny(TelegramCallbackGuard.NotAllowedAck));
    }

    [Fact]
    public void Probe_carries_the_chat_topic_and_who_pressed() {
        var probe = Guard().ToAccessProbe(Callback(_ownerId, _forumChatId, "ha:v:w1:p1", threadId: 45));

        probe.Channel.Should().Be(ChatChannel.Telegram);
        probe.ConversationId.Should().Be(_forumChatId + ":45");
        probe.ThreadId.Should().Be(45);
        probe.Sender.Id.Should().Be(_ownerId);
        probe.IsGroupConversation.Should().BeTrue();
    }

    private TelegramCallbackGuard Guard() {
        var access = new ChatAccessAppService(
            _identities.Object,
            Mock.Of<IAccessRequestNotifier>(),
            new Mock<ICurrentChatUser>().Object,
            Options.Create(new ChatAccessOptions { Owners = [new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _ownerId }] }),
            Options.Create(_forum),
            NullLogger<ChatAccessAppService>.Instance);
        var forumMonitor = new Mock<IOptionsMonitor<TelegramForumOptions>>();
        forumMonitor.Setup(x => x.CurrentValue).Returns(_forum);

        return new TelegramCallbackGuard(
            ["approval:", "hd:", "ha:"],
            forumMonitor.Object,
            async (probe, ct) => (await access.AuthorizeAsync(probe, ct)).Allowed,
            TimeProvider.System,
            NullLogger.Instance);
    }

    private static TelegramCallbackQuery Callback(string fromId, string chatId, string data, long? threadId = null) {
        return new TelegramCallbackQuery { Id = "cb", ChatId = chatId, ThreadId = threadId, MessageId = 9, FromId = fromId, Data = data };
    }

    private static ChatIdentity Identity(string userId, string role, string status) {
        var principal = new ChatPrincipal { Id = Guid.NewGuid(), Role = role, Status = ChatPrincipalStatus.Active };
        return new ChatIdentity {
            Id = Guid.NewGuid(),
            Channel = "Telegram",
            ExternalUserId = userId,
            Status = status,
            PrincipalId = principal.Id,
            Principal = principal
        };
    }
}

using AwesomeAssertions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.Identity;

public class ChatAccessForumTests {

    private const string _ownerId = "1001";
    private const string _forumChatId = "-1009876543210";

    private readonly Mock<IChatIdentityManager> _identities = new();
    private readonly Mock<ICurrentChatUser> _currentUser = new();

    public ChatAccessForumTests() {
        _identities.Setup(x => x.EnsureOwnerAsync("Telegram", _ownerId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ActiveIdentity(_ownerId, ChatRoles.Owner));
    }

    [Fact]
    public async Task Forum_owner_is_allowed_without_a_conversation_entry() {
        var decision = await Service(Forum()).AuthorizeAsync(Message(_ownerId, _forumChatId, isGroup: true));

        decision.Allowed.Should().BeTrue();
        _identities.Verify(x => x.GetConversationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Forum_topic_is_authorized_by_its_chat_id() {
        var message = Message(_ownerId, _forumChatId + ":45", isGroup: true, threadId: 45);

        var decision = await Service(Forum()).AuthorizeAsync(message);

        decision.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Topic_of_an_allowed_regular_group_is_looked_up_by_the_group_chat_id() {
        _identities.Setup(x => x.GetConversationAsync("Telegram", "-1005555", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatConversation { Channel = "Telegram", ExternalConversationId = "-1005555", Status = ChatConversationStatus.Allowed });

        var decision = await Service(new TelegramForumOptions()).AuthorizeAsync(Message(_ownerId, "-1005555:9", isGroup: true, threadId: 9));

        decision.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Forum_stranger_is_denied_silently_and_not_registered() {
        var decision = await Service(Forum()).AuthorizeAsync(Message("2002", _forumChatId, isGroup: true));

        decision.Allowed.Should().BeFalse();
        decision.ReplyText.Should().BeNull();
        _identities.Verify(x => x.FindIdentityAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Forum_whitelisted_user_goes_through_the_normal_identity_checks() {
        var forum = Forum();
        forum.ForumAllowedUserIds.Add("3003");
        _identities.Setup(x => x.FindIdentityAsync("Telegram", "3003", It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ActiveIdentity("3003", ChatRoles.Reader));

        var decision = await Service(forum).AuthorizeAsync(Message("3003", _forumChatId, isGroup: true));

        decision.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Private_mode_keeps_requiring_the_group_in_the_conversation_list() {
        var decision = await Service(new TelegramForumOptions { ForumChatId = _forumChatId }).AuthorizeAsync(Message(_ownerId, _forumChatId, isGroup: true));

        decision.Allowed.Should().BeFalse();
        decision.Outcome.Should().Be(ChatAccessOutcome.ConversationNotAllowed);
    }

    [Fact]
    public async Task Private_chat_of_the_owner_is_unchanged() {
        var decision = await Service(Forum()).AuthorizeAsync(Message(_ownerId, _ownerId, isGroup: false));

        decision.Allowed.Should().BeTrue();
    }

    private ChatAccessAppService Service(TelegramForumOptions forum) {
        var access = new ChatAccessOptions {
            Owners = [new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _ownerId }]
        };
        return new ChatAccessAppService(
            _identities.Object,
            Mock.Of<IAccessRequestNotifier>(),
            _currentUser.Object,
            Microsoft.Extensions.Options.Options.Create(access),
            Microsoft.Extensions.Options.Options.Create(forum),
            NullLogger<ChatAccessAppService>.Instance);
    }

    private static TelegramForumOptions Forum() {
        return new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
    }

    private static InboundChatMessage Message(string senderId, string conversationId, bool isGroup, long? threadId = null) {
        return new InboundChatMessage {
            MessageId = "1",
            Channel = ChatChannel.Telegram,
            ConversationId = conversationId,
            ThreadId = threadId,
            Sender = new ChatUser { Id = senderId },
            Text = "hola",
            IsGroupConversation = isGroup
        };
    }

    private static ChatIdentity ActiveIdentity(string userId, string role) {
        var principal = new ChatPrincipal { Id = Guid.NewGuid(), Role = role, Status = ChatPrincipalStatus.Active };
        return new ChatIdentity {
            Id = Guid.NewGuid(),
            Channel = "Telegram",
            ExternalUserId = userId,
            Status = ChatIdentityStatus.Active,
            PrincipalId = principal.Id,
            Principal = principal
        };
    }
}

using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Abstractions.Pairing;
using IAConector.Application.Modules.Pairing;
using IAConector.Domain.Tools;
using IAConector.Tests.Modules.LocalAdmin;

namespace IAConector.Tests.Modules.Pairing;

public sealed class PairingCoordinatorTests : IDisposable {

    private const long _ownerUserId = 777001;
    private const long _basicGroupId = -4001;
    private const long _supergroupId = -1004001;

    private readonly LocalAdminTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Owner_link_is_a_start_deep_link_with_a_fresh_code() {
        var pairing = await StartAsync(PairingKinds.Owner);

        pairing.State.Should().Be(PairingStates.Waiting);
        pairing.Link.Should().StartWith("https://t.me/MiConectorBot?start=");
        PairingCodes.LooksLikeCode(CodeOf(pairing)).Should().BeTrue();
        pairing.ExpiresAt.Should().Be(_host.Time.GetUtcNow() + PairingCoordinator.CodeLifetime);
    }

    [Fact]
    public async Task Group_link_asks_to_add_the_bot_as_admin_with_the_rights_it_uses() {
        var pairing = await StartAsync(PairingKinds.Group);

        pairing.Link.Should().StartWith("https://t.me/MiConectorBot?startgroup=");
        pairing.Link.Should().EndWith("&admin=manage_topics+delete_messages");
    }

    [Fact]
    public async Task Without_telegram_there_is_nothing_to_pair() {
        _host.PairingApi.IsAvailable = false;

        var started = await _host.Pairing.StartAsync(PairingKinds.Owner);

        started.Pairing.Should().BeNull();
        started.Problem.Should().Contain("Telegram está apagado");
    }

    [Fact]
    public async Task Start_with_the_owner_code_saves_the_owner_registers_it_and_welcomes_them() {
        var pairing = await StartAsync(PairingKinds.Owner);

        (await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing)))).Should().BeTrue();

        _host.Pairing.OwnerPaired.Should().BeTrue();
        _host.ConfigWriter.Owners.Should().Equal((_ownerUserId, "Ana Pérez"));
        var status = (await _host.Pairing.StatusAsync(pairing.Id))!;
        status.State.Should().Be(PairingStates.Done);
        status.Owner.Should().Be(new PairedOwnerInfo("777001", "Ana Pérez", "ana"));
        status.RestartRequired.Should().BeTrue();
        status.Link.Should().BeNull();
        status.Message.Should().Be("Vinculado: Ana Pérez (@ana).");
        _host.PairingApi.Sent.Should().ContainSingle().Which.Text.Should().StartWith("¡Hola, Ana Pérez! Quedaste vinculado como dueño");
        var token = await _host.LoginAsync();
        var people = (await _host.SendAsync(LocalControlOperations.PeopleList, token: token)).People!;
        people.Should().Contain(p => p.ExternalUserId == "777001" && p.Role == ChatRoles.Owner);
    }

    [Fact]
    public async Task A_code_works_only_once() {
        var pairing = await StartAsync(PairingKinds.Owner);
        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing)));

        (await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing), userId: 999))).Should().BeTrue();

        _host.ConfigWriter.Owners.Should().ContainSingle();
        _host.PairingApi.Sent.Last().Text.Should().Be(PairingText.InvalidCode);
    }

    [Fact]
    public async Task A_code_expires_after_ten_minutes() {
        var pairing = await StartAsync(PairingKinds.Owner);
        _host.Time.Advance(PairingCoordinator.CodeLifetime);

        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing)));

        _host.ConfigWriter.Owners.Should().BeEmpty();
        _host.PairingApi.Sent.Should().ContainSingle().Which.Text.Should().Be(PairingText.InvalidCode);
        (await _host.Pairing.StatusAsync(pairing.Id))!.State.Should().Be(PairingStates.Expired);
    }

    [Fact]
    public async Task Finished_pairings_are_forgotten_after_a_while() {
        var pairing = await StartAsync(PairingKinds.Owner);
        _host.Time.Advance(PairingCoordinator.CodeLifetime + PairingCoordinator.KeepFinished + TimeSpan.FromSeconds(1));

        (await _host.Pairing.StatusAsync(pairing.Id)).Should().BeNull();
    }

    [Fact]
    public async Task An_unknown_code_gets_a_neutral_reply_and_a_payload_that_is_not_a_code_goes_to_the_normal_chat() {
        (await _host.Pairing.HandleAsync(PrivateStart(PairingCodes.NewCode()))).Should().BeTrue();
        (await _host.Pairing.HandleAsync(PrivateStart("hola"))).Should().BeFalse();

        _host.PairingApi.Sent.Should().ContainSingle().Which.Should().Be((_ownerUserId, PairingText.InvalidCode));
    }

    [Fact]
    public async Task An_owner_code_seen_in_a_group_is_burned_so_no_member_can_redeem_it() {
        var pairing = await StartAsync(PairingKinds.Owner);

        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _basicGroupId));
        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing), userId: 999));

        _host.PairingApi.Sent.Select(s => s.Text).Should().Equal(PairingText.InvalidCode, PairingText.InvalidCode);
        _host.ConfigWriter.Owners.Should().BeEmpty();
        var status = (await _host.Pairing.StatusAsync(pairing.Id))!;
        status.State.Should().Be(PairingStates.Error);
        status.Message.Should().Be(PairingText.WrongChat(PairingKinds.Owner));
        _host.Pairing.OwnerPaired.Should().BeFalse();
    }

    [Fact]
    public async Task A_group_code_used_in_a_private_chat_is_burned_and_stores_no_group() {
        var pairing = await StartAsync(PairingKinds.Group);

        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing)));
        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _supergroupId, TelegramChatTypes.Supergroup));

        _host.PairingApi.Sent.Select(s => s.Text).Should().Equal(PairingText.InvalidCode, PairingText.InvalidCode);
        _host.ConfigWriter.ForumGroups.Should().BeEmpty();
        (await _host.Pairing.StatusAsync(pairing.Id))!.State.Should().Be(PairingStates.Error);
    }

    [Fact]
    public async Task Starting_again_replaces_the_earlier_pairing_of_the_same_kind() {
        var first = await StartAsync(PairingKinds.Owner);
        var group = await StartAsync(PairingKinds.Group);
        var second = await StartAsync(PairingKinds.Owner);

        (await _host.Pairing.StatusAsync(first.Id))!.State.Should().Be(PairingStates.Cancelled);
        _host.Pairing.ActiveCount.Should().Be(2);
        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(first)));
        _host.ConfigWriter.Owners.Should().BeEmpty();
        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(second)));
        _host.ConfigWriter.Owners.Should().ContainSingle();
        (await _host.Pairing.StatusAsync(group.Id))!.State.Should().Be(PairingStates.Waiting);
    }

    [Fact]
    public async Task Cancel_invalidates_the_code() {
        var pairing = await StartAsync(PairingKinds.Owner);

        (await _host.Pairing.CancelAsync(pairing.Id))!.State.Should().Be(PairingStates.Cancelled);
        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing)));

        _host.ConfigWriter.Owners.Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_without_topics_waits_for_them_and_is_saved_once_it_becomes_a_forum() {
        var pairing = await StartAsync(PairingKinds.Group);
        _host.PairingApi.Chats[_basicGroupId] = new TelegramPairingChat(_basicGroupId, TelegramChatTypes.Group, "Equipo", false, null);

        (await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _basicGroupId))).Should().BeTrue();

        var waiting = (await _host.Pairing.StatusAsync(pairing.Id))!;
        waiting.State.Should().Be(PairingStates.NeedsTopics);
        waiting.Group!.Title.Should().Be("Equipo");
        waiting.Group.TopicsEnabled.Should().BeFalse();
        waiting.Group.Saved.Should().BeFalse();
        _host.ConfigWriter.ForumGroups.Should().BeEmpty();
        _host.PairingApi.Sent.Should().ContainSingle().Which.Text.Should().Contain("activa «Temas»");

        _host.PairingApi.Chats[_basicGroupId] = new TelegramPairingChat(_basicGroupId, TelegramChatTypes.Group, null, false, _supergroupId);
        _host.PairingApi.Chats[_supergroupId] = new TelegramPairingChat(_supergroupId, TelegramChatTypes.Supergroup, "Equipo", true, null);
        _host.PairingApi.Rights[_supergroupId] = new TelegramPairingRights("administrator", true, false);
        _host.Time.Advance(PairingCoordinator.RefreshInterval);

        var done = (await _host.Pairing.StatusAsync(pairing.Id))!;
        done.State.Should().Be(PairingStates.Done);
        done.Group!.ChatId.Should().Be("-1004001");
        done.Group.TopicsEnabled.Should().BeTrue();
        done.Group.Saved.Should().BeTrue();
        done.Group.MissingRights.Should().Equal(TelegramAdminRights.DeleteMessages);
        done.RestartRequired.Should().BeTrue();
        _host.ConfigWriter.ForumGroups.Should().Equal(_supergroupId);
        _host.PairingApi.Sent.Last().ChatId.Should().Be(_supergroupId);
        _host.PairingApi.Sent.Last().Text.Should().StartWith("Listo: este grupo quedó vinculado");
    }

    [Fact]
    public async Task Status_checks_telegram_at_most_every_few_seconds() {
        var pairing = await StartAsync(PairingKinds.Group);
        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _basicGroupId));
        var checks = _host.PairingApi.ChatChecks;

        await _host.Pairing.StatusAsync(pairing.Id);
        await _host.Pairing.StatusAsync(pairing.Id);

        _host.PairingApi.ChatChecks.Should().Be(checks);
        _host.Time.Advance(PairingCoordinator.RefreshInterval);
        await _host.Pairing.StatusAsync(pairing.Id);
        _host.PairingApi.ChatChecks.Should().Be(checks + 1);
    }

    [Fact]
    public async Task A_forum_where_the_bot_is_not_admin_reports_the_missing_rights() {
        var pairing = await StartAsync(PairingKinds.Group);
        _host.PairingApi.Chats[_supergroupId] = new TelegramPairingChat(_supergroupId, TelegramChatTypes.Supergroup, "Equipo", true, null);

        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _supergroupId, TelegramChatTypes.Supergroup));

        var status = (await _host.Pairing.StatusAsync(pairing.Id))!;
        status.State.Should().Be(PairingStates.NeedsRights);
        status.Group!.IsAdmin.Should().BeFalse();
        status.Group.MissingRights.Should().Equal(TelegramAdminRights.ManageTopics, TelegramAdminRights.DeleteMessages);
        status.Group.Saved.Should().BeFalse();
        _host.ConfigWriter.ForumGroups.Should().BeEmpty();
        status.Message.Should().Contain("«Gestionar temas» y «Eliminar mensajes»");
        _host.PairingApi.Sent.Single().Text.Should().Contain("hazme administrador");

        _host.PairingApi.Rights[_supergroupId] = new TelegramPairingRights("administrator", true, true);
        await _host.Pairing.HandleAsync(new TelegramBotMembershipChanged(_supergroupId, TelegramChatTypes.Supergroup, "Equipo", "administrator"));

        var done = (await _host.Pairing.StatusAsync(pairing.Id))!;
        done.State.Should().Be(PairingStates.Done);
        done.Group!.MissingRights.Should().BeEmpty();
        _host.ConfigWriter.ForumGroups.Should().Equal(_supergroupId);
    }

    [Fact]
    public async Task Skipping_a_forum_where_the_bot_cannot_manage_topics_leaves_the_config_untouched() {
        var pairing = await StartAsync(PairingKinds.Group);
        _host.PairingApi.Chats[_supergroupId] = new TelegramPairingChat(_supergroupId, TelegramChatTypes.Supergroup, "Equipo", true, null);
        _host.PairingApi.Rights[_supergroupId] = new TelegramPairingRights("administrator", false, true);
        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _supergroupId, TelegramChatTypes.Supergroup));

        var cancelled = (await _host.Pairing.CancelAsync(pairing.Id))!;

        cancelled.State.Should().Be(PairingStates.Cancelled);
        cancelled.RestartRequired.Should().BeFalse();
        _host.ConfigWriter.ForumGroups.Should().BeEmpty();
    }

    [Fact]
    public async Task The_migration_message_moves_the_pairing_to_the_new_supergroup() {
        var pairing = await StartAsync(PairingKinds.Group);
        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _basicGroupId));
        _host.PairingApi.Chats[_supergroupId] = new TelegramPairingChat(_supergroupId, TelegramChatTypes.Supergroup, "Equipo", true, null);
        _host.PairingApi.Rights[_supergroupId] = new TelegramPairingRights("creator", true, true);

        (await _host.Pairing.HandleAsync(new TelegramChatMigrated(_basicGroupId, _supergroupId))).Should().BeFalse();

        var status = (await _host.Pairing.StatusAsync(pairing.Id))!;
        status.State.Should().Be(PairingStates.Done);
        status.Group!.ChatId.Should().Be("-1004001");
    }

    [Fact]
    public async Task Removing_the_bot_from_the_group_ends_the_pairing_with_an_error() {
        var pairing = await StartAsync(PairingKinds.Group);
        await _host.Pairing.HandleAsync(GroupStart(CodeOf(pairing), _basicGroupId));

        await _host.Pairing.HandleAsync(new TelegramBotMembershipChanged(_basicGroupId, TelegramChatTypes.Group, "Equipo", "kicked"));

        var status = (await _host.Pairing.StatusAsync(pairing.Id))!;
        status.State.Should().Be(PairingStates.Error);
        status.Message.Should().Contain("Sacaron al bot");
    }

    [Fact]
    public async Task A_config_that_cannot_be_saved_ends_the_owner_pairing_with_an_error() {
        var pairing = await StartAsync(PairingKinds.Owner);
        _host.ConfigWriter.Failure = new IOException("disco lleno");

        await _host.Pairing.HandleAsync(PrivateStart(CodeOf(pairing)));

        var status = (await _host.Pairing.StatusAsync(pairing.Id))!;
        status.State.Should().Be(PairingStates.Error);
        status.Message.Should().Contain("disco lleno");
        status.RestartRequired.Should().BeFalse();
        _host.PairingApi.Sent.Single().Text.Should().Be(PairingText.OwnerSaveFailedReply);
    }

    private async Task<PairingInfo> StartAsync(string kind) {
        var started = await _host.Pairing.StartAsync(kind);
        return started.Pairing!;
    }

    private static string CodeOf(PairingInfo pairing) {
        var link = pairing.Link!;
        var query = link[(link.IndexOf('=') + 1)..];
        var end = query.IndexOf('&');
        return end < 0 ? query : query[..end];
    }

    private static TelegramStartCommand PrivateStart(string payload, long userId = _ownerUserId) {
        return new TelegramStartCommand(userId, TelegramChatTypes.Private, null, userId, "Ana", "Pérez", "ana", payload);
    }

    private static TelegramStartCommand GroupStart(string payload, long chatId, string chatType = TelegramChatTypes.Group) {
        return new TelegramStartCommand(chatId, chatType, "Equipo", _ownerUserId, "Ana", "Pérez", "ana", payload);
    }
}

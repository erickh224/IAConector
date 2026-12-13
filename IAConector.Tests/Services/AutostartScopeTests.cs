using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AutostartScopeTests {

    private static readonly AutostartStatus _installed = new(true, false, false);

    [Fact]
    public void Stop_and_restart_of_the_default_bot_go_through_the_installed_autostart() {
        BotServiceControl.ManagedByAutostart(_installed, SingleInstanceLock.ResolvePath(null)).Should().BeTrue();
    }

    [Fact]
    public void A_bot_with_its_own_data_folder_is_never_handled_through_the_autostart_of_the_default_bot() {
        var sandboxLock = Path.Combine(Path.GetTempPath(), "iaconector-prueba", "iaconector.lock");

        BotServiceControl.ManagedByAutostart(_installed, sandboxLock).Should().BeFalse();
    }

    [Fact]
    public void Without_autostart_installed_nothing_is_managed_by_it() {
        BotServiceControl.ManagedByAutostart(AutostartStatus.NotInstalled, SingleInstanceLock.ResolvePath(null)).Should().BeFalse();
    }
}
using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.LocalAdmin;

namespace IAConector.Tests.Modules.LocalAdmin;

public sealed class LocalAdminTextTests {

    private static readonly AccessPersonInfo _ana = new(Guid.NewGuid(), "Ana", "anap", "Telegram", "5005", "reader", "active", null, false);

    [Fact]
    public void Status_parts_read_the_same_in_every_front_end() {
        LocalAdminText.Herdr(new HerdrStatusInfo(true, true, 1, null)).Should().Be("responde, 1 sesión");
        LocalAdminText.Herdr(new HerdrStatusInfo(true, false, null, "sin socket")).Should().Be("no responde (sin socket)");
        LocalAdminText.Controller(new ControllerStatusInfo(true, "Hermes", ControllerStates.Open)).Should().Be("«Hermes» abierto");
        LocalAdminText.Telegram(new TelegramStatusInfo(TelegramModes.Disabled, null, null)).Should().Be("apagado");
        LocalAdminText.Duration(TimeSpan.FromMinutes(75)).Should().Be("1 h 15 min");
    }

    [Fact]
    public void Change_messages_name_the_person_and_the_result() {
        LocalAdminText.ChangeDone(LocalControlOperations.AccessApprove, _ana).Should().Be("Listo: Ana (@anap) ahora es lector.");
        LocalAdminText.ChangeDone(LocalControlOperations.AccessUnblock, _ana with { Role = null, State = "pending" })
            .Should().Be("Listo: Ana (@anap) quedó desbloqueado y su solicitud vuelve a estar pendiente.");
        LocalAdminText.StateName("blocked").Should().Be("bloqueado");
    }
}

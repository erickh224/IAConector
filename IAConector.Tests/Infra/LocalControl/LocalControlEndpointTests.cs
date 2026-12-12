using AwesomeAssertions;
using IAConector.Infra.LocalControl;

namespace IAConector.Tests.Infra.LocalControl;

public class LocalControlEndpointTests {

    private static readonly string _root = Path.Combine(Path.GetTempPath(), "iaconector-tests");

    [Fact]
    public void Each_data_folder_gets_its_own_pipe_so_tests_never_reach_the_running_bot() {
        var first = LocalControlEndpoint.Resolve(Path.Combine(_root, "uno"), null, namedPipe: true);
        var again = LocalControlEndpoint.Resolve(Path.Combine(_root, "uno") + Path.DirectorySeparatorChar, null, namedPipe: true);
        var other = LocalControlEndpoint.Resolve(Path.Combine(_root, "dos"), null, namedPipe: true);

        first.Name.Should().StartWith(LocalControlEndpoint.PipePrefix).And.HaveLength(LocalControlEndpoint.PipePrefix.Length + 16);
        again.Should().Be(first);
        other.Name.Should().NotBe(first.Name);
        first.UsesNamedPipe.Should().BeTrue();
        first.Address.Should().Be($@"\\.\pipe\{first.Name}");
    }

    [Fact]
    public void Windows_folder_names_differing_only_in_case_share_the_pipe() {
        LocalControlEndpoint.Resolve(Path.Combine(_root, "Datos"), null, namedPipe: true)
            .Should().Be(LocalControlEndpoint.Resolve(Path.Combine(_root, "datos"), null, namedPipe: true));
    }

    [Fact]
    public void On_Unix_the_socket_lives_in_a_private_folder_inside_the_data_folder() {
        var endpoint = LocalControlEndpoint.Resolve(Path.Combine(_root, "uno"), null, namedPipe: false);

        endpoint.SocketPath.Should().Be(Path.Combine(_root, "uno", "control", "admin.sock"));
        endpoint.Address.Should().Be(endpoint.SocketPath);
    }

    [Fact]
    public void A_configured_name_replaces_the_derived_one() {
        LocalControlEndpoint.Resolve(_root, "iaconector-prueba", namedPipe: true).Name.Should().Be("iaconector-prueba");
        LocalControlEndpoint.Resolve(_root, "prueba", namedPipe: false).SocketPath.Should().EndWith(Path.Combine("control", "prueba.sock"));
    }

    [Theory]
    [InlineData("../fuera")]
    [InlineData(@"a\b")]
    [InlineData("con espacio")]
    public void A_configured_name_cannot_escape_or_contain_odd_characters(string name) {
        var act = () => LocalControlEndpoint.Resolve(_root, name, namedPipe: false);

        act.Should().Throw<ArgumentException>();
    }
}

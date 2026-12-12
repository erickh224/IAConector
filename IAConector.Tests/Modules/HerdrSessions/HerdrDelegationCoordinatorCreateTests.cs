using AwesomeAssertions;
using IAConector.Tests.Modules.SessionMedia;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>La tool de crear sesión sigue las reglas de /nuevo: sin workspace configurado elige uno y la carpeta se compara ya resuelta.</summary>
public partial class HerdrDelegationCoordinatorTests {

    private string CreatableRoot() {
        var root = Path.Combine(Path.GetTempPath(), $"iac-create-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "repo"));
        _options.AllowedRootPath = root;
        _options.AllowCreateSessions = true;
        _options.CreateSessionsWorkspaceId = string.Empty;
        return root;
    }

    [Fact]
    public async Task The_create_tool_works_without_a_configured_workspace_like_nuevo() {
        var root = CreatableRoot();
        _herdrClientMock.Setup(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("w1:p9");
        try {
            var sut = CreateSut();

            sut.DescribeCreate("nueva", "repo", null).Should().Contain("el workspace de la sesión enfocada");
            var created = await sut.CreateSessionAsync("nueva", "repo", null, _requester);

            created.PaneId.Should().Be("w1:p9");
            _herdrClientMock.Verify(x => x.CreateTabAsync("w1", Path.Combine(root, "repo"), "nueva", It.IsAny<CancellationToken>()), Times.Once);
        } finally {
            DeleteQuietly(root);
        }
    }

    [Fact]
    public void The_create_tool_refuses_a_link_inside_the_root_that_points_outside() {
        var root = CreatableRoot();
        var outside = Path.Combine(Path.GetTempPath(), $"iac-outside-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outside);
        try {
            if(!DirectoryLinks.TryCreate(Path.Combine(root, "atajo"), outside)) {
                return;
            }

            var act = () => CreateSut().DescribeCreate("nueva", "atajo", null);

            act.Should().Throw<InvalidOperationException>().WithMessage("*fuera de la permitida*");
        } finally {
            DeleteQuietly(root, outside);
        }
    }

    private static void DeleteQuietly(params string[] folders) {
        try {
            foreach(var folder in folders) {
                foreach(var link in Directory.GetDirectories(folder).Where(d => new DirectoryInfo(d).LinkTarget != null)) {
                    Directory.Delete(link);
                }

                Directory.Delete(folder, recursive: true);
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }
}

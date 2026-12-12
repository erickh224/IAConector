using AwesomeAssertions;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.SessionMedia;

namespace IAConector.Tests.Modules.SessionMedia;

public sealed class ReferencedFileFinderTests : IDisposable {

    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly byte[] _jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0];
    private static readonly byte[] _pdf = "%PDF-1.7\n"u8.ToArray();

    private readonly string _workspace = Path.Combine(Path.GetTempPath(), "iaconector-media-tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _session;
    private readonly string _outside;

    public ReferencedFileFinderTests() {
        _root = Directory.CreateDirectory(Path.Combine(_workspace, "source")).FullName;
        _session = Directory.CreateDirectory(Path.Combine(_root, "repo")).FullName;
        _outside = Directory.CreateDirectory(Path.Combine(_workspace, "secret")).FullName;
    }

    public void Dispose() {
        try {
            foreach(var link in Directory.GetDirectories(_session).Where(d => new DirectoryInfo(d).LinkTarget != null)) {
                Directory.Delete(link);
            }

            Directory.Delete(_workspace, recursive: true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Fact]
    public void Markdown_image_relative_to_the_session_is_found_as_a_photo() {
        var image = Create(_session, @"docs\grafico.png", _png);

        var files = Find("Listo, quedó así:\n\n![gráfico](docs/grafico.png)");

        var file = files.Should().ContainSingle().Subject;
        file.Path.Should().Be(image);
        file.Kind.Should().Be(OutboundChatFileKind.Photo);
        file.MimeType.Should().Be("image/png");
    }

    [Fact]
    public void Bare_absolute_and_relative_paths_are_found_in_the_order_they_appear() {
        var report = Create(_session, @"out\informe.pdf", _pdf);
        var shot = Create(_root, @"otro\captura.jpg", _jpeg);

        var files = Find($"El informe está en out/informe.pdf y la captura en {shot}.");

        files.Select(f => f.Path).Should().Equal(report, shot);
        files[0].Kind.Should().Be(OutboundChatFileKind.Document);
    }

    [Fact]
    public void Quoted_absolute_path_with_spaces_is_found() {
        var image = Create(_session, @"mis capturas\final 1.png", _png);

        Find($"Mira `{image}`").Should().ContainSingle().Which.Path.Should().Be(image);
    }

    [Fact]
    public void File_uri_and_git_bash_paths_are_understood() {
        var image = Create(_session, "a.png", _png);
        var gitBash = "/" + char.ToLowerInvariant(image[0]) + image[2..].Replace('\\', '/');

        Find($"[ver](file:///{image.Replace('\\', '/')})").Should().ContainSingle();
        Find($"![x]({gitBash})").Should().ContainSingle();
    }

    [Fact]
    public void Bare_absolute_path_with_spaces_is_found() {
        var image = Create(_root, @"repos personal\app\docs\shot.png", _png);

        Find($"Guardé la captura en {image}, revísala.").Should().ContainSingle().Which.Path.Should().Be(image);
    }

    [Fact]
    public void Markdown_link_with_an_encoded_path_is_found() {
        var image = Create(_session, @"docs\my shot.png", _png);

        Find("![x](docs/my%20shot.png)").Should().ContainSingle().Which.Path.Should().Be(image);
    }

    [Theory]
    [InlineData(@"\\attacker.example\s\d.png")]
    [InlineData(@"\\attacker.example@SSL\s\d.png")]
    [InlineData("//attacker.example/s/d.png")]
    [InlineData("file://attacker.example/s/d.png")]
    [InlineData(@"\\?\UNC\attacker.example\s\d.png")]
    [InlineData(@"\\.\pipe\d.png")]
    public void Network_and_device_paths_are_rejected_before_touching_the_disk(string path) {
        ReferencedFileFinder.Resolve(path, _session).Should().BeNull();
        Find($"![d]({path}) y `{path}`").Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"\\attacker.example\s\d.png")]
    [InlineData(@"\\attacker.example@SSL\s\d.png")]
    [InlineData("//attacker.example/s/d.png")]
    [InlineData(@"\\?\UNC\attacker.example\s\d.png")]
    [InlineData(@"\\.\pipe\d.png")]
    public void Real_path_of_a_network_or_device_path_is_never_looked_up(string path) {
        SessionFilePaths.ResolveReal(path).Should().BeNull();
    }

    [Fact]
    public void Files_outside_the_allowed_folder_and_the_session_are_never_sent() {
        var secret = Create(_outside, "llave.png", _png);

        Find($"Revisa {secret} y ../../secret/llave.png").Should().BeEmpty();
    }

    [Fact]
    public void Link_inside_the_session_that_points_outside_is_not_followed() {
        Create(_outside, "llave.png", _png);
        if(!DirectoryLinks.TryCreate(Path.Combine(_session, "atajo"), _outside)) {
            return;
        }

        Find("![x](atajo/llave.png)").Should().BeEmpty();
    }

    [Fact]
    public void Link_inside_the_session_that_points_inside_the_allowed_folder_is_followed() {
        var image = Create(_root, @"compartido\grafico.png", _png);
        if(!DirectoryLinks.TryCreate(Path.Combine(_session, "atajo"), Path.GetDirectoryName(image)!)) {
            return;
        }

        Find("![x](atajo/grafico.png)").Should().ContainSingle().Which.Path.Should().Be(image);
    }

    [Fact]
    public void Link_that_points_to_a_network_share_is_not_followed() {
        var link = Path.Combine(_session, "red");
        try {
            Directory.CreateSymbolicLink(link, @"\\attacker.invalid\s");
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return;
        }

        SessionFilePaths.ResolveReal(Path.Combine(link, "d.png")).Should().BeNull();
        Find("![d](red/d.png)").Should().BeEmpty();
    }

    [Fact]
    public void Urls_missing_files_and_other_extensions_are_ignored() {
        Create(_session, "notas.txt", "hola"u8.ToArray());

        Find("![x](https://example.com/a.png) docs/no-existe.png notas.txt").Should().BeEmpty();
    }

    [Fact]
    public void A_file_renamed_to_an_image_extension_is_not_sent() {
        Create(_session, "credenciales.png", "usuario=admin"u8.ToArray());

        Find("credenciales.png").Should().BeEmpty();
    }

    [Fact]
    public void File_over_10_MB_is_skipped() {
        var big = new byte[ReferencedFileFinder.MaxFileBytes + 1];
        _png.CopyTo(big, 0);
        Create(_session, "grande.png", big);

        Find("grande.png").Should().BeEmpty();
    }

    [Fact]
    public void Same_file_twice_goes_once_and_never_more_than_five() {
        var names = Enumerable.Range(1, 7).Select(i => $"f{i}.png").ToList();
        foreach(var name in names) {
            Create(_session, name, _png);
        }

        Find("f1.png " + string.Join(" ", names)).Select(f => Path.GetFileName(f.Path)).Should().Equal("f1.png", "f2.png", "f3.png", "f4.png", "f5.png");
    }

    [Fact]
    public void Bare_git_bash_path_is_found_on_windows() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var image = Create(_session, @"capturas\a.png", _png);
        var gitBash = "/" + char.ToLowerInvariant(image[0]) + image[2..].Replace('\\', '/');

        Find($"Quedó en {gitBash}, revísala.").Should().ContainSingle().Which.Path.Should().BeEquivalentTo(image);
    }

    [Fact]
    public void Bare_unix_absolute_path_with_spaces_and_a_colon_is_found_outside_windows() {
        if(OperatingSystem.IsWindows()) {
            return;
        }

        var image = Create(_root, "repos personal/a:b.png", _png);

        Find($"Guardé la captura en {image}, revísala.").Should().ContainSingle().Which.Path.Should().Be(image);
    }

    [Fact]
    public void Slash_inside_a_word_or_a_url_is_not_an_absolute_path() {
        Create(_session, "a.png", _png);

        Find("Usa y/o a.png").Select(f => Path.GetFileName(f.Path)).Should().Equal("a.png");
        Find("https://example.com/a.png").Should().BeEmpty();
    }

    [Fact]
    public void Relative_paths_need_a_session_folder() {
        Create(_session, "a.png", _png);

        ReferencedFileFinder.Find("a.png", null, _root).Should().BeEmpty();
    }

    private IReadOnlyList<ReferencedFile> Find(string answer) {
        return ReferencedFileFinder.Find(answer, _session, _root);
    }

    private static string Create(string folder, string relative, byte[] content) {
        var path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }
}

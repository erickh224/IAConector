using FluentAssertions;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.SessionMedia;

namespace IAConector.Tests.Modules.SessionMedia;

public sealed class ReferencedFileFinderTests : IDisposable {

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0];
    private static readonly byte[] Pdf = "%PDF-1.7\n"u8.ToArray();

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
        var image = Create(_session, @"docs\grafico.png", Png);

        var files = Find("Listo, quedó así:\n\n![gráfico](docs/grafico.png)");

        var file = files.Should().ContainSingle().Subject;
        file.Path.Should().Be(image);
        file.Kind.Should().Be(OutboundChatFileKind.Photo);
        file.MimeType.Should().Be("image/png");
    }

    [Fact]
    public void Bare_absolute_and_relative_paths_are_found_in_the_order_they_appear() {
        var report = Create(_session, @"out\informe.pdf", Pdf);
        var shot = Create(_root, @"otro\captura.jpg", Jpeg);

        var files = Find($"El informe está en out/informe.pdf y la captura en {shot}.");

        files.Select(f => f.Path).Should().Equal(report, shot);
        files[0].Kind.Should().Be(OutboundChatFileKind.Document);
    }

    [Fact]
    public void Quoted_absolute_path_with_spaces_is_found() {
        var image = Create(_session, @"mis capturas\final 1.png", Png);

        Find($"Mira `{image}`").Should().ContainSingle().Which.Path.Should().Be(image);
    }

    [Fact]
    public void File_uri_and_git_bash_paths_are_understood() {
        var image = Create(_session, "a.png", Png);
        var gitBash = "/" + char.ToLowerInvariant(image[0]) + image[2..].Replace('\\', '/');

        Find($"[ver](file:///{image.Replace('\\', '/')})").Should().ContainSingle();
        Find($"![x]({gitBash})").Should().ContainSingle();
    }

    [Fact]
    public void Files_outside_the_allowed_folder_and_the_session_are_never_sent() {
        var secret = Create(_outside, "llave.png", Png);

        Find($"Revisa {secret} y ../../secret/llave.png").Should().BeEmpty();
    }

    [Fact]
    public void Link_inside_the_session_that_points_outside_is_not_followed() {
        Create(_outside, "llave.png", Png);
        if(!DirectoryLinks.TryCreate(Path.Combine(_session, "atajo"), _outside)) {
            return;
        }

        Find("![x](atajo/llave.png)").Should().BeEmpty();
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
        Png.CopyTo(big, 0);
        Create(_session, "grande.png", big);

        Find("grande.png").Should().BeEmpty();
    }

    [Fact]
    public void Same_file_twice_goes_once_and_never_more_than_five() {
        var names = Enumerable.Range(1, 7).Select(i => $"f{i}.png").ToList();
        foreach(var name in names) {
            Create(_session, name, Png);
        }

        Find("f1.png " + string.Join(" ", names)).Select(f => Path.GetFileName(f.Path)).Should().Equal("f1.png", "f2.png", "f3.png", "f4.png", "f5.png");
    }

    [Fact]
    public void Relative_paths_need_a_session_folder() {
        Create(_session, "a.png", Png);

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

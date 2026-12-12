using AwesomeAssertions;
using IAConector.Abstractions.Sandbox;

namespace IAConector.Tests.Services;

public sealed class PathComparisonTests {

    private static readonly string _root = Path.Combine(Path.GetTempPath(), "iaconector-root", "Repos");

    [Fact]
    public void Only_linux_compares_paths_with_case() {
        PathComparison.IsCaseSensitive.Should().Be(OperatingSystem.IsLinux());
    }

    [Fact]
    public void A_path_inside_the_root_or_the_root_itself_is_under_it() {
        PathComparison.IsSameOrUnder(Path.Combine(_root, "app", "a.txt"), _root).Should().BeTrue();
        PathComparison.IsSameOrUnder(_root + Path.DirectorySeparatorChar, _root).Should().BeTrue();
    }

    [Fact]
    public void A_sibling_that_only_shares_the_text_prefix_is_not_under_the_root() {
        PathComparison.IsSameOrUnder(_root + "-copia", _root).Should().BeFalse();
    }

    [Fact]
    public void Case_sensitive_comparison_rejects_a_folder_that_differs_only_in_case() {
        var otherCase = Path.Combine(Path.GetTempPath(), "iaconector-root", "repos", "app");

        PathComparison.IsSameOrUnder(otherCase, _root, StringComparison.Ordinal).Should().BeFalse();
        PathComparison.IsSameOrUnder(otherCase, _root, StringComparison.OrdinalIgnoreCase).Should().BeTrue();
    }

    [Fact]
    public void Everything_is_under_a_filesystem_root() {
        var fileSystemRoot = Path.GetPathRoot(_root)!;

        PathComparison.IsSameOrUnder(_root, fileSystemRoot).Should().BeTrue();
    }

    [Fact]
    public void Same_path_ignores_a_trailing_separator() {
        PathComparison.AreSame(_root + Path.DirectorySeparatorChar, _root).Should().BeTrue();
    }
}

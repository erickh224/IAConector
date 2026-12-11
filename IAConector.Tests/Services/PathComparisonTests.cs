using FluentAssertions;
using IAConector.Abstractions.Sandbox;

namespace IAConector.Tests.Services;

public sealed class PathComparisonTests {

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "iaconector-root", "Repos");

    [Fact]
    public void Only_linux_compares_paths_with_case() {
        PathComparison.IsCaseSensitive.Should().Be(OperatingSystem.IsLinux());
    }

    [Fact]
    public void A_path_inside_the_root_or_the_root_itself_is_under_it() {
        PathComparison.IsSameOrUnder(Path.Combine(Root, "app", "a.txt"), Root).Should().BeTrue();
        PathComparison.IsSameOrUnder(Root + Path.DirectorySeparatorChar, Root).Should().BeTrue();
    }

    [Fact]
    public void A_sibling_that_only_shares_the_text_prefix_is_not_under_the_root() {
        PathComparison.IsSameOrUnder(Root + "-copia", Root).Should().BeFalse();
    }

    [Fact]
    public void Case_sensitive_comparison_rejects_a_folder_that_differs_only_in_case() {
        var otherCase = Path.Combine(Path.GetTempPath(), "iaconector-root", "repos", "app");

        PathComparison.IsSameOrUnder(otherCase, Root, StringComparison.Ordinal).Should().BeFalse();
        PathComparison.IsSameOrUnder(otherCase, Root, StringComparison.OrdinalIgnoreCase).Should().BeTrue();
    }

    [Fact]
    public void Everything_is_under_a_filesystem_root() {
        var fileSystemRoot = Path.GetPathRoot(Root)!;

        PathComparison.IsSameOrUnder(Root, fileSystemRoot).Should().BeTrue();
    }

    [Fact]
    public void Same_path_ignores_a_trailing_separator() {
        PathComparison.AreSame(Root + Path.DirectorySeparatorChar, Root).Should().BeTrue();
    }
}

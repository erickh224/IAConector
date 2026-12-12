using System.Globalization;
using System.Xml.Linq;
using AwesomeAssertions;

namespace IAConector.Tests.Desktop;

public sealed class TokenContrastTests {

    private const double _textMinimum = 4.5;
    private const double _uiMinimum = 3.0;

    private static readonly XNamespace _xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static TheoryData<string, string, string> TextPairs => Pairs(
        ("TextPrimary", "Surface"), ("TextPrimary", "Canvas"), ("TextPrimary", "SurfaceAlt"), ("TextPrimary", "SurfaceHover"),
        ("TextSecondary", "Surface"), ("TextSecondary", "Canvas"), ("TextSecondary", "SurfaceAlt"), ("TextSecondary", "SurfaceHover"),
        ("TextTertiary", "Surface"), ("TextTertiary", "Canvas"), ("TextTertiary", "SurfaceAlt"), ("TextTertiary", "SurfaceHover"),
        ("OnAccent", "Accent"), ("OnAccent", "AccentHover"), ("OnAccent", "AccentPressed"),
        ("AccentText", "Surface"), ("AccentText", "Canvas"), ("AccentSubtleText", "AccentSubtle"), ("TextSecondary", "AccentSubtle"),
        ("Success", "SuccessBg"), ("Success", "Surface"), ("Warning", "WarningBg"), ("Warning", "Surface"),
        ("Danger", "DangerBg"), ("Danger", "Surface"), ("OnDanger", "Danger"), ("OnDanger", "DangerHover"),
        ("TextPrimary", "SuccessBg"), ("TextPrimary", "WarningBg"), ("TextPrimary", "DangerBg"), ("TextPrimary", "AccentSubtle"),
        ("QrInk", "QrPaper"));

    public static TheoryData<string, string, string> UiPairs => Pairs(
        ("BorderStrong", "Surface"), ("BorderStrong", "Canvas"), ("BorderStrong", "SurfaceAlt"),
        ("Accent", "Surface"), ("Accent", "Canvas"), ("Accent", "SurfaceAlt"), ("Accent", "AccentSubtle"),
        ("Success", "Surface"), ("Warning", "Surface"), ("Danger", "Surface"));

    [Theory]
    [MemberData(nameof(TextPairs))]
    public void Text_tokens_reach_4_5_to_1_on_their_surfaces(string theme, string foreground, string background) {
        Ratio(theme, foreground, background).Should().BeGreaterThanOrEqualTo(_textMinimum, $"{foreground} on {background} in {theme} is body text");
    }

    [Theory]
    [MemberData(nameof(UiPairs))]
    public void Interface_tokens_reach_3_to_1_on_their_surfaces(string theme, string foreground, string background) {
        Ratio(theme, foreground, background).Should().BeGreaterThanOrEqualTo(_uiMinimum, $"{foreground} on {background} in {theme} marks a control or a state");
    }

    [Fact]
    public void Both_themes_define_the_same_tokens() {
        var tokens = Tokens();

        tokens["Light"].Keys.Should().BeEquivalentTo(tokens["Dark"].Keys);
        tokens["Light"].Should().ContainKeys("Canvas", "Surface", "TextPrimary", "Accent", "QrInk", "QrPaper");
    }

    [Fact]
    public void The_qr_is_always_dark_ink_on_white_paper() {
        var tokens = Tokens();

        foreach(var theme in tokens.Values) {
            theme["QrPaper"].Should().Be("#FFFFFF");
            theme["QrInk"].Should().Be("#14161B");
        }
    }

    public static double ContrastRatio(string first, string second) {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Ratio(string theme, string foreground, string background) {
        var palette = Tokens()[theme];
        return ContrastRatio(palette[foreground], palette[background]);
    }

    private static TheoryData<string, string, string> Pairs(params (string Foreground, string Background)[] pairs) {
        var data = new TheoryData<string, string, string>();
        foreach(var theme in new[] { "Light", "Dark" }) {
            foreach(var (foreground, background) in pairs) {
                data.Add(theme, foreground, background);
            }
        }

        return data;
    }

    private static Dictionary<string, Dictionary<string, string>> Tokens() {
        var document = XDocument.Load(Path.Combine(RepositoryRoot(), "IAConector.Desktop", "Theme", "Tokens.axaml"));
        return document.Descendants()
            .Where(element => element.Name.LocalName == "ResourceDictionary" && element.Attribute(_xaml + "Key") is { Value: "Light" or "Dark" })
            .ToDictionary(
                element => element.Attribute(_xaml + "Key")!.Value,
                element => element.Elements()
                    .Where(brush => brush.Name.LocalName == "SolidColorBrush")
                    .ToDictionary(brush => brush.Attribute(_xaml + "Key")!.Value.Replace("Brush", string.Empty, StringComparison.Ordinal), brush => brush.Attribute("Color")!.Value));
    }

    private static double RelativeLuminance(string hex) {
        var rgb = hex.TrimStart('#');
        rgb = rgb[^6..];
        double Channel(int offset) {
            var value = int.Parse(rgb.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }

    private static string RepositoryRoot() {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while(directory is not null && !File.Exists(Path.Combine(directory.FullName, "IAConector.sln"))) {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("IAConector.sln not found above the test output folder.");
    }
}

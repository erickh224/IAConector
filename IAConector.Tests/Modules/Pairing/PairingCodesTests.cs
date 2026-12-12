using AwesomeAssertions;
using IAConector.Application.Modules.Pairing;

namespace IAConector.Tests.Modules.Pairing;

public sealed class PairingCodesTests {

    [Fact]
    public void Codes_fit_a_telegram_deep_link_and_never_repeat() {
        var codes = Enumerable.Range(0, 200).Select(_ => PairingCodes.NewCode()).ToList();

        codes.Should().OnlyHaveUniqueItems();
        codes.Should().AllSatisfy(code => {
            code.Length.Should().BeLessThanOrEqualTo(64);
            code.Should().MatchRegex("^[A-Za-z0-9_-]+$");
            PairingCodes.LooksLikeCode(code).Should().BeTrue();
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hola")]
    [InlineData("iacAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+A")]
    [InlineData("xyzAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Other_start_payloads_are_not_taken_for_codes(string? payload) {
        PairingCodes.LooksLikeCode(payload).Should().BeFalse();
    }

    [Fact]
    public void Only_the_same_code_matches_its_fingerprint() {
        var code = PairingCodes.NewCode();
        var fingerprint = PairingCodes.Fingerprint(code);

        PairingCodes.Matches(fingerprint, code).Should().BeTrue();
        PairingCodes.Matches(fingerprint, PairingCodes.NewCode()).Should().BeFalse();
    }
}

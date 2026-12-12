using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Modules.LocalAdmin;

namespace IAConector.Tests.Modules.LocalAdmin;

public class AdminPinFileTests : IDisposable {

    private const int _fastIterations = 1_000;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();

    public void Dispose() {
        if(Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string PinPath => AdminPinFile.PathIn(_directory);

    [Fact]
    public void The_default_uses_a_high_PBKDF2_SHA256_iteration_count() {
        AdminPinFile.DefaultIterations.Should().BeGreaterThanOrEqualTo(600_000);
        AdminPinFile.Algorithm.Should().Be("PBKDF2-SHA256");
    }

    [Theory]
    [InlineData("1234", true)]
    [InlineData("123456789012", true)]
    [InlineData("123", false)]
    [InlineData("1234567890123", false)]
    [InlineData("12a4", false)]
    [InlineData("١٢٣٤", false)]
    [InlineData(" 1234", false)]
    [InlineData(null, false)]
    public void A_PIN_has_four_to_twelve_ascii_digits(string? pin, bool valid) {
        AdminPinFile.IsValidPin(pin).Should().Be(valid);
    }

    [Fact]
    public void Only_a_salted_hash_is_stored_and_the_right_PIN_verifies() {
        var file = Create();

        var set = file.Set("482915");

        set.Kind.Should().Be(PinCheckKind.Ok);
        var text = File.ReadAllText(PinPath);
        text.Should().NotContain("482915");
        var json = JsonNode.Parse(text)!;
        json["algorithm"]!.GetValue<string>().Should().Be("PBKDF2-SHA256");
        json["iterations"]!.GetValue<int>().Should().Be(_fastIterations);
        Convert.FromBase64String(json["salt"]!.GetValue<string>()).Should().HaveCount(16);
        Convert.FromBase64String(json["hash"]!.GetValue<string>()).Should().HaveCount(32);
        file.Verify("482915").Should().Be(new PinCheck(PinCheckKind.Ok, set.Stamp));
        file.State().Should().Be(new AdminPinState(true, true, null, set.Stamp));
    }

    [Fact]
    public void The_same_PIN_gets_a_different_salt_each_time() {
        Create().Set("1234");
        var first = JsonNode.Parse(File.ReadAllText(PinPath))!["salt"]!.GetValue<string>();
        Create().Reset();
        Create().Set("1234");

        JsonNode.Parse(File.ReadAllText(PinPath))!["salt"]!.GetValue<string>().Should().NotBe(first);
    }

    [Fact]
    public void A_PIN_cannot_be_set_twice_or_with_a_bad_format() {
        var file = Create();

        file.Set("12").Kind.Should().Be(PinCheckKind.Invalid);
        File.Exists(PinPath).Should().BeFalse();
        file.Set("1234").Kind.Should().Be(PinCheckKind.Ok);
        file.Set("5678").Kind.Should().Be(PinCheckKind.AlreadySet);
        file.Verify("1234").Kind.Should().Be(PinCheckKind.Ok);
    }

    [Fact]
    public void Without_a_PIN_nothing_verifies() {
        Create().Verify("1234").Kind.Should().Be(PinCheckKind.NotSet);
        Create().State().Configured.Should().BeFalse();
    }

    [Fact]
    public void Five_wrong_PINs_lock_for_a_minute_and_the_next_lockout_doubles() {
        var file = Create();
        file.Set("1234");

        for(var attempt = 1; attempt < AdminPinFile.FailuresBeforeLockout; attempt++) {
            file.Verify("9999").Should().Be(new PinCheck(PinCheckKind.Wrong, AttemptsLeft: AdminPinFile.FailuresBeforeLockout - attempt));
        }

        var locked = file.Verify("9999");

        locked.Kind.Should().Be(PinCheckKind.Locked);
        locked.LockedUntil.Should().Be(_time.GetUtcNow() + TimeSpan.FromMinutes(1));
        file.Verify("1234").Kind.Should().Be(PinCheckKind.Locked, "while locked even the right PIN is not checked");

        _time.Advance(TimeSpan.FromMinutes(1));
        for(var attempt = 1; attempt < AdminPinFile.FailuresBeforeLockout; attempt++) {
            file.Verify("9999");
        }

        file.Verify("9999").LockedUntil.Should().Be(_time.GetUtcNow() + TimeSpan.FromMinutes(2));
    }

    [Fact]
    public void The_lockout_survives_a_restart() {
        Create().Set("1234");
        for(var attempt = 0; attempt < AdminPinFile.FailuresBeforeLockout; attempt++) {
            Create().Verify("0000");
        }

        var restarted = Create();

        restarted.Verify("1234").Kind.Should().Be(PinCheckKind.Locked);
        restarted.State().LockedUntil.Should().Be(_time.GetUtcNow() + TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Failed_attempts_are_counted_across_restarts() {
        Create().Set("1234");
        Create().Verify("0000");
        Create().Verify("0000");

        Create().Verify("0000").AttemptsLeft.Should().Be(2);
    }

    [Fact]
    public void A_correct_PIN_clears_the_failures_and_the_growing_lockout() {
        var file = Create();
        file.Set("1234");
        for(var attempt = 0; attempt < AdminPinFile.FailuresBeforeLockout; attempt++) {
            file.Verify("0000");
        }

        _time.Advance(TimeSpan.FromMinutes(1));
        file.Verify("1234").Kind.Should().Be(PinCheckKind.Ok);
        for(var attempt = 0; attempt < AdminPinFile.FailuresBeforeLockout; attempt++) {
            file.Verify("0000");
        }

        file.State().LockedUntil.Should().Be(_time.GetUtcNow() + TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void The_lockout_doubles_up_to_a_day() {
        AdminPinFile.LockoutAfter(0).Should().Be(TimeSpan.FromMinutes(1));
        AdminPinFile.LockoutAfter(1).Should().Be(TimeSpan.FromMinutes(2));
        AdminPinFile.LockoutAfter(5).Should().Be(TimeSpan.FromMinutes(32));
        AdminPinFile.LockoutAfter(30).Should().Be(TimeSpan.FromHours(24));
        AdminPinFile.LockoutAfter(int.MaxValue).Should().Be(TimeSpan.FromHours(24));
    }

    [Fact]
    public void Changing_the_PIN_needs_the_current_one_and_gives_a_new_stamp() {
        var file = Create();
        var first = file.Set("1234");

        file.Change("0000", "5678").Kind.Should().Be(PinCheckKind.Wrong);
        file.Change("1234", "56").Kind.Should().Be(PinCheckKind.Invalid);
        var changed = file.Change("1234", "5678");

        changed.Kind.Should().Be(PinCheckKind.Ok);
        changed.Stamp.Should().NotBe(first.Stamp);
        file.Verify("1234").Kind.Should().Be(PinCheckKind.Wrong);
        file.Verify("5678").Kind.Should().Be(PinCheckKind.Ok);
    }

    [Fact]
    public void Reset_removes_the_PIN_so_a_new_one_can_be_set() {
        var file = Create();
        file.Set("1234");

        file.Reset().Should().BeTrue();

        file.State().Configured.Should().BeFalse();
        file.Reset().Should().BeFalse();
        file.Set("4321").Kind.Should().Be(PinCheckKind.Ok);
    }

    [Fact]
    public void A_damaged_file_is_reported_and_never_accepts_a_PIN() {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PinPath, "{ not json");
        var file = Create();

        file.Verify("1234").Kind.Should().Be(PinCheckKind.Unreadable);
        file.State().Should().Be(new AdminPinState(true, false, null, null));
        file.Set("1234").Kind.Should().Be(PinCheckKind.AlreadySet);
    }

    [Fact]
    public void A_tampered_iteration_count_is_rejected() {
        Create().Set("1234");
        var json = JsonNode.Parse(File.ReadAllText(PinPath))!;
        json["iterations"] = int.MaxValue;
        File.WriteAllText(PinPath, json.ToJsonString());

        Create().Verify("1234").Kind.Should().Be(PinCheckKind.Unreadable);
    }

    [Fact]
    public void The_file_is_readable_only_by_its_owner() {
        Create().Set("1234");

        if(OperatingSystem.IsWindows()) {
            var security = new FileInfo(PinPath).GetAccessControl();
            security.AreAccessRulesProtected.Should().BeTrue();
            var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
            using var identity = WindowsIdentity.GetCurrent();
            rules.Should().ContainSingle().Which.IdentityReference.Should().Be(identity.User);
        } else {
            File.GetUnixFileMode(PinPath).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private AdminPinFile Create() {
        return new AdminPinFile(PinPath, _time, _fastIterations);
    }
}

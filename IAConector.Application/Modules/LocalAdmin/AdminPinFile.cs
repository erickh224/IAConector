using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using IAConector.Abstractions.LocalControl;

namespace IAConector.Application.Modules.LocalAdmin;

public enum PinCheckKind {
    Ok,
    NotSet,
    AlreadySet,
    Invalid,
    Wrong,
    Locked,
    Unreadable
}

public sealed record PinCheck(PinCheckKind Kind, string? Stamp = null, int AttemptsLeft = 0, DateTimeOffset? LockedUntil = null);

public sealed record AdminPinState(bool Configured, bool Readable, DateTimeOffset? LockedUntil, string? Stamp);

public sealed class AdminPinFile {

    public const string FileName = "admin-pin.json";

    public const string Algorithm = "PBKDF2-SHA256";

    public const int DefaultIterations = 600_000;

    public const int MaxIterations = 10_000_000;

    public const int MinPinLength = 4;

    public const int MaxPinLength = 12;

    public const int FailuresBeforeLockout = 5;

    public static readonly TimeSpan FirstLockout = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan MaxLockout = TimeSpan.FromHours(24);

    private const int _saltBytes = 16;
    private const int _hashBytes = 32;
    private const int _stampBytes = 16;
    private const int _maxLockoutDoublings = 20;
    private const UnixFileMode _ownerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode _ownerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly Lock _gate = new();
    private readonly TimeProvider _timeProvider;
    private readonly int _iterations;

    public AdminPinFile(string filePath, TimeProvider timeProvider) : this(filePath, timeProvider, DefaultIterations) {
    }

    internal AdminPinFile(string filePath, TimeProvider timeProvider, int iterations) {
        FilePath = Path.GetFullPath(filePath);
        _timeProvider = timeProvider;
        _iterations = iterations;
    }

    public string FilePath { get; }

    public static string PathIn(string dataDirectory) {
        return Path.Combine(dataDirectory, FileName);
    }

    public static bool IsValidPin(string? pin) {
        return pin is { Length: >= MinPinLength and <= MaxPinLength } && pin.All(char.IsAsciiDigit);
    }

    public static TimeSpan LockoutAfter(int previousLockouts) {
        var doublings = Math.Clamp(previousLockouts, 0, _maxLockoutDoublings);
        var lockout = FirstLockout * Math.Pow(2, doublings);
        return lockout < MaxLockout ? lockout : MaxLockout;
    }

    public AdminPinState State() {
        lock(_gate) {
            var record = Load(out var unreadable);
            if(unreadable) {
                return new AdminPinState(true, false, null, null);
            }

            if(record == null) {
                return new AdminPinState(false, true, null, null);
            }

            var lockedUntil = record.LockedUntil > _timeProvider.GetUtcNow() ? record.LockedUntil : null;
            return new AdminPinState(true, true, lockedUntil, record.Stamp);
        }
    }

    public PinCheck Set(string? pin) {
        lock(_gate) {
            if(File.Exists(FilePath)) {
                return new PinCheck(PinCheckKind.AlreadySet);
            }

            if(!IsValidPin(pin)) {
                return new PinCheck(PinCheckKind.Invalid);
            }

            var record = NewRecord(pin!);
            Save(record);
            return new PinCheck(PinCheckKind.Ok, record.Stamp);
        }
    }

    public PinCheck Verify(string? pin) {
        lock(_gate) {
            return VerifyLocked(pin);
        }
    }

    public PinCheck Change(string? currentPin, string? newPin) {
        lock(_gate) {
            if(!IsValidPin(newPin)) {
                var current = Load(out var unreadable);
                return unreadable ? new PinCheck(PinCheckKind.Unreadable)
                    : current == null ? new PinCheck(PinCheckKind.NotSet)
                    : new PinCheck(PinCheckKind.Invalid);
            }

            var check = VerifyLocked(currentPin);
            if(check.Kind != PinCheckKind.Ok) {
                return check;
            }

            var record = NewRecord(newPin!);
            Save(record);
            return new PinCheck(PinCheckKind.Ok, record.Stamp);
        }
    }

    public bool Reset() {
        lock(_gate) {
            var existed = File.Exists(FilePath);
            File.Delete(FilePath);
            File.Delete(TempPath());
            return existed;
        }
    }

    private PinCheck VerifyLocked(string? pin) {
        var record = Load(out var unreadable);
        if(unreadable) {
            return new PinCheck(PinCheckKind.Unreadable);
        }

        if(record == null) {
            return new PinCheck(PinCheckKind.NotSet);
        }

        var now = _timeProvider.GetUtcNow();
        if(record.LockedUntil is { } until && until > now) {
            return new PinCheck(PinCheckKind.Locked, LockedUntil: until);
        }

        if(!IsValidPin(pin)) {
            return new PinCheck(PinCheckKind.Invalid);
        }

        var expected = Convert.FromBase64String(record.Hash);
        var actual = Hash(pin!, Convert.FromBase64String(record.Salt), record.Iterations);
        if(CryptographicOperations.FixedTimeEquals(actual, expected)) {
            if(record.Failures != 0 || record.Lockouts != 0 || record.LockedUntil != null) {
                record.Failures = 0;
                record.Lockouts = 0;
                record.LockedUntil = null;
                Save(record);
            }

            return new PinCheck(PinCheckKind.Ok, record.Stamp);
        }

        record.Failures++;
        if(record.Failures < FailuresBeforeLockout) {
            Save(record);
            return new PinCheck(PinCheckKind.Wrong, AttemptsLeft: FailuresBeforeLockout - record.Failures);
        }

        record.LockedUntil = now + LockoutAfter(record.Lockouts);
        record.Lockouts++;
        record.Failures = 0;
        Save(record);
        return new PinCheck(PinCheckKind.Locked, LockedUntil: record.LockedUntil);
    }

    private AdminPinRecord NewRecord(string pin) {
        var salt = RandomNumberGenerator.GetBytes(_saltBytes);
        return new AdminPinRecord {
            Algorithm = Algorithm,
            Iterations = _iterations,
            Salt = Convert.ToBase64String(salt),
            Hash = Convert.ToBase64String(Hash(pin, salt, _iterations)),
            Stamp = Convert.ToHexString(RandomNumberGenerator.GetBytes(_stampBytes)).ToLowerInvariant(),
            CreatedAt = _timeProvider.GetUtcNow()
        };
    }

    private static byte[] Hash(string pin, byte[] salt, int iterations) {
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, iterations, HashAlgorithmName.SHA256, _hashBytes);
    }

    private AdminPinRecord? Load(out bool unreadable) {
        unreadable = false;
        byte[] content;
        try {
            content = File.ReadAllBytes(FilePath);
        } catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException) {
            return null;
        }

        try {
            var record = JsonSerializer.Deserialize<AdminPinRecord>(content, LocalControlProtocol.Json);
            if(record != null && IsWellFormed(record)) {
                return record;
            }
        } catch(Exception ex) when(ex is JsonException or FormatException) {
        }

        unreadable = true;
        return null;
    }

    private static bool IsWellFormed(AdminPinRecord record) {
        return record.Algorithm == Algorithm
            && record.Iterations is > 0 and <= MaxIterations
            && !string.IsNullOrEmpty(record.Stamp)
            && Convert.TryFromBase64String(record.Salt, new byte[_saltBytes], out var saltLength) && saltLength == _saltBytes
            && Convert.TryFromBase64String(record.Hash, new byte[_hashBytes], out var hashLength) && hashLength == _hashBytes;
    }

    private void Save(AdminPinRecord record) {
        PrepareDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = TempPath();
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if(!OperatingSystem.IsWindows()) {
            options.UnixCreateMode = _ownerOnlyFile;
        }

        using(var stream = new FileStream(temp, options)) {
            JsonSerializer.Serialize(stream, record, LocalControlProtocol.Json);
            stream.Flush(flushToDisk: true);
        }

        if(OperatingSystem.IsWindows()) {
            RestrictToCurrentUser(temp);
        } else {
            File.SetUnixFileMode(temp, _ownerOnlyFile);
        }

        File.Move(temp, FilePath, overwrite: true);
    }

    private string TempPath() {
        return FilePath + ".tmp";
    }

    private static void PrepareDirectory(string directory) {
        if(OperatingSystem.IsWindows()) {
            Directory.CreateDirectory(directory);
            return;
        }

        if(!Directory.Exists(directory)) {
            Directory.CreateDirectory(directory, _ownerOnlyDirectory);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void RestrictToCurrentUser(string path) {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(security);
    }

    private sealed class AdminPinRecord {
        public int Version { get; set; } = 1;

        public string Algorithm { get; set; } = string.Empty;

        public int Iterations { get; set; }

        public string Salt { get; set; } = string.Empty;

        public string Hash { get; set; } = string.Empty;

        public string Stamp { get; set; } = string.Empty;

        public DateTimeOffset CreatedAt { get; set; }

        public int Failures { get; set; }

        public int Lockouts { get; set; }

        public DateTimeOffset? LockedUntil { get; set; }
    }
}

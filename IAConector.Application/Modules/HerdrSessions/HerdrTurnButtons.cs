using System.Text;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed record HerdrTurnReference(string Action, Guid TranscriptId, long From, long To);

public static partial class HerdrTurnButtons {

    public const string Prefix = "ht:";
    public const string StepsAction = "p";
    public const string PdfAction = "f";
    public const int MaxCallbackBytes = 64;
    public const int LongAnswerChars = 2500;

    private const string _base36Digits = "0123456789abcdefghijklmnopqrstuvwxyz";
    private const int _encodedGuidChars = 22;

    internal static IReadOnlyList<ChatButton> For(ChatChannel channel, string? transcriptFile, ClaudeTranscriptTurn turn) {
        if(channel != ChatChannel.Telegram || transcriptFile == null || turn.End <= turn.Start
            || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(transcriptFile), "D", out var transcriptId)) {
            return [];
        }

        var buttons = new List<ChatButton>();
        if(turn.Steps > 0) {
            buttons.Add(new ChatButton("🔍 Pasos", Encode(new HerdrTurnReference(StepsAction, transcriptId, turn.Start, turn.End))));
        }

        if(WorthAPdf(turn.Answer)) {
            buttons.Add(new ChatButton("📄 PDF", Encode(new HerdrTurnReference(PdfAction, transcriptId, turn.Start, turn.End))));
        }

        return buttons;
    }

    public static bool WorthAPdf(string answer) {
        if(answer.Length >= LongAnswerChars || answer.Contains("```", StringComparison.Ordinal)) {
            return true;
        }

        try {
            return TableSeparator().IsMatch(answer);
        } catch(RegexMatchTimeoutException) {
            return false;
        }
    }

    internal static string Encode(HerdrTurnReference reference) {
        var id = Convert.ToBase64String(reference.TranscriptId.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{Prefix}{reference.Action}:{id}:{ToBase36(reference.From)}:{ToBase36(reference.To)}";
    }

    internal static HerdrTurnReference? Parse(string callbackData) {
        if(!callbackData.StartsWith(Prefix, StringComparison.Ordinal) || Encoding.UTF8.GetByteCount(callbackData) > MaxCallbackBytes) {
            return null;
        }

        var parts = callbackData[Prefix.Length..].Split(':');
        if(parts.Length != 4 || parts[0] is not (StepsAction or PdfAction) || parts[1].Length != _encodedGuidChars) {
            return null;
        }

        var bytes = new byte[16];
        var base64 = parts[1].Replace('-', '+').Replace('_', '/') + "==";
        if(!Convert.TryFromBase64String(base64, bytes, out var written) || written != bytes.Length) {
            return null;
        }

        if(!TryFromBase36(parts[2], out var from) || !TryFromBase36(parts[3], out var to) || to <= from) {
            return null;
        }

        return new HerdrTurnReference(parts[0], new Guid(bytes), from, to);
    }

    private static string ToBase36(long value) {
        if(value == 0) {
            return "0";
        }

        var digits = new StringBuilder();
        for(var rest = value; rest > 0; rest /= 36) {
            digits.Insert(0, _base36Digits[(int)(rest % 36)]);
        }

        return digits.ToString();
    }

    private static bool TryFromBase36(string text, out long value) {
        value = 0;
        if(text.Length is 0 or > 13) {
            return false;
        }

        foreach(var c in text) {
            var digit = _base36Digits.IndexOf(c, StringComparison.Ordinal);
            if(digit < 0 || value > (long.MaxValue - digit) / 36) {
                return false;
            }

            value = value * 36 + digit;
        }

        return true;
    }

    [GeneratedRegex(@"^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)+\|?\s*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TableSeparator();
}

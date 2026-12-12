using System.Globalization;

namespace IAConector.Infra.Telegram.Setup;

public sealed record TelegramTopic(long ThreadId, string Name);

public sealed record TelegramTopicChoice(long? ThreadId, string Name, string? Error = null) {
    public bool Found => Error == null;
}

public static class TelegramTopicResolver {

    public const string General = "general";
    private const string _separator = " · ";
    private const int _maxListed = 10;
    private static readonly CompareInfo _compare = CultureInfo.InvariantCulture.CompareInfo;
    private const CompareOptions _loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public static TelegramTopicChoice Resolve(string query, IReadOnlyList<TelegramTopic> topics) {
        var wanted = query.Trim();
        if(wanted.Length == 0) {
            return new TelegramTopicChoice(null, string.Empty, "Falta el tema: escribe su nombre o «general».");
        }

        if(Same(wanted, General)) {
            return new TelegramTopicChoice(null, "General");
        }

        var rules = new Func<TelegramTopic, bool>[] {
            t => Same(t.Name, wanted),
            t => Same(TabOf(t.Name), wanted),
            t => _compare.IndexOf(t.Name, wanted, _loose) >= 0
        };
        foreach(var rule in rules) {
            var matches = topics.Where(rule).ToList();
            if(matches.Count == 1) {
                return new TelegramTopicChoice(matches[0].ThreadId, matches[0].Name);
            }

            if(matches.Count > 1) {
                return new TelegramTopicChoice(null, wanted, $"«{wanted}» calza con varios temas: {List(matches)}. Escribe el nombre completo.");
            }
        }

        return new TelegramTopicChoice(null, wanted, topics.Count == 0
            ? $"No hay temas de sesiones abiertos que se llamen «{wanted}». Usa «general» o abre la sesión en herdr."
            : $"Ningún tema se llama «{wanted}». Los abiertos son: {List(topics)}.");
    }

    private static string TabOf(string name) {
        var separator = name.LastIndexOf(_separator, StringComparison.Ordinal);
        return separator < 0 ? name : name[(separator + _separator.Length)..];
    }

    private static bool Same(string a, string b) {
        return _compare.Compare(a.Trim(), b, _loose) == 0;
    }

    private static string List(IEnumerable<TelegramTopic> topics) {
        var names = topics.Select(t => $"«{t.Name}»").ToList();
        return names.Count <= _maxListed ? string.Join(", ", names) : $"{string.Join(", ", names.Take(_maxListed))} y {names.Count - _maxListed} más";
    }
}

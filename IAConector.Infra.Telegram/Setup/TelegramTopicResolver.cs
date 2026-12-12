using System.Globalization;

namespace IAConector.Infra.Telegram.Setup;

public sealed record TelegramTopic(long ThreadId, string Name);

/// <param name="ThreadId">null: el tema General del grupo.</param>
/// <param name="Error">Por qué no se eligió ninguno, con los temas que sí hay.</param>
public sealed record TelegramTopicChoice(long? ThreadId, string Name, string? Error = null) {
    public bool Found => Error == null;
}

/// <summary>
/// El tema al que escribe <c>iaconector notify</c>, por el nombre que tiene en el grupo («Generic · Soportes»):
/// «general» es el tema General; si no, el nombre exacto, luego solo la pestaña (lo que va después de « · ») y por
/// último una parte del nombre. Sin distinguir mayúsculas ni tildes. Si más de uno calza, no adivina.
/// </summary>
public static class TelegramTopicResolver {

    public const string General = "general";
    private const string Separator = " · ";
    private const int MaxListed = 10;
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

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
            t => Compare.IndexOf(t.Name, wanted, Loose) >= 0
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
        var separator = name.LastIndexOf(Separator, StringComparison.Ordinal);
        return separator < 0 ? name : name[(separator + Separator.Length)..];
    }

    private static bool Same(string a, string b) {
        return Compare.Compare(a.Trim(), b, Loose) == 0;
    }

    private static string List(IEnumerable<TelegramTopic> topics) {
        var names = topics.Select(t => $"«{t.Name}»").ToList();
        return names.Count <= MaxListed ? string.Join(", ", names) : $"{string.Join(", ", names.Take(MaxListed))} y {names.Count - MaxListed} más";
    }
}

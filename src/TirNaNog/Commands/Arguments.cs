namespace TirNaNog.Commands;

/// <summary>
/// Die Argumente eines Befehls, zerlegt in Schalter (<c>--all</c>), Werte (<c>--profile x</c>) und den Rest.
/// Nach <c>--</c> ist alles Rest, damit auch ein Text gesendet werden kann, der mit einem Strich beginnt.
/// </summary>
internal sealed class Arguments
{
    private readonly HashSet<string> _switches = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
    private readonly List<string> _rest = [];

    private Arguments()
    {
    }

    public IReadOnlyList<string> Rest => _rest;

    public bool Has(string name) => _switches.Contains(name);

    /// <summary>Der Wert einer Option; mehrfach genannt: der letzte.</summary>
    public string? Value(string name) => _values.GetValueOrDefault(name)?[^1];

    /// <summary>Alle Werte einer Option, die mehrfach stehen darf (<c>--only a --only b</c>).</summary>
    public IReadOnlyList<string> Values(string name) => _values.GetValueOrDefault(name) ?? [];

    /// <summary>Zerlegt die Argumente; bei einem Fehler ist das Ergebnis null und <paramref name="problem"/> sagt, warum.</summary>
    public static Arguments? Parse(
        IReadOnlyList<string> args, IReadOnlyList<string> switches, IReadOnlyList<string> values, out string? problem)
    {
        var parsed = new Arguments();
        problem = null;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--")
            {
                parsed._rest.AddRange(args.Skip(i + 1));
                break;
            }

            if (switches.Contains(arg))
            {
                parsed._switches.Add(arg);
            }
            else if (values.Contains(arg))
            {
                if (i + 1 >= args.Count)
                {
                    problem = $"{arg} braucht einen Wert";
                    return null;
                }

                if (!parsed._values.TryGetValue(arg, out var given))
                {
                    parsed._values[arg] = given = [];
                }

                given.Add(args[++i]);
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                // Nur der Name: hinter dem Gleichheitszeichen kann ein Passwort oder Schlüssel stehen
                // (--password=…), und das gehört in keine Fehlermeldung.
                var cut = arg.IndexOf('=', StringComparison.Ordinal);
                problem = $"unbekannte Option {(cut < 0 ? arg : arg[..cut])}";
                return null;
            }
            else
            {
                parsed._rest.Add(arg);
            }
        }

        return parsed;
    }
}

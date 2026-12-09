namespace TirNaNog.Commands;

/// <summary>
/// Die Argumente eines Befehls, zerlegt in Schalter (<c>--all</c>), Werte (<c>--profile x</c>) und den Rest.
/// Nach <c>--</c> ist alles Rest, damit auch ein Text gesendet werden kann, der mit einem Strich beginnt.
/// </summary>
internal sealed class Arguments
{
    private readonly HashSet<string> _switches = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly List<string> _rest = [];

    private Arguments()
    {
    }

    public IReadOnlyList<string> Rest => _rest;

    public bool Has(string name) => _switches.Contains(name);

    public string? Value(string name) => _values.GetValueOrDefault(name);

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

                parsed._values[arg] = args[++i];
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                problem = $"unbekannte Option {arg}";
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

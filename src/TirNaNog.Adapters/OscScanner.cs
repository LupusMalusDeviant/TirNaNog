using System.Text;

namespace TirNaNog.Adapters;

/// <summary>
/// Findet OSC-Steuerfolgen bestimmter Nummern im Ausgabestrom: <c>ESC ] nummer ; text</c>, beendet mit BEL
/// oder <c>ESC \</c>. Hält den Stand zwischen zwei Stücken, weil eine Folge mitten im Stück enden kann.
/// Ändert nichts am Strom; der Dienst reicht ihn unverändert an die Oberfläche weiter.
/// </summary>
internal sealed class OscScanner(params int[] codes)
{
    /// <summary>Längere Folgen sind keine Meldungen, sondern etwa eingebettete Bilder; sie werden übergangen.</summary>
    public const int Limit = 8 * 1024;

    private const byte Escape = 0x1B;
    private const byte Bell = 0x07;

    private readonly byte[] _body = new byte[Limit];
    private int _length;
    private Mode _mode;

    private enum Mode
    {
        Text,
        Escaped,
        Body,
        BodyEscaped,
    }

    public void Read(ReadOnlySpan<byte> output, List<(int Code, string Text)> found)
    {
        var at = 0;
        while (at < output.Length)
        {
            if (_mode == Mode.Text)
            {
                // Der häufige Fall: gewöhnliche Ausgabe. Bis zum nächsten ESC ist nichts zu tun.
                var escape = output[at..].IndexOf(Escape);
                if (escape < 0)
                {
                    return;
                }

                at += escape + 1;
                _mode = Mode.Escaped;
                continue;
            }

            var b = output[at++];
            switch (_mode)
            {
                case Mode.Escaped:
                    if (b == (byte)']')
                    {
                        _mode = Mode.Body;
                        _length = 0;
                    }
                    else if (b != Escape)
                    {
                        _mode = Mode.Text;
                    }

                    break;

                case Mode.Body:
                    if (b == Bell)
                    {
                        Finish(found);
                    }
                    else if (b == Escape)
                    {
                        _mode = Mode.BodyEscaped;
                    }
                    else if (b is 0x18 or 0x1A || _length == Limit)
                    {
                        // Abbruch durch CAN oder SUB, oder die Folge ist zu lang.
                        _mode = Mode.Text;
                    }
                    else
                    {
                        _body[_length++] = b;
                    }

                    break;

                case Mode.BodyEscaped:
                    if (b == (byte)'\\')
                    {
                        Finish(found);
                    }
                    else if (b == (byte)']')
                    {
                        // Eine neue Folge beginnt, bevor die alte beendet wurde.
                        _mode = Mode.Body;
                        _length = 0;
                    }
                    else
                    {
                        _mode = b == Escape ? Mode.Escaped : Mode.Text;
                    }

                    break;
            }
        }
    }

    private void Finish(List<(int Code, string Text)> found)
    {
        _mode = Mode.Text;
        var body = _body.AsSpan(0, _length);
        var separator = body.IndexOf((byte)';');
        if (separator is < 1 or > 9)
        {
            return;
        }

        var code = 0;
        foreach (var digit in body[..separator])
        {
            if (digit is < (byte)'0' or > (byte)'9')
            {
                return;
            }

            code = (code * 10) + (digit - '0');
        }

        if (Array.IndexOf(codes, code) >= 0)
        {
            found.Add((code, Encoding.UTF8.GetString(body[(separator + 1)..])));
        }
    }
}

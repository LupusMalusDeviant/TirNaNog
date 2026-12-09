using System.Text;
using TirNaNog;

Console.OutputEncoding = Encoding.UTF8;

// Hooks liefern ihre Angaben als UTF-8; der Leser wird erst benutzt, wenn ein Befehl wirklich liest.
using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
return (int)Cli.Run(args, Console.Out, Console.Error, CliHost.System(input, Console.IsInputRedirected));

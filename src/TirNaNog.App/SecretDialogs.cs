using System.IO;
using System.Windows;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>
/// Die Dialoge des Schlüsselspeichers, wie jede Ansicht sie öffnet (Vertrag 0009, „Oberfläche"). Das Passwort
/// geht aus dem Feld zum Dienst und sonst nirgends hin.
/// </summary>
internal static class SecretDialogs
{
    private const string ConnectionLost = "Die Verbindung zum Dienst ist weg.";

    /// <summary>
    /// Sorgt für einen offenen Speicher, bevor ein Schlüssel gespeichert wird: gibt es keinen, legt der Nutzer
    /// ihn an; ist er zu, schließt er ihn auf. false: der Nutzer hat abgebrochen.
    /// </summary>
    public static async Task<bool> EnsureOpenAsync(Window owner, HubClient client)
    {
        var status = await client.SecretsStatusAsync(CancellationToken.None);
        return status.State switch
        {
            SecretStoreState.Open => true,
            SecretStoreState.Locked => Unlock(owner, client),
            _ => Create(owner, client),
        };
    }

    /// <summary>„Aufschließen"; true, wenn der Speicher danach offen ist.</summary>
    /// <param name="context">Wofür aufgeschlossen wird, etwa das Profil, das starten soll.</param>
    public static bool Unlock(Window owner, HubClient client, string? context = null) => Ask(
        owner, SecretPrompt.Unlock, (password, _) => client.UnlockSecretsAsync(password, CancellationToken.None), context);

    /// <summary>„Passwort für den Schlüsselspeicher": legt den Speicher an; er ist danach offen.</summary>
    public static bool Create(Window owner, HubClient client) => Ask(
        owner, SecretPrompt.Create, (password, _) => client.SetSecretsPasswordAsync(password, null, CancellationToken.None));

    /// <summary>„Passwort ändern": mit dem bisherigen Passwort.</summary>
    public static bool Change(Window owner, HubClient client) => Ask(
        owner, SecretPrompt.Change, (password, current) => client.SetSecretsPasswordAsync(password, current, CancellationToken.None));

    private static bool Ask(Window owner, SecretPrompt prompt, Func<string, string?, Task> call, string? context = null)
    {
        var dialog = new SecretPromptWindow(prompt, (password, current) => Refusal(() => call(password, current)), context)
        {
            Owner = owner,
        };
        return dialog.ShowDialog() == true;
    }

    /// <summary>Der Grund, wenn der Dienst ablehnt; sonst null. Seine Meldungen nennen nie ein Passwort.</summary>
    private static async Task<string?> Refusal(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (RpcException e)
        {
            return e.Message;
        }
        catch (IOException)
        {
            return ConnectionLost;
        }
    }
}

using System.Runtime.CompilerServices;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Führt einen kompletten Test aus: Argumente bauen, iperf3 starten, Ausgabe parse.</summary>
public interface IIperfTestService
{
    /// <summary>
    /// Liefert Ereignisse bis zum Testende. Endet immer mit <see cref="CompletedEvent"/> oder
    /// <see cref="ErrorEvent"/> (bei Stopp: <see cref="ErrorKind.Stopped"/>).
    /// </summary>
    IAsyncEnumerable<IperfEvent> StartAsync(string iperfPath, IperfVersion version, TestConfig config, CancellationToken ct = default);
}

/// <param name="runner">Startet den iperf3-Prozess.</param>
/// <param name="silenceTimeout">
/// Kommt so lange keine Ausgabe, gilt die Verbindung als hängend: Prozess terminate und
/// <see cref="ErrorKind.Timeout"/> report. Standard: 15 s.
/// </param>
public sealed class IperfTestService(IIperfRunner runner, TimeSpan? silenceTimeout = null) : IIperfTestService
{
    public static readonly TimeSpan DefaultSilenceTimeout = TimeSpan.FromSeconds(15);
    private readonly TimeSpan _stille = silenceTimeout ?? DefaultSilenceTimeout;

    public async IAsyncEnumerable<IperfEvent> StartAsync(
        string iperfPath, IperfVersion version, TestConfig config, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var fehler = IperfArguments.Validate(config, version);
        if (fehler.Count > 0)
        {
            yield return new ErrorEvent(ErrorKind.Other, string.Join(" ", fehler.Select(f => f.Key)));
            yield break;
        }

        var parser = IperfParser.Create(version.SupportsJsonStream);
        var args = IperfArguments.Create(config, version);
        var stderr = new List<string>();
        IperfEvent? abschluss = null;

        // Wächter: bricht ab, wenn zu lange keine ParseLine kommt; wird bei jeder ParseLine newEntry gestellt
        using var waechter = CancellationTokenSource.CreateLinkedTokenSource(ct);
        waechter.CancelAfter(_stille);

        // Disconnected nicht als Ausnahme durchreichen, sondern als "Stopped" report
        await using var zeilen = runner.RunAsync(iperfPath, args, waechter.Token).GetAsyncEnumerator(CancellationToken.None);
        while (true)
        {
            bool weiter;
            try { weiter = await zeilen.MoveNextAsync(); }
            catch (OperationCanceledException) { weiter = false; }
            if (!weiter) break;

            var parseLine = zeilen.Current;
            waechter.CancelAfter(_stille);
            if (parseLine.IsStandardError)
            {
                stderr.Add(parseLine.Text);
                continue;
            }

            var ereignis = parser.ParseLine(parseLine.Text);
            if (ereignis is CompletedEvent or ErrorEvent)
                abschluss ??= ereignis; // nur das erste Abschlussereignis zählt
            else if (ereignis is not null)
                yield return ereignis;
        }

        if (ct.IsCancellationRequested)
            yield return new ErrorEvent(ErrorKind.Stopped, "Test stopped.");
        else if (abschluss is not null)
            yield return abschluss;
        else if (waechter.IsCancellationRequested)
            yield return new ErrorEvent(ErrorKind.Timeout, "Keine Antwort vom Server.");
        else if (stderr.Count > 0)
            yield return ErrorEvent.FromText(string.Join(" ", stderr));
        else
            yield return new ErrorEvent(ErrorKind.UnexpectedExit, runner.LastExitCode?.ToString() ?? "?");
    }
}

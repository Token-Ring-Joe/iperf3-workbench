using TestResult = Iperf3Gui.Core.Models.TestResult;
using System.Globalization;
using System.Text.Json;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public sealed class HistoryAndExportTests : IDisposable
{
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "iperf3gui-history-" + Guid.NewGuid());
    private string FilePath => Path.Combine(_ordner, "history.json");

    public void Dispose()
    {
        if (Directory.Exists(_ordner))
            Directory.Delete(_ordner, recursive: true);
    }

    /// <summary>Kleiner TCP-Bidir-Lauf mit zwei Sekunden.</summary>
    private static TestResult Example(DateTimeOffset? zeit = null) => new()
    {
        Timestamp = zeit ?? new DateTimeOffset(2026, 12, 12, 13, 20, 0, TimeSpan.FromHours(1)),
        Configuration = new TestConfig { Host = "192.0.2.1", DurationSeconds = 2, Bidirectional = true },
        IperfVersion = "3.22.1",
        Points =
        [
            new Measurement(1.0012, 905_300_000) { Retransmits = 3 },
            new Measurement(1.0012, 640_000_000) { Direction = Direction.Receive },
            new Measurement(2.0015, 899_000_000) { Retransmits = 0 },
            new Measurement(2.0015, 650_500_000) { Direction = Direction.Receive },
        ],
        Summary =
        [
            new Measurement(2, 902_000_000) { Retransmits = 3 },
            new Measurement(2, 645_000_000) { Direction = Direction.Receive },
        ],
    };

    [Fact]
    public void Verlauf_uebersteht_Neustart()
    {
        var lauf = Example();
        new JsonHistoryStore(FilePath).Add(lauf);

        var geladen = Assert.Single(new JsonHistoryStore(FilePath).Runs);
        Assert.Equal(lauf.Id, geladen.Id);
        Assert.Equal(lauf.Timestamp, geladen.Timestamp);
        Assert.Equal(lauf.Configuration, geladen.Configuration);
        Assert.Equal(lauf.Points, geladen.Points);
        Assert.Equal(645_000_000, geladen.Average(Direction.Receive));
    }

    [Fact]
    public void Streamwerte_ueberstehen_Neustart()
    {
        var basis = Example();
        var lauf = new TestResult
        {
            Timestamp = basis.Timestamp, Configuration = basis.Configuration, IperfVersion = basis.IperfVersion,
            Points = [basis.Points[0] with { StreamBits = [400e6, 505.3e6] }, .. basis.Points.Skip(1)],
        };
        new JsonHistoryStore(FilePath).Add(lauf);

        var geladen = Assert.Single(new JsonHistoryStore(FilePath).Runs);
        Assert.Equal([400e6, 505.3e6], geladen.Points[0].StreamBits!);
        Assert.Null(geladen.Points[1].StreamBits);
    }

    [Fact]
    public void Neuester_zuerst_und_begrenzt()
    {
        var s = new JsonHistoryStore(FilePath);
        var start = DateTimeOffset.Now;
        for (var i = 0; i < JsonHistoryStore.MaxRuns + 5; i++)
            s.Add(Example(start.AddMinutes(i)));

        var geladen = new JsonHistoryStore(FilePath).Runs;
        Assert.Equal(JsonHistoryStore.MaxRuns, geladen.Count);
        Assert.Equal(start.AddMinutes(JsonHistoryStore.MaxRuns + 4), geladen[0].Timestamp);
    }

    [Fact]
    public void Entfernen_wird_gespeichert()
    {
        var s = new JsonHistoryStore(FilePath);
        var a = Example();
        s.Add(a);
        s.Add(Example());
        s.Remove(a.Id);

        Assert.DoesNotContain(new JsonHistoryStore(FilePath).Runs, l => l.Id == a.Id);
    }

    [Fact]
    public void AlleEntfernen_wird_gespeichert()
    {
        var s = new JsonHistoryStore(FilePath);
        s.Add(Example());
        s.Clear();
        Assert.Empty(new JsonHistoryStore(FilePath).Runs);
    }

    [Fact]
    public void Beschaedigte_Datei_ergibt_leeren_Verlauf()
    {
        Directory.CreateDirectory(_ordner);
        File.WriteAllText(FilePath, "{ kaputt");
        Assert.Empty(new JsonHistoryStore(FilePath).Runs);
    }

    [Fact]
    public void Csv_deutsch_mit_Semikolon_und_Komma()
    {
        var csv = Export.ToCsv(Example(), CultureInfo.GetCultureInfo("de-DE"));
        var zeilen = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Sekunde;Richtung;Mbit/s;Retransmits;Jitter (ms);Verlust (%)", zeilen[0]);
        Assert.Equal("1,001;Senden;905,3;3;;", zeilen[1]);
        Assert.Equal("1,001;Empfangen;640;;;", zeilen[2]);
        Assert.Equal(5, zeilen.Length);
    }

    [Fact]
    public void Csv_englisch_mit_Komma_und_Punkt()
    {
        var csv = Export.ToCsv(Example(), CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains("1.001,Senden,905.3,3,,", csv);
    }

    [Fact]
    public void Json_laesst_sich_wieder_einlesen()
    {
        var json = Export.ToJson(Example());
        Assert.Contains("\"Richtung\": \"Empfangen\"", json);
        var zurueck = JsonSerializer.Deserialize<TestResult>(json, JsonHistoryStore.JsonOptions)!;
        Assert.Equal(4, zurueck.Points.Count);
    }

    [Fact]
    public void Dateiname_mit_Zeit_und_Host() =>
        Assert.Equal("iperf3_2026-12-12_1320_192.0.2.1", Export.FileName(Example()));

    [Fact]
    public void Kurzinfo_beschreibt_Optionen() =>
        Assert.Equal("TCP · Bidir", Example().OptionsSummary);
}

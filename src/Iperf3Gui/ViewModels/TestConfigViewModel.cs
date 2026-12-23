using CommunityToolkit.Mvvm.ComponentModel;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>Editable test options that produce a <see cref="TestConfig"/>.</summary>
public partial class TestConfigViewModel : ViewModelBase
{
    private readonly ISettingsService _settings;

    public TestConfigViewModel(ISettingsService settings)
    {
        _settings = settings;
        ApplyConfig(settings.Settings.LastConfiguration ?? new TestConfig());
    }

    [ObservableProperty] private string _host = "";
    [ObservableProperty] private decimal? _port = 5201;
    [ObservableProperty] private decimal? _duration = 10;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AggregateOnlyHint))]
    private decimal? _streams = 1;

    /// <summary>Show a hint when the stream count exceeds the individual line limit.</summary>
    public bool AggregateOnlyHint => Streams > LiveViewModel.MaxStreamLines;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUdp), nameof(MssAvailable))]
    private bool _isTcp = true;

    public bool IsUdp
    {
        get => !IsTcp;
        set => IsTcp = !value;
    }

    /// <summary>Reverse and bidirectional are mutually exclusive.</summary>
    [ObservableProperty] private bool _reverse;
    [ObservableProperty] private bool _bidirectional;

    partial void OnReverseChanged(bool value) { if (value) Bidirectional = false; }
    partial void OnBidirectionalChanged(bool value) { if (value) Reverse = false; }

    /// <summary>UDP target rate in Mbit/s.</summary>
    [ObservableProperty] private decimal? _udpMbit = 100;

    /// <summary>Packet or buffer size in bytes, or empty for the iperf3 default.</summary>
    [ObservableProperty] private decimal? _packetSize;

    [ObservableProperty] private string? _dscp;
    [ObservableProperty] private decimal? _mss;
    [ObservableProperty] private decimal? _windowBytes;
    [ObservableProperty] private decimal? _omitSeconds;
    [ObservableProperty] private string? _bindAddress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DscpAvailable), nameof(MssAvailable), nameof(WindowAvailable), nameof(OmitAvailable), nameof(BindAvailable), nameof(UnsupportedOptions))]
    private AdvancedCapabilities _advanced = AdvancedCapabilities.All;

    public bool DscpAvailable => Advanced.Dscp;
    public bool MssAvailable => Advanced.Mss && IsTcp;
    public bool WindowAvailable => Advanced.Window;
    public bool OmitAvailable => Advanced.Omit;
    public bool BindAvailable => Advanced.Bind;
    public bool UnsupportedOptions => Advanced != AdvancedCapabilities.All || !BidirAvailable;

    /// <summary>Bidirectional mode requires support from the installed iperf3.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnsupportedOptions))]
    private bool _bidirAvailable = true;

    partial void OnBidirAvailableChanged(bool value) { if (!value) Bidirectional = false; }

    /// <summary>Disable configuration editing during a test.</summary>
    [ObservableProperty] private bool _isEditable = true;

    /// <summary>Convert the current fields to a test configuration.</summary>
    public TestConfig ToConfig(bool supportedOnly = true) => new()
    {
        Host = Host.Trim(),
        Port = (int)(Port ?? 5201),
        DurationSeconds = (int)(Duration ?? 10),
        Streams = (int)(Streams ?? 1),
        Protocol = IsUdp ? Protocol.Udp : Protocol.Tcp,
        Reverse = Reverse,
        Bidirectional = Bidirectional,
        UdpBitsPerSecond = (long)((UdpMbit ?? 100) * 1_000_000m),
        PacketSize = PacketSize is { } g ? (int)g : null,
        Dscp = (!supportedOnly || DscpAvailable) ? Dscp?.Trim() : null,
        Mss = (!supportedOnly || MssAvailable) && Mss is { } mss ? (int)mss : null,
        WindowBytes = (!supportedOnly || WindowAvailable) && WindowBytes is { } window ? (int)window : null,
        OmitSeconds = (!supportedOnly || OmitAvailable) && OmitSeconds is { } omit ? (int)omit : null,
        BindAddress = (!supportedOnly || BindAvailable) ? BindAddress?.Trim() : null,
    };

    /// <summary>Save the options for the next application start.</summary>
    public void Save()
    {
        _settings.Settings.LastConfiguration = ToConfig();
        _settings.Save();
    }

    public void ApplyConfig(TestConfig c)
    {
        Host = c.Host;
        Port = c.Port;
        Duration = c.DurationSeconds;
        Streams = c.Streams;
        IsTcp = c.Protocol == Protocol.Tcp;
        Reverse = c.Reverse;
        Bidirectional = BidirAvailable && c.Bidirectional;
        UdpMbit = c.UdpBitsPerSecond / 1_000_000m;
        PacketSize = c.PacketSize;
        Dscp = c.Dscp;
        Mss = c.Mss;
        WindowBytes = c.WindowBytes;
        OmitSeconds = c.OmitSeconds;
        BindAddress = c.BindAddress;
    }
}

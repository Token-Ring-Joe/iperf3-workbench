using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

public partial class ServerViewModel : ViewModelBase
{
    private readonly StartViewModel _start;
    private readonly LiveViewModel _live;
    private readonly StringBuilder _log = new();
    private CancellationTokenSource? _cts;

    public ServerViewModel(StartViewModel start, LiveViewModel live)
    {
        _start = start;
        _live = live;
        _start.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartViewModel.Status))
            {
                StartStopCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(TextOnly));
            }
        };
        Localization.Instance.LanguageChanged += () => { OnPropertyChanged(nameof(StartStopText)); OnPropertyChanged(nameof(CompletedTestsText)); };
    }

    private static Localization L => Localization.Instance;
    [ObservableProperty] private string _address = "127.0.0.1";
    [ObservableProperty] private decimal? _port = 5201;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText))]
    private bool _isRunning;
    [ObservableProperty] private string _output = "";
    [ObservableProperty] private bool _showOutput;
    [ObservableProperty] private string _status = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompletedTestsText))]
    private int _completedTests;
    public string CompletedTestsText => L.T("ServerCompleted", CompletedTests);

    public bool TextOnly => _start.Status?.Version?.SupportsJsonStream != true;
    public string StartStopText => IsRunning ? L["Stop"] : L["Start"];
    private bool CanStartStop() => IsRunning || _start.Status is { Usable: true };

    partial void OnIsRunningChanged(bool value) => StartStopCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanStartStop), AllowConcurrentExecutions = true)]
    private async Task StartStopAsync()
    {
        if (IsRunning)
        {
            Stop();
            return;
        }
        if (_start.Status is not { Usable: true, Path: { } path, Version: { } version }) return;
        var port = (int)(Port ?? 5201);
        var address = Address.Trim();
        if (port is < 1 or > 65535 || (address.Length > 0 && !IperfArguments.ValidAddress(address)))
        {
            Status = L["ServerInvalidAddress"];
            return;
        }

        _log.Clear();
        Output = "";
        ShowOutput = TextOnly;
        CompletedTests = 0;
        IsRunning = true;
        Status = L.T("ServerListening", address.Length > 0 ? address : "*", port);
        _cts = new CancellationTokenSource();
        var runner = new IperfRunner();
        TestConfig? current = null;
        var started = DateTimeOffset.Now;
        bool hadError = false;
        try
        {
            await foreach (var item in new IperfServerService(runner).ListenAsync(path, version, address, port, _cts.Token))
            {
                // Keep a bounded log so a long-running server does not exhaust memory.
                _log.AppendLine(item.Text);
                if (_log.Length > 60000) _log.Remove(0, _log.Length - 50000);
                if (ShowOutput || TextOnly || item.IsError || item.Event is ConnectedEvent or CompletedEvent)
                    Output = _log.ToString();

                if (item.Event is ConnectedEvent { IncomingConfiguration: { } config })
                {
                    current = config;
                    started = DateTimeOffset.Now;
                    _live.BeginIncoming(config);
                    Status = L.T("ServerIncoming", config.Host);
                }
                else if (item.Event is CompletedEvent completed && current is not null)
                {
                    _live.FinishIncoming(current, version, started, completed);
                    current = null;
                    CompletedTests++;
                    Status = L.T("ServerListening", address.Length > 0 ? address : "*", port);
                }
                else if (item.Event is IntervalEvent interval && current is not null)
                    _live.ShowIncomingEvent(interval, current);
                else if (item.IsError)
                {
                    hadError = true;
                    Status = item.Event is ErrorEvent error ? error.Message : item.Text;
                    _live.CancelIncoming();
                    current = null;
                }
            }
            if (!_cts.IsCancellationRequested && !hadError)
                Status = L.T("ServerExit", runner.LastExitCode);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            Status = L["ServerStopped"];
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Status = ex.Message;
        }
        finally
        {
            if (current is not null) _live.CancelIncoming();
            IsRunning = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    public void Stop() => _cts?.Cancel();
}

# iperf3 Workbench

A desktop application for network engineers who run iperf3 tests regularly. Workbench launches your installed [iperf3](https://software.es.net/iperf/) executable, visualizes its output live and saves results for comparison.

![Client mode running a bidirectional TCP test on loopback](docs/images/screenshot-light.png)

## Features

- TCP and UDP client tests with parallel streams, reverse and bidirectional modes.
- Live throughput, retransmissions, jitter and packet loss where iperf3 reports them. Unavailable measurements appear as a dash.
- Advanced client options including DSCP, TCP MSS, socket window size, warm-up omission and source binding. Unsupported options are disabled based on the detected executable.
- Reusable named profiles and a live, copyable iperf3 command.
- Built-in server mode with address and port selection, incoming tests and shared history. Live server charts require iperf3 3.17 or later. Older releases display the incoming test output.
- History and up to three comparison overlays, with CSV, JSON and chart PNG exports.
- Light and dark themes and English and German interface languages.

<details>
<summary>Dark theme</summary>

![Dark theme with comparison history](docs/images/screenshot-dark.png)

</details>

![Server mode listening for incoming tests](docs/images/screenshot-server.png)

## Install

Download the appropriate package from the [releases page](../../releases).

| Platform | Package | iperf3 installation |
| --- | --- | --- |
| Debian / Ubuntu (x64) | `.deb` or ZIP | The Debian package installs iperf3 as a dependency. ZIP users can run `sudo apt install iperf3`. |
| Windows (x64) | Setup executable or portable ZIP | Install a [community build](https://github.com/ar51an/iperf3-win-builds/releases), then select `iperf3.exe` in Workbench if needed. |
| macOS (Intel or Apple Silicon) | Corresponding ZIP | `brew install iperf3` |

On Debian or Ubuntu, install the downloaded package with:

```bash
sudo apt install ./iperf3-workbench_0.1.0_amd64.deb
```

Start it from the application menu or run `iperf3-workbench`. For the Linux ZIP, extract it and launch `Iperf3Gui` in the extracted folder.

The packages include the .NET runtime. An external iperf3 executable is required. Version 3.17 or newer provides live JSON output. Earlier versions use iperf3's human-readable output.

**Windows:** ESnet does [not officially support iperf3 on Windows](https://software.es.net/iperf/faq.html). Community builds can have limited options or different high-speed performance. Assess measurements accordingly.

**macOS and Windows:** The initial builds use no paid signing certificate or Apple notarization. Windows SmartScreen and macOS Gatekeeper may display a warning. On Windows, use the SmartScreen information dialog to allow the program if you trust the downloaded build. On macOS, move the extracted app to Applications and approve it in Privacy & Security if prompted.

## Run a test

1. Select **Client** and enter the iperf3 server address and port. A server can be started with `iperf3 -s` or using Workbench's **Server** mode.
2. Select TCP or UDP, test duration, stream count and direction. Expand **Advanced** for the remaining options.
3. Start the test and watch the graph. Use **Copy command** to run the equivalent configuration from a terminal.
4. Save a reusable configuration using the profile menu next to the profile selector. Select a saved profile to restore it.
5. Select a history run to inspect it, or check up to three previous runs to overlay their data.

In **Server** mode, enter a local bind address and port, then click Start. The default bind address is loopback for local testing. Enter an interface address to accept connections on that interface, or leave it empty to listen on all interfaces. With JSON-capable iperf3, completed incoming tests are saved to the same history using the perspective of the local server.

For client summaries, Workbench uses throughput observed by the receiver and retransmissions reported by the sender. Server summaries use the measurements available to the local server. Charts use the actual interval times; warm-up intervals are omitted.

## Data and build

Settings and history are stored locally in the original project's compatible JSON format.

| Platform | Folder |
| --- | --- |
| Linux | `~/.config/Iperf3Gui` |
| Windows | `%APPDATA%\Iperf3Gui` |
| macOS | `~/Library/Application Support/Iperf3Gui` |

The application communicates with the iperf3 endpoint you select.

Build from source with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```bash
dotnet run --project src/Iperf3Gui
dotnet test --solution Iperf3Gui.sln -c Release
```

For real integration tests, start a loopback server in a separate terminal with `iperf3 -s -B 127.0.0.1`, then run:

```bash
IPERF3_SERVER=127.0.0.1 dotnet test --solution Iperf3Gui.sln -c Release
```

[CI](../../actions) runs the tests on Linux, Windows and macOS. The integration suite compares the parsed output with the actual iperf3 measurements from the same tests. The macOS testing is automated on hosted runners.

See [packaging instructions](packaging/README.md) for the release build process.

## Attribution and license

iperf3 Workbench is a public fork of [Malte007/iperf3_GUI](https://github.com/Malte007/iperf3_GUI). Thanks to Malte007 for the original Avalonia application, live charts, history and export implementation. The original commit history and GPL-3.0 license are retained.

Source code and releases are available under [GPL-3.0](LICENSE).

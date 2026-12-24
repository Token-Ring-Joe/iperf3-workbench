# Building and packaging iperf3 Workbench

The CI workflow tests each push and pull request on Linux and Windows. macOS packaging and native tests are deferred for version 0.1.0. The release workflow publishes self-contained application builds when a version tag is pushed. It also supports manual execution to produce build artifacts without publishing a version.

## Packages

| Target | Output |
| --- | --- |
| Linux x64 | ZIP and Debian package |
| Windows x64 | Inno Setup installer and portable ZIP |

All packages contain the .NET runtime. iperf3 is installed separately, except that the Debian package declares it as a dependency. Windows uses a community build.

## Local Linux package build

Run from the repository root on Linux with the .NET 10 SDK and dpkg tooling installed:

```bash
dotnet publish src/Iperf3Gui -c Release -r linux-x64 --self-contained true -p:Version=0.1.0 -o publish/Iperf3Gui
bash packaging/linux/build-deb.sh publish/Iperf3Gui 0.1.0 dist
dpkg-deb --info dist/iperf3-workbench_0.1.0_amd64.deb
```

Install with `sudo apt install ./dist/iperf3-workbench_0.1.0_amd64.deb`.

## Release workflow

A tag such as `v0.1.0` runs the release pipeline. GitHub creates a draft, each platform tests and builds its files, then the final job publishes the release once every build succeeds.

The Windows installer uses a fixed application ID distinct from the upstream application. It supports per-user and all-user installations.

Windows packages are unsigned.

## Deferred macOS targets

The workflows honor the repository variable `SKIP_TARGETS`. It is set to `osx-x64,osx-arm64` for the Linux and Windows release. Remove those entries when native macOS testing and packaging can resume. The inherited release workflow includes ad-hoc signing and optional Apple Developer ID signing and notarization.

The source is distributed under the original GPL-3.0 license.

# Building and packaging iperf3 Workbench

The CI workflow tests each push and pull request on Linux, Windows and macOS. The release workflow publishes self-contained application builds when a version tag is pushed. It also supports manual execution to produce build artifacts without publishing a version.

## Packages

| Target | Output |
| --- | --- |
| Linux x64 | ZIP and Debian package |
| Windows x64 | Inno Setup installer and portable ZIP |
| macOS Intel | ZIP containing the Intel app bundle |
| macOS Apple Silicon | ZIP containing the arm64 app bundle |

All packages contain the .NET runtime. iperf3 is installed separately, except that the Debian package declares it as a dependency. Windows uses a community build. macOS users can install iperf3 with Homebrew.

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

The Windows installer uses a fixed application ID distinct from the upstream application. It supports per-user and all-user installations. The macOS bundle also uses an independent bundle identifier.

Windows packages are unsigned. macOS packages receive an ad-hoc signature unless a developer certificate is configured. The initial release has no paid signing certificate or notarization.

## Optional macOS signing

The inherited release workflow supports an Apple Developer ID certificate and notarization if the corresponding repository secrets are provided. See the workflow for the names and handling of those optional credentials. They are unnecessary for the initial unsigned distribution.

The source is distributed under the original GPL-3.0 license.

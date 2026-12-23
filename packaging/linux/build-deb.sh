#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 3 ]]; then
    echo "Usage: $0 PUBLISH_DIR VERSION OUTPUT_DIR" >&2
    exit 2
fi

publish_dir=$(realpath "$1")
version=$2
output_dir=$(realpath -m "$3")
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repo_dir=$(cd "$script_dir/../.." && pwd)
deb_version=${version/-/\~}

root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
install -d "$root/DEBIAN" "$root/opt/iperf3-workbench" "$root/usr/bin" "$output_dir"
cp -a "$publish_dir/." "$root/opt/iperf3-workbench/"
chmod 755 "$root/opt/iperf3-workbench/Iperf3Gui"
ln -s /opt/iperf3-workbench/Iperf3Gui "$root/usr/bin/iperf3-workbench"
install -Dm644 "$script_dir/iperf3-workbench.desktop" "$root/usr/share/applications/iperf3-workbench.desktop"
install -Dm644 "$repo_dir/src/Iperf3Gui/Assets/Iperf3Gui.png" "$root/usr/share/pixmaps/iperf3-workbench.png"
install -Dm644 "$repo_dir/LICENSE" "$root/usr/share/doc/iperf3-workbench/copyright"

cat > "$root/DEBIAN/control" <<CONTROL
Package: iperf3-workbench
Version: $deb_version
Architecture: amd64
Maintainer: Token-Ring-Joe <Token-Ring-Joe@users.noreply.github.com>
Section: net
Priority: optional
Depends: iperf3, libc6, libgcc-s1, libstdc++6, zlib1g, libssl3t64 | libssl3, libicu78 | libicu77 | libicu76 | libicu74 | libicu72, libx11-6, libice6, libsm6, libfontconfig1, libfreetype6, libxrandr2, libxi6, libxcursor1, libxext6, libxfixes3, libgl1
Homepage: https://github.com/Token-Ring-Joe/iperf3-workbench
Description: Desktop workbench for iperf3 network performance tests
 Run real iperf3 client and server tests, view live throughput charts,
 save profiles, compare previous runs and export CSV, JSON and PNG.
CONTROL

dpkg-deb --root-owner-group --build "$root" "$output_dir/iperf3-workbench_${version}_amd64.deb"

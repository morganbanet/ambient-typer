#!/usr/bin/env bash
# Packages a published Linux build of Ambient Typer as a .deb.
#
#   build-deb.sh <publish-dir> <version> <output-dir>
#
# <publish-dir> is the output of:
#   dotnet publish linux/AmbientTyper.Linux.csproj -c Release -r linux-x64 --self-contained -o <publish-dir>
# On Windows, build-linux.ps1 (in the repository root) does both steps through WSL.
set -euo pipefail

publish="$1"; version="$2"; out="$3"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
icons="$here/../Assets/icons"
license="$here/../../LICENSE"

stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
root="$stage/ambient-typer_${version}_amd64"

# The app itself, in /opt with a launcher on the PATH.
mkdir -p "$root/opt/ambient-typer" "$root/usr/bin"
cp -r "$publish"/. "$root/opt/ambient-typer/"
rm -f "$root/opt/ambient-typer/"*.pdb "$root/opt/ambient-typer/"*.dbg
ln -s /opt/ambient-typer/ambient-typer "$root/usr/bin/ambient-typer"

# Menu entry and icons (the Cafe theme's, like the Windows installer).
install -Dm644 "$here/ambient-typer.desktop" "$root/usr/share/applications/ambient-typer.desktop"
for size in 16 24 32 48 64 128 256; do
    install -Dm644 "$icons/cafe-$size.png" "$root/usr/share/icons/hicolor/${size}x${size}/apps/ambient-typer.png"
done
install -Dm644 "$license" "$root/usr/share/doc/ambient-typer/copyright"

# The helper behind the "Allow access..." button, and the polkit action that lets pkexec run it with a clear prompt.
install -Dm644 "$here/grant-input-access" "$root/opt/ambient-typer/grant-input-access"
install -Dm644 "$here/io.github.morganbanet.ambient-typer.policy" "$root/usr/share/polkit-1/actions/io.github.morganbanet.ambient-typer.policy"

# Ownership and permissions: root-owned, directories and the binary executable, everything else read-only.
find "$root" -type d -exec chmod 755 {} +
find "$root/opt" -type f -exec chmod 644 {} +
chmod 755 "$root/opt/ambient-typer/ambient-typer" "$root/opt/ambient-typer/grant-input-access"
find "$root/opt/ambient-typer" -type f -name "createdump" -exec chmod 755 {} +

mkdir -p "$root/DEBIAN"
size="$(du -sk --exclude=DEBIAN "$root" | cut -f1)"
sed -e "s/@VERSION@/$version/" -e "s/@SIZE@/$size/" "$here/control" > "$root/DEBIAN/control"

mkdir -p "$out"
dpkg-deb --root-owner-group -Zxz --build "$root" "$out/ambient-typer_${version}_amd64.deb"

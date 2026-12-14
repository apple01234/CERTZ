#!/usr/bin/env bash
# Install only in the current user's directories. No changes to shell startup files.
set -euo pipefail
if [[ "$(uname -sm)" != "Linux x86_64" ]]; then
    echo "This installer targets Linux x86_64." >&2
    exit 1
fi

root="$HOME/.local/sertz"
sdk=10.0.405
release=4.8-stable
mono="Godot_v${release}_mono"
editor="${mono}_linux_x86_64"
templates="${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/4.8.stable.mono"
base="https://github.com/godotengine/godot-builds/releases/download/$release"
mkdir -p "$root"
tmp=$(mktemp -d "$root/.install.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT

# SHA-512 from Microsoft's release metadata, SHA-256 from godot-builds release assets.
download() {
    local url=$1 dest=$2 checksum=$3 algorithm=$4
    curl --proto '=https' --proto-redir '=https' --fail --show-error --location \
        --silent --retry 3 --output "$dest" "$url"
    printf '%s  %s\n' "$checksum" "$dest" | "$algorithm" --check
}

if [[ ! -e "$root/dotnet" ]]; then
    download "https://builds.dotnet.microsoft.com/dotnet/Sdk/$sdk/dotnet-sdk-$sdk-linux-x64.tar.gz" \
        "$tmp/sdk.tar.gz" 04194d97c08e371b9a91fa0617ad23dc6b228d3f7c776201c01af1433d569f95f3f30c88c6617c3bbc70f54eb8b4c4333a8b02bdb3ec80fb684dce54e2a37da5 sha512sum
    mkdir "$tmp/dotnet"
    tar -xzf "$tmp/sdk.tar.gz" -C "$tmp/dotnet"
    mv -T "$tmp/dotnet" "$root/dotnet"
fi
if [[ ! -e "$root/$editor" ]]; then
    download "$base/$editor.zip" "$tmp/editor.zip" \
        f470bda737ca82c46049b8a94886f56242652b3d65e3dae40606a34a53d60324 sha256sum
    unzip -q "$tmp/editor.zip" -d "$tmp"
    mv -T "$tmp/$editor" "$root/$editor"
fi
if [[ ! -e "$root/godot48" ]]; then
    cat >"$tmp/godot48" <<'WRAPPER'
#!/bin/sh
set -eu
root="$HOME/.local/sertz"
export DOTNET_ROOT="$root/dotnet"
export PATH="$DOTNET_ROOT:$PATH"
exec "$root/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64" "$@"
WRAPPER
    chmod +x "$tmp/godot48"
    mv "$tmp/godot48" "$root/godot48"
fi
if [[ ! -x "$templates/linux_debug.x86_64" || ! -x "$templates/linux_release.x86_64" ]]; then
    download "$base/${mono}_export_templates.tpz" "$tmp/export.tpz" \
        f2c760514f465d963bd50a213e3f13c8eac1dd225cd2ed1985f854e80ff79cfd sha256sum
    mkdir -p "$templates"
    unzip -jnq "$tmp/export.tpz" templates/linux_debug.x86_64 templates/linux_release.x86_64 \
        templates/version.txt -d "$templates"
fi

if [[ $("$root/dotnet/dotnet" --version) != "$sdk" ||
      $("$root/godot48" --version) != 4.8.stable.mono.* ||
      ! -x "$templates/linux_debug.x86_64" || ! -x "$templates/linux_release.x86_64" ]]; then
    echo "Check the existing installation at $root and $templates." >&2
    exit 1
fi
printf 'Godot .NET %s and .NET SDK %s ready. Run in your shell:\n' "$release" "$sdk"
echo 'export DOTNET_ROOT="$HOME/.local/sertz/dotnet"'
echo 'export PATH="$DOTNET_ROOT:$HOME/.local/sertz:$PATH"'

#!/usr/bin/env bash
set -euo pipefail
repo=$(cd -- "$(dirname -- "$0")/.." && pwd)
work=${BUILD_DIR:-"$repo/build"}
dist=${DIST_DIR:-"$repo/dist"}
version=2025.02.20
archive=buildroot-$version.tar.xz
buildroot="$work/buildroot-$version"
export BR2_DL_DIR="$work/downloads"
mkdir -p "$BR2_DL_DIR" "$dist"
download() {
    local url=$1 out=$2 algorithm=$3 digest=$4
    if ! printf '%s  %s\n' "$digest" "$out" | "$algorithm" -c --status 2>/dev/null; then
        curl --fail --location --retry 3 --proto '=https' "$url" -o "$out.part"
        printf '%s  %s\n' "$digest" "$out.part" | "$algorithm" -c --status
        mv -- "$out.part" "$out"
    fi
}
download "https://buildroot.org/downloads/$archive" "$work/$archive" sha256sum \
    fa79fa606387b3d485a6cfd30eb2302b2cc30775ffb668f2a1269ff4c9674b6b
firefox=153.8.0esr
export RAZIBU_FIREFOX_ARCHIVE="$work/firefox-$firefox.tar.xz"
download "https://archive.mozilla.org/pub/firefox/releases/$firefox/linux-x86_64/en-US/firefox-$firefox.tar.xz" \
    "$RAZIBU_FIREFOX_ARCHIVE" sha512sum \
    35e7b54b58aca4516e0d7992ddfdc30102c236dedc269e1f53a1581b1ca7cb55b9f946c57acf98eff3a4add594af08cfe083d33665aa0a2ab230bd2f0c38b4e1
if [[ ! -f "$buildroot/Makefile" ]]; then tar -xf "$work/$archive" -C "$work"; fi
chmod +x "$repo/board/post-build.sh"
make -C "$buildroot" O="$work/out" BR2_EXTERNAL="$repo" razibu_x86_64_defconfig
for config in BR2_INIT_SYSTEMD BR2_PACKAGE_NETWORK_MANAGER_CLI BR2_PACKAGE_WESTON_DRM \
              BR2_PACKAGE_LIBGTK3_WAYLAND BR2_PACKAGE_NFTABLES BR2_PACKAGE_SUDO \
              BR2_PACKAGE_FOOT BR2_PACKAGE_WPA_SUPPLICANT_DBUS BR2_PACKAGE_LIBGTK3_X11; do
    grep -qx "$config=y" "$work/out/.config" || { echo "Required option missing: $config" >&2; exit 1; }
done
make -C "$buildroot" O="$work/out" -j "${JOBS:-$(nproc)}"
bash "$repo/scripts/make-usb-image.sh" "$work/out/images" "$dist/rAzibu-Live-x86_64.img"
(cd "$dist" && sha256sum rAzibu-Live-x86_64.img > rAzibu-Live-x86_64.img.sha256)

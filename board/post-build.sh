#!/usr/bin/env bash
set -euo pipefail
root=$1
repo=$(cd -- "$(dirname -- "$0")/.." && pwd)
install -d "$root/opt" "$root/usr/share/razibu" "$root/etc/sudoers.d" "$root/etc/xdg"
tar -xf "${RAZIBU_FIREFOX_ARCHIVE:?Run scripts/build.sh}" -C "$root/opt"
install -D -m 0644 "$root/etc/firefox/policies/policies.json" "$root/opt/firefox/distribution/policies.json"
ln -sfn /run/systemd/resolve/stub-resolv.conf "$root/etc/resolv.conf"
ln -sfn /usr/lib/systemd/system/graphical.target "$root/etc/systemd/system/default.target"
for target in multi-user graphical; do
    mkdir -p "$root/etc/systemd/system/$target.target.wants"
done
for service in razibu-firewall razibu-desktop razibu-selftest; do
    target=graphical
    [ "$service" != razibu-firewall ] || target=multi-user
    ln -sfn "../$service.service" "$root/etc/systemd/system/$target.target.wants/$service.service"
done
ln -sfn /dev/null "$root/etc/systemd/system/getty@tty1.service"
ln -sfn /dev/null "$root/etc/systemd/system/serial-getty@ttyS0.service"
ln -sfn /dev/null "$root/etc/systemd/system/systemd-vconsole-setup.service"
chmod 0440 "$root/etc/sudoers.d/razibu-network"
chmod 0755 "$root/usr/libexec/razibu-net" "$root/usr/libexec/razibu-selftest" "$root/usr/bin/razibu-browser" "$root/usr/bin/razibu-files"
compiler=$(find "$HOST_DIR/bin" -maxdepth 1 -name 'x86_64-buildroot-linux-gnu-gcc' -print -quit)
if [[ -z "$compiler" ]]; then
    compiler=$(find "$HOST_DIR/bin" -maxdepth 1 -name 'x86_64*-linux*-gcc' -print -quit)
fi
[[ -n "$compiler" ]] || { echo 'Buildroot target compiler was not found' >&2; exit 1; }
export PKG_CONFIG_SYSROOT_DIR="$STAGING_DIR"
export PKG_CONFIG_LIBDIR="$STAGING_DIR/usr/lib/pkgconfig:$STAGING_DIR/usr/share/pkgconfig"
read -r -a gtk_flags <<< "$("$HOST_DIR/bin/pkg-config" --cflags --libs gtk+-3.0)"
"$compiler" -O2 -Wall -Wextra -Werror -o "$root/usr/bin/razibu-workspace" \
    "$repo/desktop/workspace.c" "${gtk_flags[@]}"
/usr/bin/python3 "$repo/desktop/artwork.py" "$root/usr/share/razibu"
printf 'NAME="rAzibu"\nID=razibu\nVERSION_ID="0.1.0"\nPRETTY_NAME="rAzibu 0.1.0 Live"\n' > "$root/usr/lib/os-release"
ln -sfn ../usr/lib/os-release "$root/etc/os-release"

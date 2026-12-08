#!/usr/bin/env bash
set -euo pipefail
export PATH="$PATH:/usr/sbin:/sbin"
repo=$(cd -- "$(dirname -- "$0")/.." && pwd)
images=$1
output=$2
staging=$(mktemp -d)
trap 'rm -r -- "$staging"' EXIT
efi="$staging/efi.fat"
boot="$staging/BOOTX64.EFI"
disk="$staging/disk.img"
grub-mkstandalone -O x86_64-efi -o "$boot" --modules="part_msdos fat normal linux serial search search_label" \
    "boot/grub/grub.cfg=$repo/board/grub.cfg"
# Size the FAT partition for the payload plus room for filesystem metadata.
bytes=$(stat --printf='%s\n' "$images/bzImage" "$images/rootfs.cpio.gz" "$boot" | awk '{sum += $1} END {printf "%.0f", sum}')
mib=$(( (bytes + 1048575) / 1048576 + 48 ))
truncate -s "${mib}M" "$efi"
mkfs.fat -F 32 -n RAZIBU_BOOT "$efi"
mmd -i "$efi" ::/EFI ::/EFI/BOOT
mcopy -i "$efi" "$boot" ::/EFI/BOOT/BOOTX64.EFI
mcopy -i "$efi" "$images/bzImage" "$images/rootfs.cpio.gz" ::/
truncate -s "$((mib + 1))M" "$disk"
printf 'label: dos\nunit: sectors\n\nstart=2048, size=%s, type=ef, bootable\n' "$((mib * 2048))" | sfdisk "$disk"
dd if="$efi" of="$disk" bs=1M seek=1 conv=notrunc,sparse status=none
mv -f -- "$disk" "$output"

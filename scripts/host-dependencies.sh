#!/usr/bin/env bash
set -euo pipefail
sudo apt-get update
sudo apt-get install -y --no-install-recommends build-essential cmake git cpio rsync bc bison flex unzip file wget curl \
    libelf-dev libssl-dev libncurses-dev patch perl zip python3 python3-pil xz-utils \
    grub-efi-amd64-bin grub-common dosfstools fdisk mtools ovmf qemu-system-x86

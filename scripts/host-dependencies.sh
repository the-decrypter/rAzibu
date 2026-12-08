#!/usr/bin/env bash
set -euo pipefail
sudo apt-get update
sudo apt-get install -y build-essential git cpio rsync bc bison flex unzip file wget curl \
    libelf-dev libssl-dev libncurses-dev patch perl python3 python3-pil xz-utils \
    grub-efi-amd64-bin grub-common dosfstools fdisk mtools ovmf qemu-system-x86

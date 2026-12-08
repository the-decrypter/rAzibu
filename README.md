# rAzibu Live

rAzibu is an independent x86-64 Linux live desktop. Its system image is assembled from upstream Linux and userspace packages by Buildroot. The native Wayland desktop includes rAzibu Workspace, Firefox ESR, a file picker and viewer, Foot terminal, and hardware diagnostics.

This is development software. The target is a 64-bit PC with UEFI and a removable USB drive. The image is unsigned for Secure Boot. The live session is memory-backed, with no persistent user storage, internal-drive installer, or system package/update service yet. Hardware support depends on the in-tree Linux drivers and bundled firmware. Real hardware coverage needs validation.

## Boot from Windows

1. Obtain the image archive and Windows USB Creator from [GitHub Releases](https://github.com/the-decrypter/rAzibu/releases) once a verified build is published. The [Actions page](https://github.com/the-decrypter/rAzibu/actions) shows the build and VM checks.
2. Extract the image and its SHA-256 sidecar into the same folder. Back up the USB first. The writer overwrites its partition layout.
3. Open `rAzibu-USB-Creator.exe` and approve the Windows administrator prompt. Browse to the `.img`, pick the USB, and choose **Write and verify**. The writer checks the source checksum and reads the bytes back after the write.
4. Safely eject the USB and select it in the target PC's UEFI boot menu. A spare PC or UEFI VM is best for initial testing. This preview needs a test environment that can boot unsigned UEFI media.

The USB Creator is a standalone Windows x64 application using the Windows .NET Framework. It writes only eligible USB devices and does not offer the Windows boot or system disk. The test suite uses in-memory streams, so it does not write to attached disks.

## Privacy controls

- **Offline first.** rAzibu blocks ordinary outbound traffic at startup. DHCP is allowed so the device can acquire an IPv4 address. Wi-Fi association, DHCP and a connection to a VPN endpoint still reveal traffic on the local network.
- **WireGuard.** In Workspace, open **Network**, join Wi-Fi if needed, then import a trusted single-peer full-tunnel profile with an IPv4 endpoint and DNS addresses. To load a profile while offline, place it on a second FAT32 or exFAT USB, choose **Open USB read-only**, then import it from `/media/usb`. Profiles containing script hooks are rejected. Once imported, the firewall permits traffic through the tunnel and the marked WireGuard transport to the configured endpoint. The network stays locked to that path if the tunnel stops passing packets.
- **Direct mode.** Browsing without a VPN requires opting in during each session. The incoming firewall stays active.
- **Firefox ESR.** rAzibu configures telemetry and studies off, tracking protection and HTTPS-Only on, and uses system DNS so Firefox follows the selected network configuration. The official Mozilla binary is pinned by its release digest. Browser security services and update checks can still contact upstream endpoints when internet access is available.
- **Memory-backed session.** Logs, downloaded files, network profiles, and browser state are session-local. Fixed disks are not mounted by setup. The live system does not provide anonymity or audited VPN leak protection.

## Build and test

Use a non-root Linux x86-64 build account with sudo for host dependencies. Ubuntu or Debian can be the build host. The resulting OS has its own Buildroot-built root filesystem.

```sh
bash scripts/host-dependencies.sh
bash scripts/build.sh
python3 scripts/smoke.py dist/rAzibu-Live-x86_64.img
```

The build outputs an MBR-partitioned UEFI USB image and checksum in `dist/`. The VM check boots the raw image through OVMF and USB emulation, checks the Wayland socket and default network lock, checks read-only USB mounting, exchanges packets with a test WireGuard peer, checks lockdown after disconnect, and exercises Firefox on Wayland with an offline test page. The VM check uses 3 GiB of RAM. Allow 4 GiB or more on a PC for everyday browsing.

From Windows PowerShell:

```powershell
.\windows\build.ps1
$p = Start-Process .\dist\rAzibu-USB-Creator.exe -ArgumentList --self-test -PassThru -Wait
$p.ExitCode
```

## Upstream

- The build dependencies and package recipes are based on [Buildroot 2025.02 LTS](https://buildroot.org/download.html). The exact source archive used by this tree is pinned in `scripts/build.sh`.
- Browser choices were informed by [Mozilla's Firefox ESR documentation](https://www.firefox.com/en-GB/browsers/enterprise/) and [Mullvad Browser's privacy model](https://mullvad.net/en/browser). Firefox ESR is the everyday browser. Mullvad Browser is a different browser and is not bundled.
- The VPN uses the [upstream WireGuard protocol and tooling](https://www.wireguard.com/quickstart/). Any relay account, private WireGuard profile, or VPN subscription comes from the provider you choose.
- Upstream packages and artwork retain their applicable terms. Buildroot's `legal-info` target produces the distribution package manifests and source archive inventory. The pinned [Firefox ESR sources](https://archive.mozilla.org/pub/firefox/releases/153.8.0esr/source/) are maintained by Mozilla.

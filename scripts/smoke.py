#!/usr/bin/env python3
"""Boot the raw removable-media image under OVMF and run its guest self-test."""
from pathlib import Path
import argparse
import json
import os
import selectors
import shutil
import socket
import subprocess
import sys
import tempfile
import time

def screenshot(monitor, filename, output):
    from PIL import Image

    with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as client:
        client.settimeout(5)
        client.connect(monitor)
        with client.makefile("rb") as reader:
            if "QMP" not in json.loads(reader.readline()):
                raise RuntimeError("QEMU monitor handshake failed")
            for command in [
                {"execute": "qmp_capabilities"},
                {"execute": "screendump", "arguments": {"filename": str(filename)}},
            ]:
                client.sendall(json.dumps(command).encode() + b"\n")
                for raw in reader:
                    message = json.loads(raw)
                    if "error" in message:
                        raise RuntimeError(str(message["error"]))
                    if "return" in message:
                        break
                else:
                    raise RuntimeError("QEMU monitor closed before replying")
    with Image.open(filename) as screen:
        screen.save(output)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("image", type=Path)
parser.add_argument("--screenshot", type=Path)
arguments = parser.parse_args()
image = arguments.image.resolve(strict=True)
pairs = [
    (Path("/usr/share/OVMF/OVMF_CODE_4M.fd"), Path("/usr/share/OVMF/OVMF_VARS_4M.fd")),
    (Path("/usr/share/OVMF/OVMF_CODE.fd"), Path("/usr/share/OVMF/OVMF_VARS.fd")),
]
code, template = next((code, template) for code, template in pairs if code.is_file() and template.is_file())
with tempfile.TemporaryDirectory() as temp:
    nvram = Path(temp) / "ovmf-vars.fd"
    shutil.copyfile(template, nvram)
    media = Path(temp) / "profile-usb.img"
    fixture = Path(temp) / "READY.TXT"
    fixture.write_text("razibu-usb-test\n")
    mkfs = shutil.which("mkfs.fat") or "/usr/sbin/mkfs.fat"
    subprocess.run([mkfs, "-C", "-n", "RZ_TEST_USB", str(media), "16384"],
                   check=True, stdout=subprocess.DEVNULL)
    subprocess.run(["mcopy", "-i", str(media), str(fixture), "::/READY.TXT"], check=True)
    cmd = [
        "qemu-system-x86_64", "-machine", "q35,accel=tcg", "-cpu", "max",
        "-m", "3072", "-smp", "2", "-display", "none", "-monitor", "none",
        "-serial", "stdio", "-no-reboot", "-nic", "user,model=virtio-net-pci",
        "-qmp", f"unix:{Path(temp) / 'qmp.sock'},server=on,wait=off",
        "-drive", f"if=pflash,format=raw,unit=0,readonly=on,file={code}",
        "-drive", f"if=pflash,format=raw,unit=1,file={nvram}",
        "-device", "virtio-vga", "-device", "qemu-xhci",
        "-drive", f"file={image},if=none,id=usb,format=raw,readonly=on",
        "-device", "usb-storage,drive=usb,removable=on,bootindex=1",
        "-drive", f"file={media},if=none,id=second,format=raw,readonly=on",
        "-device", "usb-storage,drive=second,removable=on",
    ]
    with subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, bufsize=0) as guest:
        deadline = time.monotonic() + 250
        pending = b""
        selected = False
        try:
            with selectors.DefaultSelector() as listen:
                listen.register(guest.stdout, selectors.EVENT_READ)
                while time.monotonic() < deadline:
                    if not listen.select(timeout=1):
                        continue
                    data = os.read(guest.stdout.fileno(), 8192)
                    if not data:
                        break
                    sys.stdout.buffer.write(data)
                    sys.stdout.buffer.flush()
                    pending = (pending + data)[-16000:]
                    if not selected and b"rAzibu live image self-test" in pending:
                        guest.stdin.write(b"\x1b[B\r")
                        guest.stdin.flush()
                        selected = True
                    if b"systemctl status razibu-selftest.service" in pending:
                        break
                    if b"RAZIBU LIVE SELFTEST PASS" in pending:
                        if arguments.screenshot:
                            screenshot(str(Path(temp) / "qmp.sock"), Path(temp) / "screen.ppm", arguments.screenshot)
                        sys.exit(0)
            sys.exit("rAzibu live USB smoke test failed or timed out")
        finally:
            if guest.poll() is None:
                guest.terminate()

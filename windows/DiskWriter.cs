using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Razibu.UsbCreator
{
    internal sealed class UsbDisk
    {
        internal int Number;
        internal long Length;
        internal string Name;
        internal string Identity;

        public override string ToString()
        {
            return String.Format("Disk {0}  ·  {1}  ·  {2:0.0} GB", Number, Name, Length / 1000000000.0);
        }
    }

    internal static class DiskWriter
    {
        private const int SectorSize = 512;
        private const int BufferSize = 1024 * 1024;
        private const uint Read = 0x80000000;
        private const uint Write = 0x40000000;
        private const uint OpenExisting = 3;
        private const uint FileWriteThrough = 0x80000000;
        private const uint LockVolume = 0x00090018;
        private const uint DismountVolume = 0x00090020;
        private const uint DiskLength = 0x0007405c;
        private const uint DiskDeviceNumber = 0x002d1080;
        private const uint VolumeExtents = 0x00560000;
        private const string StorageScope = @"\\.\root\Microsoft\Windows\Storage";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
            IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle handle, uint operation,
            IntPtr input, uint inputLength, byte[] output, uint outputLength, out uint written, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint,
            System.Text.StringBuilder volumeName, int length);

        internal static List<UsbDisk> Scan()
        {
            var devices = new Dictionary<int, string>();
            using (var query = new ManagementObjectSearcher("SELECT Index, PNPDeviceID FROM Win32_DiskDrive"))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                    using (row)
                    {
                        var key = Convert.ToString(row["PNPDeviceID"]);
                        if (!String.IsNullOrWhiteSpace(key))
                            devices[Convert.ToInt32(row["Index"])] = key;
                    }

            var disks = new List<UsbDisk>();
            using (var query = new ManagementObjectSearcher(StorageScope,
                "SELECT Number, FriendlyName, Size, LogicalSectorSize, IsBoot, IsSystem, IsOffline, IsReadOnly, UniqueId FROM MSFT_Disk WHERE BusType=7"))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                    using (row)
                    {
                        int number = Convert.ToInt32(row["Number"]);
                        string deviceId;
                        if (!Equals(row["IsBoot"], false) || !Equals(row["IsSystem"], false) ||
                            !Equals(row["IsOffline"], false) || !Equals(row["IsReadOnly"], false) ||
                            Convert.ToInt32(row["LogicalSectorSize"]) != SectorSize ||
                            !devices.TryGetValue(number, out deviceId))
                            continue;
                        disks.Add(new UsbDisk {
                            Number = number,
                            Length = Convert.ToInt64(row["Size"]),
                            Name = Convert.ToString(row["FriendlyName"]),
                            Identity = deviceId + "|" + Convert.ToString(row["UniqueId"])
                        });
                    }
            return disks;
        }

        private static UsbDisk Recheck(UsbDisk target)
        {
            UsbDisk match = Scan().Find(candidate => candidate.Number == target.Number &&
                candidate.Length == target.Length && candidate.Identity == target.Identity);
            if (match == null)
                throw new IOException("The selected USB disk changed. Refresh the device list and select it again.");
            return match;
        }

        private static string NormalizeChecksum(string text)
        {
            var match = Regex.Match((text ?? "").Trim(), @"\A([A-Fa-f0-9]{64})(?:\s+[^\r\n]+)?\z");
            if (!match.Success)
                throw new InvalidDataException("Enter the 64-character SHA-256 from the rAzibu image release.");
            return match.Groups[1].Value.ToLowerInvariant();
        }

        private static string Digest(Stream stream, long count, Action<long> progress)
        {
            using (var hasher = SHA256.Create())
            {
                byte[] chunk = new byte[BufferSize];
                long remaining = count;
                while (remaining != 0)
                {
                    int read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, remaining));
                    if (read == 0)
                        throw new EndOfStreamException("The image or disk ended unexpectedly.");
                    hasher.TransformBlock(chunk, 0, read, chunk, 0);
                    remaining -= read;
                    progress(count - remaining);
                }
                hasher.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(hasher.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static void ValidateLayout(Stream image)
        {
            byte[] sector = new byte[SectorSize];
            if (image.Length < 32 * 1024 * 1024 || image.Length % SectorSize != 0 ||
                image.Read(sector, 0, sector.Length) != sector.Length ||
                sector[510] != 0x55 || sector[511] != 0xaa ||
                sector[450] != 0xef || BitConverter.ToUInt32(sector, 454) != 2048 ||
                (2048L + BitConverter.ToUInt32(sector, 458)) * SectorSize != image.Length)
                throw new InvalidDataException("Choose an extracted rAzibu Live raw USB image (.img).");
            for (int i = 462; i < 510; i++)
                if (sector[i] != 0)
                    throw new InvalidDataException("The rAzibu image should contain one EFI partition.");
            image.Position = 0;
        }

        private static SafeFileHandle Open(string path, uint access)
        {
            var handle = CreateFile(path, access, 3, IntPtr.Zero, OpenExisting, FileWriteThrough, IntPtr.Zero);
            if (!handle.IsInvalid)
                return handle;
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "Windows could not open " + path + ".");
        }

        private static void Apply(SafeFileHandle handle, uint code, byte[] output, string description)
        {
            uint bytes;
            if (!DeviceIoControl(handle, code, IntPtr.Zero, 0, output,
                                 (uint)(output == null ? 0 : output.Length), out bytes, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), description);
        }

        private static HashSet<string> VolumePaths(int disk)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var query = new ManagementObjectSearcher(StorageScope,
                "SELECT AccessPaths FROM MSFT_Partition WHERE DiskNumber=" + disk))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                    using (row)
                    {
                        var references = row["AccessPaths"] as string[];
                        if (references == null)
                            continue;
                        foreach (string path in references)
                        {
                            if (path.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
                                paths.Add(path.TrimEnd('\u005c'));
                            else
                            {
                                var name = new System.Text.StringBuilder(128);
                                if (!GetVolumeNameForVolumeMountPoint(path, name, name.Capacity))
                                    throw new IOException("A USB volume changed while Windows was preparing it.");
                                paths.Add(name.ToString().TrimEnd('\u005c'));
                            }
                        }
                    }
            return paths;
        }

        private static void LockVolumes(int disk, List<SafeFileHandle> locks)
        {
            foreach (string path in VolumePaths(disk))
            {
                SafeFileHandle volume = Open(path, Read | Write);
                locks.Add(volume);
                var extents = new byte[32];
                Apply(volume, VolumeExtents, extents, "Could not confirm the USB volume's disk number.");
                if (BitConverter.ToUInt32(extents, 0) != 1 || BitConverter.ToInt32(extents, 8) != disk)
                    throw new IOException("One of the USB volumes is backed by a different physical disk.");
                Apply(volume, LockVolume, null, "Close all files and Explorer windows using the USB, then retry.");
            }
            foreach (var volume in locks)
                Apply(volume, DismountVolume, null, "Windows could not dismount a volume on the selected USB.");
        }

        private static void CopyImage(Stream image, Stream target, long count, Action<long> progress)
        {
            byte[] chunk = new byte[BufferSize];
            long remaining = count;
            while (remaining > 0)
            {
                int block = (int)Math.Min(chunk.Length, remaining);
                int filled = 0;
                while (filled < block)
                {
                    int read = image.Read(chunk, filled, block - filled);
                    if (read == 0)
                        throw new EndOfStreamException("The image ended unexpectedly.");
                    filled += read;
                }
                target.Write(chunk, 0, block);
                remaining -= block;
                progress(count - remaining);
            }
        }

        internal static void WriteImage(string imagePath, string expectedText, UsbDisk selected,
            Action<int, string> update)
        {
            string expected = NormalizeChecksum(expectedText);
            using (var image = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                                              BufferSize, FileOptions.SequentialScan))
            {
                ValidateLayout(image);
                long length = image.Length;
                if (length > selected.Length - BufferSize)
                    throw new IOException("The USB needs enough capacity for the image plus 1 MiB.");
                if (Digest(image, length, bytes => update((int)(20.0 * bytes / length), "Checking SHA-256")) != expected)
                    throw new InvalidDataException("The image does not match the supplied SHA-256.");
                image.Position = 0;
                Recheck(selected);
                var volumes = new List<SafeFileHandle>();
                try
                {
                    using (var physical = Open(@"\\.\PhysicalDrive" + selected.Number, Read | Write))
                    {
                        var identity = new byte[12];
                        Apply(physical, DiskDeviceNumber, identity, "Could not identify the open USB device.");
                        var capacity = new byte[8];
                        Apply(physical, DiskLength, capacity, "Could not check the USB capacity.");
                        if (BitConverter.ToInt32(identity, 4) != selected.Number ||
                            BitConverter.ToInt64(capacity, 0) != selected.Length)
                            throw new IOException("The open device does not match the selected USB.");
                        LockVolumes(selected.Number, volumes);
                        Recheck(selected);
                        using (var target = new FileStream(physical, FileAccess.ReadWrite, BufferSize))
                        {
                            target.Position = selected.Length - BufferSize;
                            target.Write(new byte[BufferSize], 0, BufferSize);
                            target.Flush(true);
                            target.Position = 0;
                            CopyImage(image, target, length,
                                bytes => update(20 + (int)(50.0 * bytes / length), "Writing rAzibu"));
                            target.Flush(true);
                            target.Position = 0;
                            string written = Digest(target, length,
                                bytes => update(70 + (int)(30.0 * bytes / length), "Reading back and verifying"));
                            if (written != expected)
                                throw new IOException("Read-back verification failed. Rewrite the USB before booting it.");
                        }
                    }
                }
                finally
                {
                    foreach (var volume in volumes)
                        volume.Dispose();
                }
            }
        }

        internal static int SelfTest()
        {
            byte[] data = new byte[32 * BufferSize];
            data[450] = 0xef;
            Buffer.BlockCopy(BitConverter.GetBytes(2048), 0, data, 454, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(data.Length / 512 - 2048), 0, data, 458, 4);
            data[510] = 0x55;
            data[511] = 0xaa;
            data[data.Length - 1] = 0x83;
            using (var source = new MemoryStream(data))
            using (var copy = new MemoryStream())
            {
                ValidateLayout(source);
                string expected = Digest(source, data.Length, _ => {});
                if (expected != NormalizeChecksum(expected.ToUpperInvariant() + "  image.img"))
                    return 1;
                source.Position = 0;
                CopyImage(source, copy, data.Length, _ => {});
                copy.Position = 0;
                if (Digest(copy, data.Length, _ => {}) != expected)
                    return 2;
                var truncated = new MemoryStream(data, 0, data.Length - 1);
                try { ValidateLayout(truncated); return 3; }
                catch (InvalidDataException) { truncated.Dispose(); }
                data[450] = 0x07;
                source.Position = 0;
                try { ValidateLayout(source); return 4; }
                catch (InvalidDataException) {}
                try { NormalizeChecksum("wrong"); return 5; }
                catch (InvalidDataException) {}
            }
            return 0;
        }
    }
}

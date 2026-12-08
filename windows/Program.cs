using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Razibu.UsbCreator
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--self-test")
                return DiskWriter.SelfTest();

            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(Application.ExecutablePath)
                        {
                            Verb = "runas",
                            UseShellExecute = true
                        });
                        return 0;
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                        MessageBox.Show("Windows administrator access is required to write boot media.",
                            "rAzibu USB Creator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return 1;
                    }
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new CreatorWindow());
            return 0;
        }
    }

    internal sealed class CreatorWindow : Form
    {
        private readonly ComboBox devices = new ComboBox();
        private readonly TextBox imagePath = new TextBox();
        private readonly TextBox checksum = new TextBox();
        private readonly Button browse = new Button();
        private readonly Button scan = new Button();
        private readonly Button write = new Button();
        private readonly ProgressBar progress = new ProgressBar();
        private readonly Label status = new Label();
        private bool working;

        internal CreatorWindow()
        {
            Text = "rAzibu USB Creator";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(610, 428);
            MinimumSize = new Size(610, 470);
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10.0f);
            BackColor = Color.FromArgb(19, 31, 43);
            ForeColor = Color.FromArgb(227, 239, 235);

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(26, 20, 26, 20),
                ColumnCount = 2, RowCount = 11
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            var title = new Label {
                Text = "Create a rAzibu live USB",
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.FromArgb(155, 234, 193),
                AutoSize = true,
                Margin = new Padding(3, 0, 3, 14)
            };
            AddWide(grid, title, 0);
            AddWide(grid, Section("rAzibu Live image (.img)"), 1);
            imagePath.ReadOnly = true;
            imagePath.Dock = DockStyle.Fill;
            imagePath.AccessibleName = "rAzibu Live image";
            grid.Controls.Add(imagePath, 0, 2);
            StyleButton(browse, "Browse…");
            grid.Controls.Add(browse, 1, 2);
            AddWide(grid, Section("Image SHA-256"), 3);
            checksum.Dock = DockStyle.Fill;
            checksum.MaxLength = 255;
            checksum.AccessibleName = "Image SHA-256";
            AddWide(grid, checksum, 4);
            AddWide(grid, Section("Choose the USB disk to erase"), 5);
            devices.DropDownStyle = ComboBoxStyle.DropDownList;
            devices.Dock = DockStyle.Fill;
            devices.AccessibleName = "USB destination disk";
            grid.Controls.Add(devices, 0, 6);
            StyleButton(scan, "Refresh");
            grid.Controls.Add(scan, 1, 6);
            var notice = Section("Writing the image erases the selected drive’s partition layout.");
            notice.ForeColor = Color.FromArgb(255, 200, 163);
            AddWide(grid, notice, 7);
            StyleButton(write, "Write and verify");
            write.BackColor = Color.FromArgb(136, 223, 181);
            write.ForeColor = Color.FromArgb(17, 41, 34);
            write.Dock = DockStyle.None;
            write.Anchor = AnchorStyles.Left;
            write.Width = 180;
            AddWide(grid, write, 8);
            progress.Dock = DockStyle.Fill;
            progress.Height = 15;
            progress.Margin = new Padding(3, 10, 3, 4);
            AddWide(grid, progress, 9);
            status.AutoSize = true;
            status.MaximumSize = new Size(530, 0);
            AddWide(grid, status, 10);
            Controls.Add(grid);

            browse.Click += delegate { ChooseImage(); };
            scan.Click += async delegate { await Scan(); };
            devices.SelectedIndexChanged += delegate { UpdateButtons(); };
            checksum.TextChanged += delegate { UpdateButtons(); };
            write.Click += async delegate { await Write(); };
            Shown += async delegate { await Scan(); };
            FormClosing += delegate(object sender, FormClosingEventArgs eventArgs)
            {
                if (working)
                    eventArgs.Cancel = true;
            };
            UpdateButtons();
        }

        private static void AddWide(TableLayoutPanel table, Control control, int row)
        {
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        private static Label Section(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 10, 3, 4) };
        }

        private static void StyleButton(Button button, string label)
        {
            button.Text = label;
            button.Height = 30;
            button.Dock = DockStyle.Fill;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Color.FromArgb(69, 100, 107);
            button.BackColor = Color.FromArgb(34, 54, 70);
        }

        private void UpdateButtons()
        {
            browse.Enabled = scan.Enabled = devices.Enabled = checksum.Enabled = !working;
            write.Enabled = !working && devices.SelectedItem is UsbDisk &&
                imagePath.Text.Length != 0 && checksum.Text.Trim().Length >= 64;
        }

        private void ChooseImage()
        {
            using (var choose = new OpenFileDialog { Filter = "rAzibu live disk image (*.img)|*.img", CheckFileExists = true })
            {
                if (choose.ShowDialog(this) != DialogResult.OK)
                    return;
                imagePath.Text = choose.FileName;
                checksum.Clear();
                string sidecar = choose.FileName + ".sha256";
                try
                {
                    if (File.Exists(sidecar) && new FileInfo(sidecar).Length <= 1024)
                        checksum.Text = File.ReadAllText(sidecar).Trim();
                }
                catch (IOException)
                {
                    status.Text = "Enter the SHA-256 from the release manually.";
                }
                UpdateButtons();
            }
        }

        private async Task Scan()
        {
            working = true;
            UpdateButtons();
            try
            {
                var matches = await Task.Run(() => DiskWriter.Scan());
                devices.Items.Clear();
                foreach (var disk in matches)
                    devices.Items.Add(disk);
                status.Text = matches.Count == 0
                    ? "No eligible USB drives detected. Plug one in and select Refresh."
                    : "Select a USB drive to continue.";
            }
            catch (Exception error)
            {
                devices.Items.Clear();
                status.Text = "Drive scan failed. " + error.Message;
            }
            finally
            {
                working = false;
                UpdateButtons();
            }
        }

        private async Task Write()
        {
            var disk = devices.SelectedItem as UsbDisk;
            if (working || disk == null)
                return;
            string path = imagePath.Text;
            string hash = checksum.Text;
            if (MessageBox.Show(this, "Erase " + disk + " and write rAzibu Live?\n\n" +
                "The existing partitions on that drive will be overwritten.",
                "Confirm USB destination", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            working = true;
            UpdateButtons();
            progress.Value = 0;
            status.Text = "Checking image and destination…";
            long lastUpdate = 0;
            try
            {
                await Task.Run(() => DiskWriter.WriteImage(path, hash, disk, (percent, stage) =>
                {
                    long now = Stopwatch.GetTimestamp();
                    if (now - lastUpdate < Stopwatch.Frequency / 8 && percent != 100)
                        return;
                    lastUpdate = now;
                    BeginInvoke(new Action(() =>
                    {
                        progress.Value = percent;
                        status.Text = stage + "…";
                    }));
                }));
                progress.Value = 100;
                status.Text = "Verified. Safely eject the USB and select it in your PC’s UEFI boot menu.";
                devices.Items.Clear();
            }
            catch (Exception error)
            {
                status.Text = error.Message;
            }
            finally
            {
                working = false;
                UpdateButtons();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;
using DosBoxMultiplayer.Core;
using DosBoxMultiplayer.Network;

namespace DosBoxMultiplayer.WinForms
{
    internal abstract class EditorDialog : Form
    {
        private readonly TableLayoutPanel table;
        private int row;

        protected EditorDialog(string title)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(520, 360);
            Size = new Size(650, 540);
            table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.AutoScroll = true;
            table.ColumnCount = 2;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(table);
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Bottom;
            buttons.Height = 42;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.DialogResult = DialogResult.Cancel;
            Button ok = new Button();
            ok.Text = "OK";
            ok.Click += delegate { try { Save(); DialogResult = DialogResult.OK; Close(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); } };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected TextBox Field(string label, string value, bool multiline, Control picker = null)
        {
            Label caption = new Label();
            caption.Text = label;
            caption.AutoSize = true;
            caption.Anchor = AnchorStyles.Left;
            TextBox box = new TextBox();
            box.Text = value ?? "";
            box.Dock = DockStyle.Fill;
            box.Multiline = multiline;
            if (multiline) { box.ScrollBars = ScrollBars.Vertical; box.AcceptsReturn = true; box.Height = 65; }
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, multiline ? 72 : 32));
            table.Controls.Add(caption, 0, row);
            if (picker == null)
                table.Controls.Add(box, 1, row);
            else
            {
                TableLayoutPanel field = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
                field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                field.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
                field.Controls.Add(box, 0, 0);
                field.Controls.Add(picker, 1, 0);
                table.Controls.Add(field, 1, row);
            }
            row++;
            return box;
        }

        protected abstract void Save();
        protected static string[] Lines(TextBox box)
        {
            List<string> lines = new List<string>();
            foreach (string line in box.Lines) if (line.Trim().Length != 0) lines.Add(line.Trim());
            return lines.ToArray();
        }
    }

    internal sealed class SettingsDialog : EditorDialog
    {
        private readonly LauncherSettings settings;
        private readonly TextBox dosbox, config, discovery, ipx, adapter, logs;
        public SettingsDialog(LauncherSettings value) : base("Settings")
        {
            settings = value;
            dosbox = Field("DOSBox executable", value.DosBoxPath, false);
            config = Field("Base config (optional)", value.BaseConfigPath, false);
            discovery = Field("Discovery UDP port", value.DiscoveryPort.ToString(), false);
            ipx = Field("Default IPX UDP port", value.IpxPort.ToString(), false);
            adapter = Field("Adapter IPv4 (optional)", value.AdapterAddress, false);
            logs = Field("Log directory (optional)", value.LogDirectory, false);
        }
        protected override void Save()
        {
            int d, p;
            if (!Int32.TryParse(discovery.Text, out d) || !Int32.TryParse(ipx.Text, out p))
                throw new ArgumentException("Ports must be numbers.");
            LauncherSettings updated = new LauncherSettings();
            updated.DosBoxPath = dosbox.Text.Trim();
            updated.BaseConfigPath = config.Text.Trim();
            updated.DiscoveryPort = d;
            updated.IpxPort = p;
            updated.AdapterAddress = adapter.Text.Trim();
            updated.LogDirectory = logs.Text.Trim();
            Validation.ValidateSettings(updated);
            settings.DosBoxPath = updated.DosBoxPath;
            settings.BaseConfigPath = updated.BaseConfigPath;
            settings.DiscoveryPort = updated.DiscoveryPort;
            settings.IpxPort = updated.IpxPort;
            settings.AdapterAddress = updated.AdapterAddress;
            settings.LogDirectory = updated.LogDirectory;
        }
    }

    internal sealed class ProfileDialog : EditorDialog
    {
        private readonly GameProfile profile;
        private readonly TextBox id, title, version, path, single, host, client, setup, dosBoxOptions;
        private readonly CheckBox autoExit;
        private readonly GameLibrary library;
        public ProfileDialog(GameProfile value, GameLibrary library) : base("Edit game")
        {
            profile = value;
            this.library = library;
            id = Field("Shared game ID", value.Id, false);
            title = Field("Title", value.Title, false);
            version = Field("Version label", value.GameVersion, false);
            path = Field("Folder under games", value.InstallDirectory, false);
            single = CommandField("Single-player commands", value.SinglePlayerCommands);
            host = CommandField("Host commands", value.HostCommands);
            client = CommandField("Client commands", value.ClientCommands);
            setup = CommandField("Setup commands", value.SetupCommands);
            dosBoxOptions = Field("DOSBox options (INI)", value.DosBoxOptions, true);
            autoExit = new CheckBox();
            autoExit.Text = "Exit DOSBox after commands";
            autoExit.Checked = value.AutoExit;
            autoExit.Dock = DockStyle.Bottom;
            Controls.Add(autoExit);
        }

        private TextBox CommandField(string label, string[] commands)
        {
            const string prompt = "Add executable...";
            ComboBox picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top,
                DropDownWidth = 270, AccessibleName = label + " executable picker" };
            picker.Items.Add(prompt);
            picker.SelectedIndex = 0;
            TextBox box = Field(label, String.Join(Environment.NewLine, commands ?? new string[0]), true, picker);
            picker.DropDown += delegate {
                picker.Items.Clear();
                picker.Items.Add(prompt);
                picker.SelectedIndex = 0;
                try
                {
                    List<string> executables = library.GetExecutables(path.Text.Trim());
                    if (executables.Count == 0) picker.Items[0] = "No executables found";
                    else picker.Items.AddRange(executables.ToArray());
                }
                catch (ArgumentException ex) { ShowPickerError(picker, ex.Message); }
                catch (System.IO.IOException ex) { ShowPickerError(picker, ex.Message); }
                catch (UnauthorizedAccessException ex) { ShowPickerError(picker, ex.Message); }
            };
            picker.SelectionChangeCommitted += delegate {
                if (picker.SelectedIndex <= 0) return;
                string executable = (string)picker.SelectedItem;
                if (box.TextLength > 0 && !box.Text.EndsWith("\n", StringComparison.Ordinal))
                    box.AppendText(Environment.NewLine);
                box.AppendText(String.Join(Environment.NewLine, GameLibrary.ExecutableCommands(executable)));
                picker.SelectedIndex = 0;
            };
            return box;
        }

        private void ShowPickerError(ComboBox picker, string message)
        {
            picker.DroppedDown = false;
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        protected override void Save()
        {
            GameProfile updated = new GameProfile();
            updated.RecordId = profile.RecordId;
            updated.Id = id.Text.Trim();
            updated.Title = title.Text.Trim();
            updated.GameVersion = version.Text.Trim();
            updated.InstallDirectory = path.Text.Trim();
            updated.Protocol = "Ipx";
            updated.SinglePlayerCommands = Lines(single);
            updated.HostCommands = Lines(host);
            updated.ClientCommands = Lines(client);
            updated.SetupCommands = Lines(setup);
            updated.DosBoxOptions = dosBoxOptions.Text;
            updated.AutoExit = autoExit.Checked;
            Validation.ValidateProfile(updated);
            profile.Id = updated.Id;
            profile.Title = updated.Title;
            profile.GameVersion = updated.GameVersion;
            profile.InstallDirectory = updated.InstallDirectory;
            profile.Protocol = updated.Protocol;
            profile.SinglePlayerCommands = updated.SinglePlayerCommands;
            profile.HostCommands = updated.HostCommands;
            profile.ClientCommands = updated.ClientCommands;
            profile.SetupCommands = updated.SetupCommands;
            profile.DosBoxOptions = updated.DosBoxOptions;
            profile.AutoExit = updated.AutoExit;
        }
    }

    internal sealed class ConnectionDialog : EditorDialog
    {
        private readonly TextBox address, port, room, hostName;
        private readonly bool hosting;
        public string Address { get; private set; }
        public int Port { get; private set; }
        public string Room { get; private set; }
        public string HostName { get; private set; }
        public ConnectionDialog(bool host, int defaultPort) : base(host ? "Host game" : "Join by IP")
        {
            hosting = host;
            if (host)
            {
                hostName = Field("Host name", Environment.UserName, false);
                List<string> addresses = new List<string>();
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                    if (nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                        foreach (UnicastIPAddressInformation ip in nic.GetIPProperties().UnicastAddresses)
                            if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                                addresses.Add(ip.Address.ToString());
                Field("Local IPv4 addresses", String.Join(", ", addresses.ToArray()), false).ReadOnly = true;
                room = Field("Room title (optional)", "", false);
            }
            else address = Field("IPv4 address or host", "", false);
            port = Field("IPX UDP port", defaultPort.ToString(), false);
        }
        protected override void Save()
        {
            int p;
            if (!Int32.TryParse(port.Text, out p) || p < 1024 || p > 65535)
                throw new ArgumentException("Enter a UDP port from 1024 to 65535.");
            Port = p;
            if (hosting)
            {
                HostName = hostName.Text.Trim();
                if (!DiscoveryService.IsValidLabel(HostName, true)) throw new ArgumentException("Host name must contain 1 to 80 valid characters without control or formatting characters.");
                Room = room.Text.Trim();
                if (!DiscoveryService.IsValidLabel(Room, false)) throw new ArgumentException("Room title must contain at most 80 valid characters without control or formatting characters.");
            }
            else
            {
                Address = address.Text.Trim();
                if (Address.Length == 0 || Address.Length > 253) throw new ArgumentException("Enter a valid IPv4 address or host name.");
                foreach (char c in Address) if (!(Char.IsLetterOrDigit(c) || c == '.' || c == '-')) throw new ArgumentException("Enter a valid IPv4 address or host name.");
            }
        }
    }
}

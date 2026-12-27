using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using DosBoxMultiplayer.Core;
using DosBoxMultiplayer.DosBox;
using DosBoxMultiplayer.Network;

namespace DosBoxMultiplayer.WinForms
{
    internal sealed class MainForm : Form
    {
        private readonly DataStore store;
        private LauncherSettings settings;
        private DiscoveryService discovery;
        private readonly LaunchCoordinator launcher;
        private readonly ListBox games = new ListBox();
        private readonly ListView sessions = new ListView();
        private readonly Label details = new Label();
        private readonly PictureBox screenshot = new PictureBox();
        private readonly ToolStripStatusLabel status = new ToolStripStatusLabel();
        private readonly Timer hostTimer = new Timer();
        private Button stopButton;
        private bool hosting;
        private SessionInfo pendingHost;
        private bool starting;
        private bool closing;
        private bool discoveryErrorShown;

        public MainForm(DataStore dataStore)
        {
            store = dataStore;
            settings = store.LoadSettings();
            launcher = new LaunchCoordinator(store.Root, AppDomain.CurrentDomain.BaseDirectory, store.Games);
            launcher.Exited += LauncherExited;
            Text = "DOSBox Multiplayer Launcher";
            MinimumSize = new Size(740, 540);
            Size = new Size(900, 680);
            StartPosition = FormStartPosition.CenterScreen;
            BuildLayout();
            hostTimer.Interval = 2000;
            hostTimer.Tick += HostTimerTick;
            ReloadProfiles();
            StartDiscovery();
            FormClosing += OnClosing;
        }

        private void BuildLayout()
        {
            MenuStrip menu = new MenuStrip();
            ToolStripMenuItem file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add("E&xit", null, delegate { Close(); });
            ToolStripMenuItem gameMenu = new ToolStripMenuItem("&Games");
            gameMenu.DropDownItems.Add("&Add", null, delegate { AddGame(); });
            gameMenu.DropDownItems.Add("&Edit", null, delegate { EditGame(); });
            gameMenu.DropDownItems.Add("&Remove", null, delegate { RemoveGame(); });
            gameMenu.DropDownItems.Add("&Import template...", null, delegate { ImportGame(); });
            gameMenu.DropDownItems.Add("&Scan games folder", null, delegate { ScanGames(); });
            ToolStripMenuItem networkMenu = new ToolStripMenuItem("&Network");
            networkMenu.DropDownItems.Add("&Refresh", null, delegate { RefreshSessions(); });
            networkMenu.DropDownItems.Add("Join by &IP...", null, delegate { JoinManual(); });
            ToolStripMenuItem settingsMenu = new ToolStripMenuItem("&Settings", null, delegate { EditSettings(); });
            ToolStripMenuItem help = new ToolStripMenuItem("&Help", null, delegate {
                MessageBox.Show(this, "Use a trusted LAN. Allow the discovery and IPX UDP ports in your firewall. Availability does not guarantee game readiness. Start or join the match within the game. If discovery is blocked, try Join by IP and check the host, ports, firewall and game version.", "Help");
            });
            menu.Items.AddRange(new ToolStripItem[] { file, gameMenu, networkMenu, settingsMenu, help });
            MainMenuStrip = menu;
            Controls.Add(menu);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 2;
            layout.RowCount = 2;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
            GroupBox gameGroup = new GroupBox();
            gameGroup.Text = "Installed games";
            gameGroup.Dock = DockStyle.Fill;
            games.Dock = DockStyle.Fill;
            games.SelectedIndexChanged += delegate { UpdateDetails(); };
            gameGroup.Controls.Add(games);
            gameGroup.Controls.Add(Buttons(new string[] { "Add", "Edit", "Remove", "Import..." },
                new EventHandler[] { delegate { AddGame(); }, delegate { EditGame(); }, delegate { RemoveGame(); }, delegate { ImportGame(); } }));
            layout.Controls.Add(gameGroup, 0, 0);

            GroupBox detailGroup = new GroupBox();
            detailGroup.Text = "Selected game";
            detailGroup.Dock = DockStyle.Fill;
            TableLayoutPanel detailContent = new TableLayoutPanel();
            detailContent.Dock = DockStyle.Fill;
            detailContent.RowCount = 2;
            detailContent.ColumnCount = 1;
            detailContent.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            detailContent.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            details.Dock = DockStyle.Fill;
            details.Padding = new Padding(8);
            screenshot.Dock = DockStyle.Fill;
            screenshot.SizeMode = PictureBoxSizeMode.Zoom;
            detailContent.Controls.Add(details, 0, 0);
            detailContent.Controls.Add(screenshot, 0, 1);
            detailGroup.Controls.Add(detailContent);
            FlowLayoutPanel gameButtons = Buttons(new string[] { "Single-player", "Setup", "Host...", "Join...", "Stop session" },
                new EventHandler[] { delegate { StartSelected(LaunchMode.SinglePlayer, null, 0, null, null); },
                    delegate { StartSelected(LaunchMode.Setup, null, 0, null, null); }, delegate { HostGame(); },
                    delegate { if (sessions.SelectedItems.Count == 0) JoinManual(); else JoinSelected(); }, delegate { StopGame(); } });
            stopButton = (Button)gameButtons.Controls[4];
            stopButton.Enabled = false;
            detailGroup.Controls.Add(gameButtons);
            layout.Controls.Add(detailGroup, 1, 0);

            GroupBox sessionGroup = new GroupBox();
            sessionGroup.Text = "Available LAN sessions (advertised, not verified ready)";
            sessionGroup.Dock = DockStyle.Fill;
            sessions.Dock = DockStyle.Fill;
            sessions.View = System.Windows.Forms.View.Details;
            sessions.FullRowSelect = true;
            sessions.MultiSelect = false;
            sessions.Columns.Add("Game ID", 170);
            sessions.Columns.Add("Room", 130);
            sessions.Columns.Add("Host", 120);
            sessions.Columns.Add("Address", 120);
            sessions.Columns.Add("Port", 65);
            sessions.DoubleClick += delegate { JoinSelected(); };
            sessionGroup.Controls.Add(sessions);
            sessionGroup.Controls.Add(Buttons(new string[] { "Refresh", "Join by IP...", "Join selected" },
                new EventHandler[] { delegate { RefreshSessions(); }, delegate { JoinManual(); }, delegate { JoinSelected(); } }));
            layout.Controls.Add(sessionGroup, 0, 1);
            layout.SetColumnSpan(sessionGroup, 2);
            Controls.Add(layout);
            layout.BringToFront();
            StatusStrip strip = new StatusStrip();
            strip.Items.Add(status);
            Controls.Add(strip);
            strip.BringToFront();
            menu.BringToFront();
        }

        private static FlowLayoutPanel Buttons(string[] labels, EventHandler[] actions)
        {
            FlowLayoutPanel panel = new FlowLayoutPanel();
            panel.Dock = DockStyle.Bottom;
            panel.AutoSize = true;
            panel.WrapContents = true;
            for (int i = 0; i < labels.Length; i++)
            {
                Button button = new Button();
                button.Text = labels[i];
                button.AutoSize = true;
                button.Click += actions[i];
                panel.Controls.Add(button);
            }
            return panel;
        }

        private GameProfile SelectedProfile
        {
            get { ProfileItem item = games.SelectedItem as ProfileItem; return item == null ? null : item.Profile; }
        }
        private sealed class ProfileItem
        {
            public GameProfile Profile;
            public override string ToString() { return Profile.Title + (String.IsNullOrEmpty(Profile.GameVersion) ? "" : " (" + Profile.GameVersion + ")"); }
        }
        private void ReloadProfiles()
        {
            games.Items.Clear();
            foreach (GameProfile p in store.LoadProfiles()) games.Items.Add(new ProfileItem { Profile = p });
            if (games.Items.Count > 0) games.SelectedIndex = 0;
            UpdateDetails();
        }
        private void UpdateDetails()
        {
            GameProfile p = SelectedProfile;
            details.Text = p == null ? "Scan the games folder, or add or import a profile." :
                p.Title + "\r\nID: " + p.Id + "\r\nVersion: " + p.GameVersion + "\r\nFolder: " + p.InstallDirectory +
                "\r\n\r\nNetwork play may require configuring the game itself.";
            Image previous = screenshot.Image;
            screenshot.Image = null;
            if (previous != null) previous.Dispose();
            if (p == null) return;
            string path = Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots"), p.Id + ".png");
            if (!File.Exists(path)) return;
            try
            {
                using (Image image = Image.FromFile(path))
                    screenshot.Image = new Bitmap(image);
            }
            catch (IOException ex) { ShowError(ex); }
            catch (UnauthorizedAccessException ex) { ShowError(ex); }
            catch (ArgumentException ex) { ShowError(ex); }
            catch (OutOfMemoryException ex) { ShowError(new InvalidDataException("Could not load screenshot: " + path, ex)); }
        }
        private bool Idle()
        {
            if (!starting && !launcher.IsRunning) return true;
            MessageBox.Show(this, "Stop the current DOSBox run before starting or changing settings.", Text);
            return false;
        }
        private void AddGame()
        {
            if (!Idle()) return;
            GameProfile profile = new GameProfile();
            profile.RecordId = Guid.NewGuid().ToString();
            profile.Protocol = "Ipx";
            using (ProfileDialog dialog = new ProfileDialog(profile, store.Games))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    RunAction(delegate { store.SaveProfile(profile); ReloadProfiles(); });
        }
        private void EditGame()
        {
            if (!Idle()) return;
            GameProfile profile = SelectedProfile;
            if (profile == null) { MessageBox.Show(this, "Select a game first."); return; }
            using (ProfileDialog dialog = new ProfileDialog(profile, store.Games))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    RunAction(delegate { store.SaveProfile(profile); ReloadProfiles(); });
        }
        private void RemoveGame()
        {
            if (!Idle()) return;
            GameProfile profile = SelectedProfile;
            if (profile == null) { MessageBox.Show(this, "Select a game first."); return; }
            if (MessageBox.Show(this, "Remove this local profile? Game files will not be deleted.", Text, MessageBoxButtons.YesNo) == DialogResult.Yes)
                RunAction(delegate { store.DeleteProfile(profile); ReloadProfiles(); });
        }
        private void ImportGame()
        {
            if (!Idle()) return;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Import a profile template (review it before launching)";
                dialog.Filter = "XML profiles (*.xml)|*.xml";
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "templates");
                if (Directory.Exists(path)) dialog.InitialDirectory = path;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    RunAction(delegate {
                        GameProfile profile = store.ReadTemplate(dialog.FileName);
                        MessageBox.Show(this, "Review the imported commands and enter the game's folder name under games before saving.", Text);
                        using (ProfileDialog editor = new ProfileDialog(profile, store.Games))
                            if (editor.ShowDialog(this) == DialogResult.OK) { store.SaveProfile(profile); ReloadProfiles(); }
                    });
            }
        }
        private void ScanGames()
        {
            if (!Idle()) return;
            RunAction(delegate {
                int added = store.ScanGames();
                ReloadProfiles();
                status.Text = added == 0 ? "No new game folders found." :
                    String.Format("Added {0} profile(s). Review the guessed commands before launching.", added);
            });
        }
        private void EditSettings()
        {
            if (!Idle()) return;
            LauncherSettings updated = new LauncherSettings();
            updated.DosBoxPath = settings.DosBoxPath;
            updated.BaseConfigPath = settings.BaseConfigPath;
            updated.DiscoveryPort = settings.DiscoveryPort;
            updated.IpxPort = settings.IpxPort;
            updated.AdapterAddress = settings.AdapterAddress;
            updated.LogDirectory = settings.LogDirectory;
            using (SettingsDialog dialog = new SettingsDialog(updated))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    RunAction(delegate { store.SaveSettings(updated); settings = updated; StartDiscovery(); });
        }
        private void StartDiscovery()
        {
            if (discovery != null) { discovery.SessionsChanged -= SessionsChanged; discovery.Error -= DiscoveryError; discovery.Dispose(); discovery = null; }
            sessions.Items.Clear();
            discoveryErrorShown = false;
            try
            {
                discovery = new DiscoveryService(settings.DiscoveryPort, settings.AdapterAddress);
                discovery.SessionsChanged += SessionsChanged;
                discovery.Error += DiscoveryError;
                discovery.Start();
                status.Text = "LAN discovery active. Manual join is also available.";
            }
            catch (Exception ex)
            {
                if (discovery != null) { discovery.Dispose(); discovery = null; }
                status.Text = "Discovery unavailable; manual join is available.";
                ShowError(new InvalidOperationException("Could not start LAN discovery. Check the discovery port and adapter; only one launcher per PC is supported. " + ex.Message, ex));
            }
        }
        private void SessionsChanged(object sender, EventArgs e)
        {
            if (closing || !IsHandleCreated || IsDisposed) return;
            try { BeginInvoke((MethodInvoker)UpdateSessions); } catch (InvalidOperationException) { }
        }
        private void DiscoveryError(object sender, DiscoveryErrorEventArgs e)
        {
            if (closing || !IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    if (closing) return;
                    status.Text = "LAN discovery error: " + e.Exception.Message;
                    if (!discoveryErrorShown) { discoveryErrorShown = true; ShowError(e.Exception); }
                });
            }
            catch (InvalidOperationException) { }
        }
        private void UpdateSessions()
        {
            if (closing || discovery == null) return;
            List<SessionInfo> snapshot = discovery.GetSessions();
            SessionInfo selected = sessions.SelectedItems.Count == 0 ? null : sessions.SelectedItems[0].Tag as SessionInfo;
            sessions.BeginUpdate();
            sessions.Items.Clear();
            foreach (SessionInfo session in snapshot)
            {
                ListViewItem item = new ListViewItem(session.GameId);
                item.SubItems.Add(session.RoomName);
                item.SubItems.Add(session.HostName);
                item.SubItems.Add(session.Address.ToString());
                item.SubItems.Add(session.Port.ToString());
                item.Tag = session;
                sessions.Items.Add(item);
                if (selected != null && selected.SessionId == session.SessionId && selected.Address.Equals(session.Address))
                    item.Selected = true;
            }
            sessions.EndUpdate();
            status.Text = snapshot.Count + " LAN session(s) advertised. Availability does not verify game readiness.";
        }
        private void RefreshSessions() { if (discovery != null) RunAction(delegate { discovery.Refresh(); UpdateSessions(); }); else StartDiscovery(); }
        private void HostGame()
        {
            if (!Idle()) return;
            if (SelectedProfile == null) { MessageBox.Show(this, "Select a game first."); return; }
            if (discovery == null) { MessageBox.Show(this, "Discovery must be running to advertise a host. Check the discovery port and adapter."); return; }
            using (ConnectionDialog dialog = new ConnectionDialog(true, settings.IpxPort))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    StartSelected(LaunchMode.Host, null, dialog.Port, dialog.Room, dialog.HostName);
        }
        private void JoinManual()
        {
            if (!Idle()) return;
            if (SelectedProfile == null) { MessageBox.Show(this, "Select a local game first."); return; }
            using (ConnectionDialog dialog = new ConnectionDialog(false, settings.IpxPort))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    StartSelected(LaunchMode.Client, dialog.Address, dialog.Port, null, null);
        }
        private void JoinSelected()
        {
            if (!Idle()) return;
            if (sessions.SelectedItems.Count == 0) { MessageBox.Show(this, "Select a LAN session first."); return; }
            SessionInfo session = (SessionInfo)sessions.SelectedItems[0].Tag;
            GameProfile profile = SelectedProfile;
            if (profile == null) { MessageBox.Show(this, "Add or select a local game profile first."); return; }
            if (!String.Equals(profile.Id, session.GameId, StringComparison.Ordinal))
            {
                MessageBox.Show(this, "Select or add a local profile with game ID '" + session.GameId + "' before joining.");
                return;
            }
            string local = (profile.GameVersion ?? "").Trim();
            string remote = (session.GameVersion ?? "").Trim();
            if (local.Length == 0 || remote.Length == 0 || !String.Equals(local, remote, StringComparison.OrdinalIgnoreCase))
                if (MessageBox.Show(this, "The local and host version labels differ or are unknown. Compatibility is not verified. Continue?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            StartSelected(LaunchMode.Client, session.Address.ToString(), session.Port, null, null);
        }
        private void StartSelected(LaunchMode mode, string address, int port, string room, string hostName)
        {
            if (!Idle()) return;
            GameProfile profile = SelectedProfile;
            if (profile == null) { MessageBox.Show(this, "Select a local game first."); return; }
            if ((mode == LaunchMode.Host || mode == LaunchMode.Client) && port == settings.DiscoveryPort)
            { MessageBox.Show(this, "The IPX and discovery ports must be different."); return; }
            starting = true;
            status.Text = "Starting DOSBox...";
            BackgroundWorker worker = new BackgroundWorker();
            worker.DoWork += delegate { launcher.Start(settings, profile, mode, address, port); };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                starting = false;
                if (e.Error != null) { ShowError(e.Error); status.Text = "Launch failed."; return; }
                if (!launcher.IsRunning) { status.Text = "DOSBox exited."; return; }
                if (mode == LaunchMode.Host)
                {
                    hosting = true;
                    stopButton.Enabled = true;
                    pendingHost = new SessionInfo { SessionId = Guid.NewGuid(), GameId = profile.Id, GameVersion = profile.GameVersion,
                        HostName = hostName, RoomName = room ?? "", Protocol = "Ipx", Port = port };
                    hostTimer.Start();
                    status.Text = "DOSBox started; waiting briefly before advertising. Verify IPX and start the match in the game.";
                }
                else status.Text = "DOSBox running. Verify connection in DOSBox and the game.";
            };
            worker.RunWorkerAsync();
        }
        private void HostTimerTick(object sender, EventArgs e)
        {
            hostTimer.Stop();
            if (pendingHost == null || !launcher.IsRunning || discovery == null) { pendingHost = null; return; }
            try
            {
                discovery.StartAdvertising(pendingHost);
                status.Text = "Advertising. Verify IPX server and game readiness; availability is not a connection test.";
            }
            catch (Exception ex) { ShowError(ex); status.Text = "DOSBox is running but advertising failed."; }
            pendingHost = null;
        }
        private void LauncherExited(object sender, EventArgs e)
        {
            if (closing || !IsHandleCreated || IsDisposed) return;
            try { BeginInvoke((MethodInvoker)delegate {
                if (starting || launcher.IsRunning) return;
                hosting = false; stopButton.Enabled = false; StopAdvertising(); status.Text = "DOSBox exited.";
            }); }
            catch (InvalidOperationException) { }
        }
        private void StopAdvertising()
        {
            hostTimer.Stop();
            pendingHost = null;
            if (discovery != null) discovery.StopAdvertising();
        }
        private void StopGame()
        {
            if (!hosting) return;
            if (starting) { MessageBox.Show(this, "DOSBox is still starting. Please wait."); return; }
            if (!launcher.IsRunning) return;
            if (MessageBox.Show(this, "Stop advertising and close the DOSBox process started by this launcher?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            RunAction(delegate { StopAdvertising(); launcher.Stop(); hosting = false; stopButton.Enabled = false; status.Text = "Session stopped."; });
        }
        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (starting) { e.Cancel = true; MessageBox.Show(this, "Wait for DOSBox startup to finish before closing."); return; }
            if (launcher.IsRunning && MessageBox.Show(this, "Close the DOSBox process started by this launcher and exit?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) { e.Cancel = true; return; }
            closing = true;
            if (screenshot.Image != null) { screenshot.Image.Dispose(); screenshot.Image = null; }
            try { StopAdvertising(); launcher.Dispose(); if (discovery != null) discovery.Dispose(); }
            catch (Exception ex) { ShowError(ex); }
        }
        private void RunAction(Action action) { try { action(); } catch (Exception ex) { ShowError(ex); } }
        private void ShowError(Exception ex)
        {
            string message = ex.Message;
            try
            {
                string folder = String.IsNullOrEmpty(settings.LogDirectory) ? Path.Combine(store.Root, "logs") : settings.LogDirectory;
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "launcher.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch (Exception logError) { message += "\r\nCould not write the error log: " + logError.Message; }
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

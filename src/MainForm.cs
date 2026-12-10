using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace HdmiViewer
{
    class MainForm : Form
    {
        const int WM_APP = 0x8000;
        const int WM_GRAPHNOTIFY = WM_APP + 1;
        const int WM_DISPLAYCHANGE = 0x7E;
        const int EC_ERRORABORT = 0x03;
        const int EC_DEVICE_LOST = 0x1F;
        const int EC_ERRORABORTEX = 0x45;
        const string GrabberId = "vid_345f&pid_2131";
        const string NoAudioText = "(bez dźwięku)";

        readonly AppSettings settings;
        CaptureEngine engine;
        List<DeviceInfo> videoDevices = new List<DeviceInfo>();
        List<DeviceInfo> audioDevices = new List<DeviceInfo>();
        List<VideoFormat> shownFormats = new List<VideoFormat>();
        string runningVideoPath;
        string runningAudio;
        string lastStartError;

        ToolStrip tool;
        ToolStripComboBox cbVideo, cbFormat, cbAudio;
        ToolStripButton btnMute, btnFull, btnShot;
        ToolStripDropDownButton btnOptions, btnFormatMenu;
        TrackBar volBar;
        VideoPanel panel;
        StatusStrip status;
        ToolStripStatusLabel lblState, lblUsb, lblSignal, lblFormat, lblFps, lblHint;
        SignalInfo pendingSignal;   // nowy sygnał widziany raz – restart po potwierdzeniu w kolejnym odczycie
        int lastFramesDrawn = -1;   // do wykrywania zatrzymania obrazu
        bool videoStalled;
        int statsTick;
        ContextMenuStrip ctxMenu;
        Timer statsTimer, reconnectTimer, cursorTimer;

        readonly List<KeyValuePair<ToolStripMenuItem, Func<bool>>> checks = new List<KeyValuePair<ToolStripMenuItem, Func<bool>>>();
        bool suppressEvents;
        bool fullscreen;
        FormWindowState prevState;
        Rectangle prevBounds;
        bool cursorHidden;
        Point lastMousePos;
        DateTime lastMouseMove = DateTime.Now;
        string reconnectPath;
        bool modalOpen, pendingGraphEvents;
        float dpiScale = 1f;

        public MainForm()
        {
            settings = AppSettings.Load();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = AppTitle(null);
            Size = new Size(1280, 760);
            MinimumSize = new Size(640, 400);
            StartPosition = FormStartPosition.CenterScreen;
            LoadAppIcon();

            using (Graphics g = CreateGraphics()) dpiScale = g.DpiX / 96f;

            BuildUi();
            TopMost = settings.TopMost;
            UpdateChecks();
        }

        /// <summary>Ikona okna z zasobu (app.ico ze wszystkimi rozmiarami – ostra na pasku tytułu i zadań).</summary>
        void LoadAppIcon()
        {
            try
            {
                using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("HdmiViewer.app.ico"))
                {
                    if (s != null) Icon = new Icon(s);
                }
            }
            catch
            {
            }
        }

        int S(int px)
        {
            return (int)Math.Round(px * dpiScale);
        }

        static string AppTitle(string device)
        {
            string t = AppInfo.Name + " " + AppInfo.Version;
            return string.IsNullOrEmpty(device) ? t : t + " – " + device;
        }

        // ==============================================================
        // Budowa UI
        // ==============================================================
        void BuildUi()
        {
            // Panel wideo - dodany jako pierwszy, wypełnia resztę.
            panel = new VideoPanel();
            panel.Dock = DockStyle.Fill;
            panel.Message = "Wyszukiwanie urządzeń…";
            panel.MouseDoubleClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ToggleFullscreen();
            };
            panel.MouseWheel += delegate (object s, MouseEventArgs e) { ChangeVolume(e.Delta > 0 ? 5 : -5); };
            panel.MouseMove += OnPanelMouseMove;
            panel.MouseEnter += delegate
            {
                if (Form.ActiveForm == this && !AnyComboDropped()) panel.Focus();
            };
            Controls.Add(panel);

            // Pasek narzędzi
            tool = new ToolStrip();
            tool.RenderMode = ToolStripRenderMode.System;
            tool.GripStyle = ToolStripGripStyle.Hidden;
            tool.Dock = DockStyle.Top;
            tool.Padding = new Padding(S(4), S(2), S(4), S(2));

            cbVideo = MakeCombo(220, 380);
            cbVideo.SelectedIndexChanged += OnVideoChanged;
            cbFormat = MakeCombo(230, 300);
            cbFormat.SelectedIndexChanged += OnFormatChanged;
            cbAudio = MakeCombo(210, 380);
            cbAudio.SelectedIndexChanged += OnAudioChanged;

            // Zębatka obok listy trybów
            btnFormatMenu = new ToolStripDropDownButton("⚙");
            btnFormatMenu.Font = new Font("Segoe UI Symbol", 14f);
            btnFormatMenu.Padding = new Padding(0);
            btnFormatMenu.Margin = new Padding(S(2), 0, S(2), 0);
            btnFormatMenu.ShowDropDownArrow = false;
            btnFormatMenu.AutoToolTip = false;
            btnFormatMenu.ToolTipText = "Ustawienia listy trybów wideo";
            btnFormatMenu.DropDownItems.Add(MakeItem("Pokaż wszystkie tryby wideo", null, ToggleShowAllFormats,
                delegate { return settings.ShowAllFormats; }));
            foreach (ToolStripItem it in btnFormatMenu.DropDownItems) it.Font = Font;
            btnFormatMenu.DropDownOpening += delegate { UpdateChecks(); };

            btnMute = new ToolStripButton("Dźwięk");
            btnMute.ToolTipText = "Wycisz / włącz dźwięk (Ctrl+M)";
            btnMute.Click += delegate { ToggleMute(); };

            volBar = new TrackBar();
            volBar.Minimum = 0;
            volBar.Maximum = 100;
            volBar.TickStyle = TickStyle.None;
            volBar.AutoSize = false;
            volBar.Size = new Size(S(110), S(24));
            volBar.SmallChange = 5;
            volBar.LargeChange = 10;
            volBar.TabStop = false;
            volBar.BackColor = SystemColors.Control;
            volBar.Value = settings.Volume;
            volBar.ValueChanged += delegate
            {
                settings.Volume = volBar.Value;
                ApplyVolume();
            };
            ToolStripControlHost volHost = new ToolStripControlHost(volBar);
            volHost.AutoSize = false;
            volHost.Size = new Size(S(114), S(24));
            volHost.ToolTipText = "Głośność (kółko myszy nad obrazem)";

            btnFull = new ToolStripButton("Pełny ekran");
            btnFull.ToolTipText = "Pełny ekran (F11, dwuklik na obrazie)";
            btnFull.Click += delegate { ToggleFullscreen(); };

            btnShot = new ToolStripButton("Zrzut");
            btnShot.ToolTipText = "Zapisz klatkę jako PNG i skopiuj do schowka (F12)";
            btnShot.Click += delegate { TakeSnapshot(); };

            btnOptions = new ToolStripDropDownButton("Opcje");
            BuildOptionItems(btnOptions.DropDownItems);
            btnOptions.DropDownOpening += delegate { UpdateChecks(); };

            tool.Items.Add(new ToolStripLabel("Wideo:"));
            tool.Items.Add(cbVideo);
            tool.Items.Add(new ToolStripLabel("Format:"));
            tool.Items.Add(cbFormat);
            tool.Items.Add(btnFormatMenu);
            tool.Items.Add(new ToolStripLabel("Audio:"));
            tool.Items.Add(cbAudio);
            tool.Items.Add(new ToolStripSeparator());
            tool.Items.Add(btnMute);
            tool.Items.Add(volHost);
            tool.Items.Add(new ToolStripSeparator());
            tool.Items.Add(btnFull);
            tool.Items.Add(btnShot);
            tool.Items.Add(btnOptions);

            ToolStripDropDownButton btnHelp = new ToolStripDropDownButton("Pomoc");
            btnHelp.DropDownItems.Add(MakeItem("Skróty klawiszowe", null, ShowShortcuts, null));
            btnHelp.DropDownItems.Add(new ToolStripSeparator());
            btnHelp.DropDownItems.Add(MakeItem("O programie…", "F1", ShowAbout, null));
            tool.Items.Add(btnHelp);
            Controls.Add(tool);

            // Pasek stanu
            status = new StatusStrip();
            status.RenderMode = ToolStripRenderMode.System;
            lblState = new ToolStripStatusLabel("Uruchamianie…");
            lblState.Spring = true;
            lblState.TextAlign = ContentAlignment.MiddleLeft;
            lblUsb = MakeStatusLabel();
            lblUsb.ToolTipText = "Połączenie USB grabbera";
            lblSignal = MakeStatusLabel();
            lblSignal.ToolTipText = "Sygnał na wejściu HDMI grabbera";
            lblFormat = MakeStatusLabel();
            lblFormat.ToolTipText = "Format przechwytywania (wyjście grabbera)";
            lblFps = MakeStatusLabel();
            lblHint = MakeStatusLabel();
            lblHint.Text = "F11 pełny ekran · F12 zrzut · Ctrl+M wycisz · F1 pomoc";
            status.Items.Add(lblState);
            status.Items.Add(lblUsb);
            status.Items.Add(lblSignal);
            status.Items.Add(lblFormat);
            status.Items.Add(lblFps);
            status.Items.Add(lblHint);
            Controls.Add(status);

            // Menu kontekstowe na obrazie
            ctxMenu = new ContextMenuStrip();
            BuildOptionItems(ctxMenu.Items);
            ctxMenu.Opening += delegate
            {
                UpdateChecks();
                ShowCursorIfHidden();
            };
            panel.ContextMenuStrip = ctxMenu;

            // Timery
            statsTimer = new Timer();
            statsTimer.Interval = 1000;
            statsTimer.Tick += delegate
            {
                UpdateStats();
                PollSignalIfSafe();
            };

            reconnectTimer = new Timer();
            reconnectTimer.Interval = 2000;
            reconnectTimer.Tick += delegate { ReconnectTick(); };

            cursorTimer = new Timer();
            cursorTimer.Interval = 250;
            cursorTimer.Tick += delegate { CursorTick(); };
        }

        ToolStripComboBox MakeCombo(int width, int dropWidth)
        {
            ToolStripComboBox cb = new ToolStripComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.AutoSize = false;
            cb.Width = S(width);
            cb.DropDownWidth = S(dropWidth);
            cb.FlatStyle = FlatStyle.System;
            return cb;
        }

        static ToolStripStatusLabel MakeStatusLabel()
        {
            ToolStripStatusLabel l = new ToolStripStatusLabel();
            l.BorderSides = ToolStripStatusLabelBorderSides.Left;
            l.BorderStyle = Border3DStyle.Etched;
            return l;
        }

        void BuildOptionItems(ToolStripItemCollection items)
        {
            items.Add(MakeItem("Pełny ekran", "F11", ToggleFullscreen, delegate { return fullscreen; }));
            items.Add(MakeItem("Zrzut klatki", "F12", TakeSnapshot, null));
            items.Add(MakeItem("Wycisz", "Ctrl+M", ToggleMute, delegate { return settings.Mute; }));
            items.Add(MakeItem("Zawsze na wierzchu", "Ctrl+T", ToggleTopMost, delegate { return settings.TopMost; }));
            items.Add(new ToolStripSeparator());
            items.Add(MakeItem("Niskie opóźnienie", null, ToggleLowLatency, delegate { return settings.LowLatency; }));

            ToolStripMenuItem buffer = new ToolStripMenuItem("Bufor dźwięku");
            foreach (int ms in new int[] { 20, 40, 60, 100, 200, 500 })
            {
                int value = ms;
                buffer.DropDownItems.Add(MakeItem(value + " ms", null,
                    delegate { SetAudioBuffer(value); },
                    delegate { return settings.AudioBufferMs == value; }));
            }
            items.Add(buffer);

            items.Add(new ToolStripSeparator());
            items.Add(MakeItem("Ustawienia obrazu urządzenia…", null, ShowDeviceSettings, null));
            items.Add(MakeItem("Odśwież urządzenia", "F5", RefreshDevicesAndRestart, null));
            items.Add(MakeItem("Otwórz folder zrzutów", null, OpenSnapshotFolder, null));
        }

        ToolStripMenuItem MakeItem(string text, string keys, Action action, Func<bool> isChecked)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            if (keys != null) it.ShortcutKeyDisplayString = keys;
            it.Click += delegate { action(); };
            if (isChecked != null) checks.Add(new KeyValuePair<ToolStripMenuItem, Func<bool>>(it, isChecked));
            return it;
        }

        void UpdateChecks()
        {
            foreach (KeyValuePair<ToolStripMenuItem, Func<bool>> p in checks)
                p.Key.Checked = p.Value();
            if (btnMute != null)
            {
                btnMute.Text = settings.Mute ? "Wyciszony" : "Dźwięk";
                btnMute.Checked = settings.Mute;
            }
            if (btnFull != null) btnFull.Checked = fullscreen;
        }

        bool AnyComboDropped()
        {
            return cbVideo.DroppedDown || cbFormat.DroppedDown || cbAudio.DroppedDown;
        }

        void FocusPanelLater()
        {
            BeginInvoke((Action)delegate { if (panel.CanFocus) panel.Focus(); });
        }

        // ==============================================================
        // Cykl życia okna
        // ==============================================================
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            RestoreWindowPlacement();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Update();
            RefreshDevices();
            StartGraph();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveWindowPlacement();
            settings.Save();
            statsTimer.Stop();
            reconnectTimer.Stop();
            cursorTimer.Stop();
            ShowCursorIfHidden();
            StopGraph();
            base.OnFormClosing(e);
        }

        void RestoreWindowPlacement()
        {
            if (settings.WinW >= 200 && settings.WinH >= 150)
            {
                Rectangle r = new Rectangle(settings.WinX, settings.WinY, settings.WinW, settings.WinH);
                foreach (Screen s in Screen.AllScreens)
                {
                    Rectangle i = Rectangle.Intersect(s.WorkingArea, r);
                    if (i.Width >= 100 && i.Height >= 50)
                    {
                        StartPosition = FormStartPosition.Manual;
                        Bounds = r;
                        break;
                    }
                }
            }
            if (settings.Maximized) WindowState = FormWindowState.Maximized;
        }

        void SaveWindowPlacement()
        {
            Rectangle r;
            bool max;
            if (fullscreen)
            {
                r = prevBounds;
                max = prevState == FormWindowState.Maximized;
            }
            else
            {
                r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                max = WindowState == FormWindowState.Maximized;
            }
            if (r.Width > 0 && r.Height > 0)
            {
                settings.WinX = r.X;
                settings.WinY = r.Y;
                settings.WinW = r.Width;
                settings.WinH = r.Height;
            }
            settings.Maximized = max;
        }

        // ==============================================================
        // Urządzenia
        // ==============================================================
        void RefreshDevices()
        {
            try
            {
                videoDevices = DsUtil.GetDevices(DsGuid.CLSID_VideoInputDeviceCategory);
            }
            catch (Exception ex)
            {
                videoDevices = new List<DeviceInfo>();
                lblState.Text = "Błąd wyliczania urządzeń wideo: " + ex.Message;
            }
            try
            {
                audioDevices = DsUtil.GetDevices(DsGuid.CLSID_AudioInputDeviceCategory);
            }
            catch
            {
                audioDevices = new List<DeviceInfo>();
            }

            suppressEvents = true;
            try
            {
                cbVideo.Items.Clear();
                foreach (DeviceInfo d in videoDevices) cbVideo.Items.Add(d.DisplayName);
                int vi = ChooseVideoIndex();
                cbVideo.SelectedIndex = vi;

                cbAudio.Items.Clear();
                cbAudio.Items.Add(NoAudioText);
                foreach (DeviceInfo d in audioDevices) cbAudio.Items.Add(d.DisplayName);
                int ai = ChooseAudioIndex(vi >= 0 ? videoDevices[vi] : null);
                cbAudio.SelectedIndex = ai + 1;
            }
            finally
            {
                suppressEvents = false;
            }
        }

        int ChooseVideoIndex()
        {
            if (!string.IsNullOrEmpty(settings.VideoPath))
            {
                for (int i = 0; i < videoDevices.Count; i++)
                    if (string.Equals(videoDevices[i].DevicePath, settings.VideoPath, StringComparison.OrdinalIgnoreCase)) return i;
            }
            for (int i = 0; i < videoDevices.Count; i++)
                if (videoDevices[i].DevicePath.IndexOf(GrabberId, StringComparison.OrdinalIgnoreCase) >= 0) return i;
            if (!string.IsNullOrEmpty(settings.VideoName))
            {
                for (int i = 0; i < videoDevices.Count; i++)
                    if (videoDevices[i].DisplayName == settings.VideoName) return i;
                for (int i = 0; i < videoDevices.Count; i++)
                    if (videoDevices[i].Name == settings.VideoName) return i;
            }
            return videoDevices.Count > 0 ? 0 : -1;
        }

        /// <returns>indeks w audioDevices albo -1 = bez dźwięku</returns>
        int ChooseAudioIndex(DeviceInfo video)
        {
            string saved = settings.Audio;
            if (saved != null)
            {
                if (saved.Length == 0) return -1; // świadomie bez dźwięku
                for (int i = 0; i < audioDevices.Count; i++)
                    if (audioDevices[i].DisplayName == saved) return i;
                for (int i = 0; i < audioDevices.Count; i++)
                    if (audioDevices[i].Name == saved) return i;
            }
            if (video == null) return -1;

            // Heurystyka: tekst w nawiasie nazwy audio (może być obcięty do 31 znaków) jest prefiksem nazwy wideo,
            // albo nazwa audio zawiera nazwę wideo.
            string vn = video.Name;
            for (int i = 0; i < audioDevices.Count; i++)
            {
                string an = audioDevices[i].Name;
                string p = ParenText(an);
                if (p != null && p.Length >= 4 && vn.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return i;
                if (an.IndexOf(vn, StringComparison.OrdinalIgnoreCase) >= 0) return i;
            }

            // Słabsza reguła: pierwsze słowo w nawiasie == pierwsze słowo nazwy wideo (>= 4 znaki),
            // np. "Cyfrowy interfejs audio (USB2 Digital Audio)" <-> "USB2 Video".
            string vw = FirstWord(vn);
            if (vw.Length >= 4)
            {
                for (int i = 0; i < audioDevices.Count; i++)
                {
                    string p = ParenText(audioDevices[i].Name);
                    if (p != null && string.Equals(FirstWord(p), vw, StringComparison.OrdinalIgnoreCase)) return i;
                }
            }
            return -1;
        }

        static string FirstWord(string s)
        {
            s = s.Trim();
            int i = s.IndexOf(' ');
            return i < 0 ? s : s.Substring(0, i);
        }

        /// <summary>"vid_xxxx&amp;pid_xxxx" z DevicePath albo null.</summary>
        static string UsbVidPid(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath)) return null;
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                devicePath, "vid_[0-9a-f]{4}&pid_[0-9a-f]{4}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        static string ParenText(string s)
        {
            int i = s.IndexOf('(');
            if (i < 0) return null;
            string t = s.Substring(i + 1);
            int j = t.IndexOf(')');
            if (j >= 0) t = t.Substring(0, j);
            return t.Trim();
        }

        DeviceInfo SelectedVideo
        {
            get
            {
                int i = cbVideo.SelectedIndex;
                return i >= 0 && i < videoDevices.Count ? videoDevices[i] : null;
            }
        }

        DeviceInfo SelectedAudio
        {
            get
            {
                int i = cbAudio.SelectedIndex - 1;
                return i >= 0 && i < audioDevices.Count ? audioDevices[i] : null;
            }
        }

        void OnVideoChanged(object sender, EventArgs e)
        {
            if (suppressEvents) return;
            DeviceInfo d = SelectedVideo;
            if (d == null) return;
            settings.VideoPath = d.DevicePath;
            settings.VideoName = d.DisplayName;
            BeginInvoke((Action)RestartFromUi);
        }

        void OnFormatChanged(object sender, EventArgs e)
        {
            if (suppressEvents) return;
            int i = cbFormat.SelectedIndex;
            if (i < 0 || i >= shownFormats.Count) return;
            settings.Format = shownFormats[i].Key;
            BeginInvoke((Action)RestartFromUi);
        }

        void OnAudioChanged(object sender, EventArgs e)
        {
            if (suppressEvents) return;
            DeviceInfo a = SelectedAudio;
            settings.Audio = a == null ? "" : a.DisplayName;
            BeginInvoke((Action)RestartFromUi);
        }

        void RestartFromUi()
        {
            StartGraph();
            FocusPanelLater();
        }

        void RefreshDevicesAndRestart()
        {
            RefreshDevices();
            DeviceInfo v = SelectedVideo;
            DeviceInfo a = SelectedAudio;
            if (engine != null && v != null && v.DevicePath == runningVideoPath && (a == null ? null : a.DisplayName) == runningAudio)
            {
                // Ręczne sprawdzenie sygnału HDMI (jedno krótkie chrupnięcie dźwięku jest tu akceptowalne).
                SignalInfo s = SignalProbe.Read(v.DevicePath);
                ShowSignal(v, s);
                ShowUsb(v);
                if (s != null && !settings.ShowAllFormats && !s.SameMode(engine.Signal))
                {
                    StartGraph();
                    return;
                }
                lblState.Text = "Odświeżono listę urządzeń i sygnał wejściowy";
                return;
            }
            StartGraph();
        }

        // ==============================================================
        // Graf
        // ==============================================================
        bool StartGraph()
        {
            reconnectTimer.Stop();
            reconnectPath = null;
            StopGraph();

            DeviceInfo dev = SelectedVideo;
            if (dev == null)
            {
                Text = AppTitle(null);
                FillFormats(null, null);
                ShowUsb(null);
                lblSignal.Text = "";
                SetIdle("Nie znaleziono urządzenia przechwytywania wideo.\nPodłącz grabber HDMI i naciśnij F5 (Odśwież urządzenia).", "Brak urządzenia wideo");
                return false;
            }
            DeviceInfo aud = SelectedAudio;

            Text = AppTitle(dev.DisplayName);
            panel.Message = "Uruchamianie podglądu…";
            lblState.Text = "Uruchamianie podglądu…";
            panel.Refresh();
            status.Refresh();

            CaptureEngine eng = new CaptureEngine();
            Cursor oldCursor = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            // Odczyt przed startem grafu – dźwięk jeszcze nie gra, więc przerwa w audio grabbera jest niesłyszalna.
            SignalInfo signal = SignalProbe.Read(dev.DevicePath);
            pendingSignal = null;
            lastFramesDrawn = -1;
            videoStalled = false;
            ShowSignal(dev, signal);
            ShowUsb(dev);
            try
            {
                eng.Start(dev, settings.Format, signal, settings.ShowAllFormats, aud, settings.AudioBufferMs, settings.LowLatency,
                          panel.Handle, Handle, WM_GRAPHNOTIFY);
            }
            catch (Exception ex)
            {
                eng.Dispose();
                Cursor.Current = oldCursor;
                lastStartError = ex.Message;
                FillFormats(null, null);
                SetIdle("Nie udało się uruchomić podglądu z „" + dev.DisplayName + "”.\n\n" + ex.Message, "Błąd uruchamiania podglądu");
                lblState.ToolTipText = ex.Message;
                return false;
            }
            Cursor.Current = oldCursor;
            lastStartError = null;

            engine = eng;
            panel.Engine = eng;
            runningVideoPath = dev.DevicePath;
            runningAudio = aud == null ? null : aud.DisplayName;

            FillFormats(eng.Formats, eng.CurrentFormat);

            settings.VideoPath = dev.DevicePath;
            settings.VideoName = dev.DisplayName;
            if (eng.CurrentFormat != null) settings.Format = eng.CurrentFormat.Key;
            if (aud != null) settings.Audio = aud.DisplayName;
            SaveWindowPlacement();
            settings.Save();

            ApplyVolume();

            string state = "Podgląd działa";
            if (aud == null) state += " (bez dźwięku)";
            else if (eng.AudioError != null) state += " – błąd dźwięku: " + eng.AudioError.Replace("\n", " ");
            if (eng.FormatWarning != null) state += " – " + eng.FormatWarning;
            if (eng.FormatFilterNote != null && !settings.ShowAllFormats) state += " – " + eng.FormatFilterNote;
            if (!settings.LowLatency) state += " – tryb synchronizacji z zegarem";
            lblState.Text = state;
            lblState.ToolTipText = state;
            UpdateStats();
            statsTimer.Start();
            panel.Invalidate();
            return true;
        }

        void StopGraph()
        {
            statsTimer.Stop();
            if (engine != null)
            {
                CaptureEngine e = engine;
                engine = null;
                panel.Engine = null;
                e.Dispose();
            }
            runningVideoPath = null;
            runningAudio = null;
            lblFps.Text = "";
        }

        void SetIdle(string message, string state)
        {
            panel.Message = message;
            lblState.Text = state;
            lblState.ToolTipText = "";
            lblFormat.Text = "";
            lblFps.Text = "";
        }

        void FillFormats(List<VideoFormat> list, VideoFormat current)
        {
            suppressEvents = true;
            try
            {
                shownFormats = list ?? new List<VideoFormat>();
                cbFormat.Items.Clear();
                int sel = -1;
                for (int i = 0; i < shownFormats.Count; i++)
                {
                    cbFormat.Items.Add(shownFormats[i].ToString());
                    if (shownFormats[i] == current) sel = i;
                }
                cbFormat.SelectedIndex = sel;
            }
            finally
            {
                suppressEvents = false;
            }
        }

        void ShowUsb(DeviceInfo dev)
        {
            UsbLinkInfo u = dev == null ? null : UsbInfo.Query(dev.DevicePath);
            lblUsb.Visible = u != null;
            if (u == null) return;
            lblUsb.Text = u.Text;
            lblUsb.ToolTipText = u.ToolTip;
            lblUsb.ForeColor = u.IsSlow ? Color.FromArgb(200, 90, 0) : SystemColors.ControlText;
        }

        void ShowSignal(DeviceInfo dev, SignalInfo s)
        {
            if (dev == null || !SignalProbe.IsSupported(dev.DevicePath)) lblSignal.Text = "Wejście: nieznane";
            else if (s == null) lblSignal.Text = "Wejście: brak sygnału";
            else lblSignal.Text = "Wejście: " + s;
            lblSignal.ToolTipText = s == null ? "Sygnał na wejściu HDMI grabbera"
                : "Sygnał HDMI: " + s + ", zegar pikseli " + s.PixelClockMHz.ToString("0.###") + " MHz, " + s.HTotal + "×" + s.VTotal + " z wygaszaniem";
        }

        /// <summary>
        /// Odczyt HID wstrzymuje w grabberze strumień audio (~20 ms ciszy na odczyt = chrupnięcie),
        /// więc przy aktywnym dźwięku sygnał sprawdzamy tylko, gdy obraz stoi (np. zmiana rozdzielczości źródła).
        /// Bez dźwięku – co 2 s.
        /// </summary>
        void PollSignalIfSafe()
        {
            if (engine == null) return;
            statsTick++;
            if (engine.HasAudio)
            {
                if (!videoStalled)
                {
                    pendingSignal = null;
                    return;
                }
            }
            else if (statsTick % 2 != 0 && pendingSignal == null)
            {
                return;
            }
            PollSignal();
        }

        /// <summary>Odczyt sygnału HDMI; po potwierdzonej (dwa zgodne odczyty) zmianie trybu – restart z dopasowaną listą formatów.</summary>
        void PollSignal()
        {
            DeviceInfo dev = SelectedVideo;
            if (engine == null || dev == null || !SignalProbe.IsSupported(dev.DevicePath)) return;
            SignalInfo s = SignalProbe.Read(dev.DevicePath);
            ShowSignal(dev, s);
            if (s == null || settings.ShowAllFormats || s.SameMode(engine.Signal))
            {
                pendingSignal = null;
                return;
            }
            if (pendingSignal == null || !s.SameMode(pendingSignal))
            {
                pendingSignal = s; // poczekaj na drugi, zgodny odczyt
                return;
            }
            pendingSignal = null;
            StartGraph();
        }

        void UpdateStats()
        {
            if (engine == null) return;
            string f = engine.CurrentFormat != null ? engine.CurrentFormat.ToString() : "format domyślny";
            int w, h;
            if (engine.GetNativeSize(out w, out h)) f += " · obraz " + w + "×" + h;
            lblFormat.Text = f;

            double fps;
            int dropped, drawn;
            if (engine.GetStats(out fps, out dropped, out drawn))
            {
                lblFps.Text = fps.ToString("0.0") + " fps · porzucone: " + dropped;
                videoStalled = lastFramesDrawn >= 0 && drawn == lastFramesDrawn;
                lastFramesDrawn = drawn;
            }
            else
            {
                lblFps.Text = "";
                videoStalled = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_GRAPHNOTIFY)
            {
                HandleGraphEvents();
                return;
            }
            if (m.Msg == WM_DISPLAYCHANGE && engine != null) engine.DisplayModeChanged();
            base.WndProc(ref m);
        }

        void HandleGraphEvents()
        {
            if (engine == null) return;
            if (modalOpen)
            {
                pendingGraphEvents = true;
                return;
            }

            bool lost = false;
            foreach (GraphEvent ev in engine.GetEvents())
            {
                if ((ev.Code == EC_DEVICE_LOST && ev.Param2 == 0) || ev.Code == EC_ERRORABORT || ev.Code == EC_ERRORABORTEX)
                    lost = true;
            }
            if (!lost) return;

            string path = runningVideoPath;
            StopGraph();
            BeginReconnect(path, null);
        }

        void BeginReconnect(string path, string error)
        {
            reconnectPath = path;
            string msg = "Utracono sygnał z urządzenia – próbuję połączyć ponownie…";
            if (!string.IsNullOrEmpty(error)) msg += "\n\n" + error;
            panel.Message = msg;
            lblState.Text = "Utracono połączenie z urządzeniem – ponawianie co 2 s…";
            lblFormat.Text = "";
            lblFps.Text = "";
            reconnectTimer.Start();
        }

        void ReconnectTick()
        {
            reconnectTimer.Stop();
            string path = reconnectPath;
            if (path == null || engine != null) return;

            // Ten sam DevicePath albo – po przepięciu do innego portu USB (inna ścieżka) – to samo VID/PID.
            string found = null;
            string usbId = UsbVidPid(path);
            try
            {
                foreach (DeviceInfo d in DsUtil.GetDevices(DsGuid.CLSID_VideoInputDeviceCategory))
                {
                    if (string.Equals(d.DevicePath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        found = d.DevicePath;
                        break;
                    }
                    if (found == null && usbId != null && string.Equals(UsbVidPid(d.DevicePath), usbId, StringComparison.OrdinalIgnoreCase))
                        found = d.DevicePath;
                }
            }
            catch
            {
            }

            if (found == null)
            {
                reconnectTimer.Start();
                return;
            }

            path = found;
            settings.VideoPath = path;
            RefreshDevices();
            if (!StartGraph()) BeginReconnect(path, lastStartError);
        }

        // ==============================================================
        // Akcje
        // ==============================================================
        void ApplyVolume()
        {
            if (engine != null) engine.SetVolume(settings.Volume, settings.Mute);
            UpdateChecks();
        }

        void ChangeVolume(int delta)
        {
            int v = Math.Max(0, Math.Min(100, volBar.Value + delta));
            if (v != volBar.Value) volBar.Value = v; // ValueChanged -> ApplyVolume
            lblState.Text = "Głośność: " + v + "%" + (settings.Mute ? " (wyciszony)" : "");
        }

        void ToggleMute()
        {
            settings.Mute = !settings.Mute;
            ApplyVolume();
        }

        void ToggleTopMost()
        {
            settings.TopMost = !settings.TopMost;
            TopMost = settings.TopMost;
            UpdateChecks();
        }

        void ToggleLowLatency()
        {
            settings.LowLatency = !settings.LowLatency;
            UpdateChecks();
            StartGraph();
        }

        void ToggleShowAllFormats()
        {
            settings.ShowAllFormats = !settings.ShowAllFormats;
            UpdateChecks();
            StartGraph();
        }

        void SetAudioBuffer(int ms)
        {
            if (settings.AudioBufferMs == ms) return;
            settings.AudioBufferMs = ms;
            UpdateChecks();
            if (SelectedAudio != null) StartGraph();
        }

        void ShowDeviceSettings()
        {
            if (engine == null)
            {
                MessageBox.Show(this, "Podgląd nie jest uruchomiony.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            modalOpen = true;
            try
            {
                engine.ShowVideoPropertyPages(Handle, cbVideo.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Nie udało się otworzyć ustawień urządzenia:\n\n" + ex.Message, AppInfo.Name,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                modalOpen = false;
            }
            if (pendingGraphEvents)
            {
                pendingGraphEvents = false;
                HandleGraphEvents();
            }
        }

        void ShowShortcuts()
        {
            ShowCursorIfHidden();
            using (ShortcutsForm f = new ShortcutsForm(Icon)) f.ShowDialog(this);
        }

        void ShowAbout()
        {
            ShowCursorIfHidden();
            StringBuilder dev = new StringBuilder();
            DeviceInfo v = SelectedVideo;
            if (v != null) dev.Append("Wideo: ").Append(v.DisplayName);
            DeviceInfo a = SelectedAudio;
            if (a != null) dev.Append("\nAudio: ").Append(a.DisplayName);
            if (lblUsb.Visible && lblUsb.Text.Length > 0) dev.Append("\nPołączenie: ").Append(lblUsb.Text);
            if (lblSignal.Text.Length > 0) dev.Append("\n").Append(lblSignal.Text);
            if (engine != null && engine.CurrentFormat != null) dev.Append("\nFormat: ").Append(engine.CurrentFormat);

            modalOpen = true;
            try
            {
                using (AboutForm f = new AboutForm(Icon, dev.ToString())) f.ShowDialog(this);
            }
            finally
            {
                modalOpen = false;
            }
            if (pendingGraphEvents)
            {
                pendingGraphEvents = false;
                HandleGraphEvents();
            }
        }

        static string SnapshotDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HDMI Viewer"); }
        }

        void TakeSnapshot()
        {
            if (engine == null)
            {
                lblState.Text = "Brak obrazu do zrzutu";
                return;
            }
            try
            {
                using (Bitmap bmp = engine.GetCurrentImage())
                {
                    string dir = SnapshotDir;
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture) + ".png");
                    bmp.Save(file, ImageFormat.Png);
                    string extra = "";
                    try
                    {
                        Clipboard.SetImage(bmp);
                        extra = " (skopiowano do schowka)";
                    }
                    catch
                    {
                    }
                    lblState.Text = "Zapisano zrzut: " + file + extra;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Nie udało się wykonać zrzutu:\n\n" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void OpenSnapshotFolder()
        {
            try
            {
                string dir = SnapshotDir;
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ==============================================================
        // Pełny ekran i kursor
        // ==============================================================
        void ToggleFullscreen()
        {
            SetFullscreen(!fullscreen);
        }

        void SetFullscreen(bool on)
        {
            if (on == fullscreen) return;
            SuspendLayout();
            if (on)
            {
                Screen scr = Screen.FromControl(this);
                prevState = WindowState;
                prevBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                fullscreen = true;
                tool.Visible = false;
                status.Visible = false;
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Bounds = scr.Bounds;
                lastMouseMove = DateTime.Now;
                cursorTimer.Start();
            }
            else
            {
                fullscreen = false;
                cursorTimer.Stop();
                ShowCursorIfHidden();
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = prevBounds;
                tool.Visible = true;
                status.Visible = true;
                if (prevState == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
            }
            ResumeLayout(true);
            UpdateChecks();
            panel.UpdateVideoPosition();
            panel.Focus();
        }

        void OnPanelMouseMove(object sender, MouseEventArgs e)
        {
            if (e.Location == lastMousePos) return; // WM_MOUSEMOVE bywa wysyłane bez ruchu
            lastMousePos = e.Location;
            lastMouseMove = DateTime.Now;
            ShowCursorIfHidden();
        }

        void CursorTick()
        {
            if (!fullscreen || cursorHidden) return;
            if (Form.ActiveForm != this || ctxMenu.Visible) return;
            if ((DateTime.Now - lastMouseMove).TotalMilliseconds < 2500) return;
            if (!panel.ClientRectangle.Contains(panel.PointToClient(Cursor.Position))) return;
            Cursor.Hide();
            cursorHidden = true;
        }

        void ShowCursorIfHidden()
        {
            if (!cursorHidden) return;
            Cursor.Show();
            cursorHidden = false;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            ShowCursorIfHidden();
            base.OnDeactivate(e);
        }

        // ==============================================================
        // Skróty
        // ==============================================================
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F11:
                case Keys.Alt | Keys.Enter:
                    ToggleFullscreen();
                    return true;
                case Keys.Escape:
                    if (fullscreen)
                    {
                        SetFullscreen(false);
                        return true;
                    }
                    break;
                case Keys.F12:
                    TakeSnapshot();
                    return true;
                case Keys.F1:
                    ShowAbout();
                    return true;
                case Keys.F5:
                    RefreshDevicesAndRestart();
                    return true;
                case Keys.Control | Keys.M:
                    ToggleMute();
                    return true;
                case Keys.Control | Keys.T:
                    ToggleTopMost();
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}

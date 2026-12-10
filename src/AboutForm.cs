using System;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace HdmiViewer
{
    /// <summary>Okno „O programie”: program, autor, bieżący sprzęt, podziękowania.</summary>
    class AboutForm : Form
    {
        public const string AuthorEmail = "czerwus.p@gmail.com";

        readonly string deviceInfo;
        FlowLayoutPanel flow;
        int textWidth;

        public AboutForm(Icon appIcon, string deviceInfo)
        {
            this.deviceInfo = deviceInfo ?? "";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = "O programie " + AppInfo.Name;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);
            if (appIcon != null) Icon = appIcon;

            float scale;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            textWidth = (int)(440 * scale);

            TableLayoutPanel root = new TableLayoutPanel();
            root.AutoSize = true;
            root.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            root.ColumnCount = 2;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            PictureBox pic = new PictureBox();
            int iconPx = (int)(64 * scale);
            pic.Size = new Size(iconPx, iconPx);
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            pic.Margin = new Padding(0, 4, (int)(16 * scale), 0);
            if (appIcon != null)
            {
                using (Icon big = new Icon(appIcon, 256, 256)) pic.Image = big.ToBitmap();
            }
            root.Controls.Add(pic, 0, 0);

            flow = new FlowLayoutPanel();
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoSize = true;
            flow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flow.Margin = new Padding(0);
            root.Controls.Add(flow, 1, 0);

            // --- Program
            Label title = AddText(AppInfo.Name, new Font(Font.FontFamily, Font.Size * 1.8f, FontStyle.Bold));
            title.Margin = new Padding(0);
            AddText("Wersja " + AppInfo.Version, null).ForeColor = SystemColors.GrayText;
            AddText("Lekki podgląd na żywo obrazu i dźwięku z grabbera HDMI na USB (UVC/UAC). " +
                    "Bez nagrywania i bez streamingu – tylko obraz z minimalnym opóźnieniem. " +
                    "Rozpoznaje sygnał wejściowy HDMI i podpowiada pasujące tryby.", null);

            // --- Autor
            AddHeader("Autor");
            AddLinks("Pomysł, wymagania i testy na żywo: " + AuthorEmail,
                     new string[] { AuthorEmail }, new string[] { "mailto:" + AuthorEmail });
            AddText("Program powstał na potrzeby własne – zamiast podglądu w OBS i VLC, które działały źle.", null);

            // --- Sprzęt
            if (this.deviceInfo.Length > 0)
            {
                AddHeader("Bieżące urządzenie");
                AddText(this.deviceInfo, null);
            }

            // --- Technologia
            AddHeader("Technologia");
            AddText("C# · .NET Framework 4.8 · WinForms · DirectShow (VMR9, tryb windowless) · " +
                    "bez zewnętrznych bibliotek. Odczyt sygnału HDMI przez interfejs HID układu MacroSilicon MS2130/MS2131.", null);

            // --- Podziękowania
            AddHeader("Podziękowania");
            AddLinks("Protokół odczytu rejestrów MacroSilicon: ms-tools (BertoldVdb) oraz ms2130-video-analyzer (rhgndf). " +
                     "Kod napisany przy pomocy Claude Code (Anthropic).",
                     new string[] { "ms-tools", "ms2130-video-analyzer" },
                     new string[] { "https://github.com/BertoldVdb/ms-tools", "https://github.com/rhgndf/ms2130-video-analyzer" });

            // --- Przyciski
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.Dock = DockStyle.Fill;
            buttons.Margin = new Padding(0, (int)(16 * scale), 0, 0);

            Button close = new Button();
            close.Text = "Zamknij";
            close.AutoSize = true;
            close.DialogResult = DialogResult.OK;
            Button copy = new Button();
            copy.Text = "Kopiuj informacje";
            copy.AutoSize = true;
            copy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(InfoText());
                    copy.Text = "Skopiowano ✓";
                }
                catch
                {
                }
            };
            buttons.Controls.Add(close);
            buttons.Controls.Add(copy);
            root.Controls.Add(buttons, 0, 1);
            root.SetColumnSpan(buttons, 2);

            // Bez Dock – formularz AutoSize; margines przez położenie (Padding formy nie przesuwa niezadokowanych kontrolek).
            root.Location = new Point(Padding.Left, Padding.Top);
            Controls.Add(root);
            AcceptButton = close;
            CancelButton = close;
        }

        /// <summary>Tekst do zgłoszeń problemów: wersja, system, urządzenie.</summary>
        string InfoText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(AppInfo.Name + " " + AppInfo.Version);
            sb.AppendLine("Windows: " + Environment.OSVersion.VersionString + (Environment.Is64BitProcess ? " (64-bit)" : " (32-bit)"));
            if (deviceInfo.Length > 0) sb.AppendLine(deviceInfo);
            return sb.ToString();
        }

        Label AddText(string text, Font font)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(textWidth, 0);
            l.Margin = new Padding(0, 2, 0, 2);
            if (font != null) l.Font = font;
            flow.Controls.Add(l);
            return l;
        }

        void AddHeader(string text)
        {
            Label l = AddText(text, new Font(Font, FontStyle.Bold));
            l.Margin = new Padding(0, 12, 0, 2);
        }

        void AddLinks(string text, string[] linkTexts, string[] urls)
        {
            LinkLabel l = new LinkLabel();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(textWidth, 0);
            l.Margin = new Padding(0, 2, 0, 2);
            l.Links.Clear();
            for (int i = 0; i < linkTexts.Length; i++)
            {
                int start = text.IndexOf(linkTexts[i], StringComparison.Ordinal);
                if (start >= 0) l.Links.Add(start, linkTexts[i].Length, urls[i]);
            }
            l.LinkClicked += delegate (object s, LinkLabelLinkClickedEventArgs e)
            {
                try { Process.Start((string)e.Link.LinkData); }
                catch { }
            };
            flow.Controls.Add(l);
        }
    }
}

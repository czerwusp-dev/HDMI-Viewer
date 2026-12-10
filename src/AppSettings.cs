using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HdmiViewer
{
    /// <summary>Ustawienia w %AppData%\HdmiViewer\settings.ini (key=value, UTF-8).</summary>
    class AppSettings
    {
        public string VideoPath = "";
        public string VideoName = "";
        public string Format = "";
        public string Audio;            // null = nie ustawiono (heurystyka), "" = świadomie bez dźwięku
        public int Volume = 80;
        public bool Mute;
        public bool LowLatency = true;
        public bool TopMost;
        public int AudioBufferMs = 40;
        public bool ShowAllFormats;
        public int WinX, WinY, WinW, WinH;
        public bool Maximized;

        static string FilePath
        {
            get
            {
                return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HdmiViewer"), "settings.ini");
            }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1);
                    }
                }
            }
            catch
            {
            }

            s.VideoPath = Str(d, "VideoPath", "");
            s.VideoName = Str(d, "VideoName", "");
            s.Format = Str(d, "Format", "");
            s.Audio = Str(d, "Audio", null);
            s.Volume = Math.Max(0, Math.Min(100, Int(d, "Volume", 80)));
            s.Mute = Int(d, "Mute", 0) != 0;
            s.LowLatency = Int(d, "LowLatency", 1) != 0;
            s.TopMost = Int(d, "TopMost", 0) != 0;
            s.AudioBufferMs = Math.Max(10, Math.Min(1000, Int(d, "AudioBufferMs", 40)));
            s.ShowAllFormats = Int(d, "ShowAllFormats", 0) != 0;
            s.WinX = Int(d, "WinX", 0);
            s.WinY = Int(d, "WinY", 0);
            s.WinW = Int(d, "WinW", 0);
            s.WinH = Int(d, "WinH", 0);
            s.Maximized = Int(d, "Maximized", 0) != 0;
            return s;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                Add(sb, "VideoPath", VideoPath);
                Add(sb, "VideoName", VideoName);
                Add(sb, "Format", Format);
                if (Audio != null) Add(sb, "Audio", Audio);
                Add(sb, "Volume", Volume);
                Add(sb, "Mute", Mute ? 1 : 0);
                Add(sb, "LowLatency", LowLatency ? 1 : 0);
                Add(sb, "TopMost", TopMost ? 1 : 0);
                Add(sb, "AudioBufferMs", AudioBufferMs);
                Add(sb, "ShowAllFormats", ShowAllFormats ? 1 : 0);
                Add(sb, "WinX", WinX);
                Add(sb, "WinY", WinY);
                Add(sb, "WinW", WinW);
                Add(sb, "WinH", WinH);
                Add(sb, "Maximized", Maximized ? 1 : 0);

                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        static void Add(StringBuilder sb, string key, string value)
        {
            sb.Append(key).Append('=').Append((value ?? "").Replace("\r", "").Replace("\n", "")).Append("\r\n");
        }

        static void Add(StringBuilder sb, string key, int value)
        {
            Add(sb, key, value.ToString(CultureInfo.InvariantCulture));
        }

        static string Str(Dictionary<string, string> d, string key, string def)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : def;
        }

        static int Int(Dictionary<string, string> d, string key, int def)
        {
            string v;
            int r;
            if (d.TryGetValue(key, out v) && int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) return r;
            return def;
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace HdmiViewer
{
    /// <summary>Parametry sygnału na wejściu HDMI grabbera.</summary>
    class SignalInfo
    {
        public int Width;
        public int Height;
        public int HTotal;
        public int VTotal;
        public double PixelClockMHz;
        public double RefreshHz;
        // Flaga HDMI/DVI (0x23DC bit 0 w MS2130) w MS2131 nie odpowiada rzeczywistości – nie używamy.

        public bool SameMode(SignalInfo other)
        {
            return other != null && other.Width == Width && other.Height == Height &&
                   Math.Abs(other.RefreshHz - RefreshHz) < 0.5;
        }

        public override string ToString()
        {
            return Width + "×" + Height + " @ " + RefreshHz.ToString("0.##") + " Hz";
        }
    }

    /// <summary>
    /// Odczyt taktowania wejścia HDMI z układów MacroSilicon MS2130/MS2131 przez interfejs HID dostawcy
    /// (usage page 0xFF00, raport feature 9 B). Protokół nieudokumentowany – za projektami ms-tools
    /// i ms2130-video-analyzer. Używamy wyłącznie komendy odczytu 0xB5.
    /// </summary>
    static class SignalProbe
    {
        const string MacroSiliconVid = "vid_345f";
        const byte CmdRead = 0xB5;
        const int ReportLen = 9;
        const double TickMHz = 384.0;

        static string cachedId;
        static string cachedHidPath;

        public static bool IsSupported(string videoDevicePath)
        {
            return UsbId(videoDevicePath) != null;
        }

        /// <returns>Stabilny sygnał albo null (brak sygnału, nieobsługiwany układ, błąd).</returns>
        public static SignalInfo Read(string videoDevicePath)
        {
            string id = UsbId(videoDevicePath);
            if (id == null) return null;
            try
            {
                if (cachedId != id || cachedHidPath == null)
                {
                    cachedId = id;
                    cachedHidPath = FindHidPath(id);
                }
                if (cachedHidPath == null) return null;

                using (SafeFileHandle h = Open(cachedHidPath))
                {
                    if (h == null)
                    {
                        cachedHidPath = null;
                        return null;
                    }
                    return ReadTiming(h);
                }
            }
            catch
            {
                cachedHidPath = null;
                return null;
            }
        }

        /// <summary>"vid_345f&amp;pid_2131" z DevicePath, tylko dla MacroSilicon.</summary>
        static string UsbId(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath)) return null;
            Match m = Regex.Match(devicePath, "vid_[0-9a-f]{4}&pid_[0-9a-f]{4}", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            string id = m.Value.ToLowerInvariant();
            return id.StartsWith(MacroSiliconVid) ? id : null;
        }

        static SignalInfo ReadTiming(SafeFileHandle h)
        {
            int w0, w1;
            int period, periodEnd, checkHTotal, checkWidth, checkHeight, checkVTotal;
            int width, hblank, hfront, hsync, height, vblank, vfront, vsync, vback;

            if (!Reg(h, 0xE148, out w0, out period)) return null;
            if (!Reg(h, 0xE14C, out w0, out checkHTotal)) return null;
            if (!Reg(h, 0xE150, out checkWidth, out w1)) return null;
            if (!Reg(h, 0xE168, out checkHeight, out w1)) return null;
            if (!Reg(h, 0xE170, out checkVTotal, out w1)) return null;
            if (!Reg(h, 0xE184, out width, out hblank)) return null;
            if (!Reg(h, 0xE188, out hfront, out hsync)) return null;
            if (!Reg(h, 0xE18C, out height, out vblank)) return null;
            if (!Reg(h, 0xE190, out vfront, out vsync)) return null;
            if (!Reg(h, 0xE194, out vback, out w1)) return null;
            if (!Reg(h, 0xE148, out w0, out periodEnd)) return null;

            int htotal = width + hblank;
            int vtotal = height + vblank;

            // Kontrola stabilności (jak w ms2130-video-analyzer).
            if (period == 0 || periodEnd == 0 || Math.Abs(period - periodEnd) > 5) return null;
            if (width == 0 || height == 0 || hsync == 0 || vsync == 0) return null;
            if (hfront + hsync > hblank) return null;
            if (vfront + vsync + vback != vblank) return null;
            if (checkHTotal != htotal || checkWidth != width || checkHeight != height || checkVTotal != vtotal) return null;

            SignalInfo s = new SignalInfo();
            s.Width = width;
            s.Height = height;
            s.HTotal = htotal;
            s.VTotal = vtotal;
            s.PixelClockMHz = TickMHz * htotal / period;
            s.RefreshHz = s.PixelClockMHz * 1000000.0 / ((double)htotal * vtotal);
            if (s.RefreshHz < 1 || s.RefreshHz > 500) return null;
            return s;
        }

        static bool Reg(SafeFileHandle h, int addr, out int word0, out int word1)
        {
            word0 = word1 = 0;
            byte[] q = new byte[ReportLen];
            q[1] = CmdRead;
            q[2] = (byte)(addr >> 8);
            q[3] = (byte)(addr & 0xFF);
            if (!HidD_SetFeature(h, q, ReportLen)) return false;
            byte[] r = new byte[ReportLen];
            if (!HidD_GetFeature(h, r, ReportLen)) return false;
            if (r[1] != CmdRead || r[2] != q[2] || r[3] != q[3]) return false;
            word0 = r[4] | (r[5] << 8);
            word1 = r[6] | (r[7] << 8);
            return true;
        }

        // ------------------------------------------------------------------
        // Wyszukiwanie interfejsu HID
        // ------------------------------------------------------------------
        static SafeFileHandle Open(string path)
        {
            SafeFileHandle h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h.IsInvalid)
            {
                h.Dispose();
                h = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            }
            if (h.IsInvalid)
            {
                h.Dispose();
                return null;
            }
            return h;
        }

        static string FindHidPath(string usbId)
        {
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return null;
            try
            {
                for (int i = 0; ; i++)
                {
                    SP_DEVICE_INTERFACE_DATA d = new SP_DEVICE_INTERFACE_DATA();
                    d.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref d)) break;

                    int required;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(required);
                    string path;
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, required, out required, IntPtr.Zero)) continue;
                        path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                    if (path == null || path.IndexOf(usbId, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (IsVendorInterface(path)) return path;
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            return null;
        }

        static bool IsVendorInterface(string path)
        {
            using (SafeFileHandle h = Open(path))
            {
                if (h == null) return false;
                IntPtr pp;
                if (!HidD_GetPreparsedData(h, out pp)) return false;
                try
                {
                    byte[] caps = new byte[64];
                    if (HidP_GetCaps(pp, caps) != HIDP_STATUS_SUCCESS) return false;
                    int usagePage = BitConverter.ToUInt16(caps, 2);
                    int featureLen = BitConverter.ToUInt16(caps, 8);
                    return usagePage == 0xFF00 && featureLen >= ReportLen;
                }
                finally
                {
                    HidD_FreePreparsedData(pp);
                }
            }
        }

        // ------------------------------------------------------------------
        // P/Invoke
        // ------------------------------------------------------------------
        const uint GENERIC_READ = 0x80000000;
        const uint GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 1;
        const uint FILE_SHARE_WRITE = 2;
        const uint OPEN_EXISTING = 3;
        const int DIGCF_PRESENT = 0x02;
        const int DIGCF_DEVICEINTERFACE = 0x10;
        const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buffer, int length);

        [DllImport("hid.dll", SetLastError = true)]
        static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);

        [DllImport("hid.dll", SetLastError = true)]
        static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr preparsed);

        [DllImport("hid.dll")]
        static extern bool HidD_FreePreparsedData(IntPtr preparsed);

        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr preparsed, byte[] caps);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid classGuid, int index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int detailSize, out int requiredSize, IntPtr devInfo);

        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    }
}

using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HdmiViewer
{
    /// <summary>Informacja o łączu USB urządzenia (prędkość, czy przez hub).</summary>
    class UsbLinkInfo
    {
        public string Text;        // np. "USB 2.0 (480 Mb/s)"
        public string ToolTip;
        public bool IsSuperSpeed;
        public bool IsSlow;        // < SuperSpeed – ostrzeżenie w UI
    }

    /// <summary>
    /// Prędkość połączenia USB odczytywana z huba nadrzędnego (IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX/_V2,
    /// jak USBView). Nie wysyła nic do samego urządzenia – nie zakłóca strumieni audio/wideo.
    /// </summary>
    static class UsbInfo
    {
        public static UsbLinkInfo Query(string devicePath)
        {
            try
            {
                string instanceId = InstanceIdFromPath(devicePath);
                if (instanceId == null) return null;

                int node;
                if (CM_Locate_DevNodeW(out node, instanceId, 0) != 0) return null;

                // Interfejs złożonego urządzenia (…&MI_00) -> samo urządzenie USB.
                string id = GetId(node);
                while (id != null && id.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    int parent;
                    if (CM_Get_Parent(out parent, node, 0) != 0) return null;
                    node = parent;
                    id = GetId(node);
                }
                int port = GetAddress(node);
                int hubNode;
                if (port <= 0 || CM_Get_Parent(out hubNode, node, 0) != 0) return null;
                string hubId = GetId(hubNode);
                if (hubId == null) return null;
                bool viaHub = !hubId.StartsWith("USB\\ROOT_HUB", StringComparison.OrdinalIgnoreCase);

                string hubPath = FindInterfacePath(GUID_DEVINTERFACE_USB_HUB, hubId);
                if (hubPath == null) return null;

                int speed = -1;
                uint v2Flags = 0;
                bool v2ok = false;
                int bcdUsb = 0;
                using (SafeFileHandle h = CreateFile(hubPath, GENERIC_WRITE, FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;

                    // USB_NODE_CONNECTION_INFORMATION_EX (pack 1): ConnectionIndex@0, DeviceDescriptor@4 (bcdUSB@6), Speed@23
                    byte[] buf = new byte[512];
                    BitConverter.GetBytes(port).CopyTo(buf, 0);
                    int ret;
                    if (DeviceIoControl(h, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX, buf, buf.Length, buf, buf.Length, out ret, IntPtr.Zero) && ret >= 24)
                    {
                        bcdUsb = BitConverter.ToUInt16(buf, 6);
                        speed = buf[23];
                    }

                    // USB_NODE_CONNECTION_INFORMATION_EX_V2: ConnectionIndex, Length, SupportedUsbProtocols, Flags
                    byte[] v2 = new byte[16];
                    BitConverter.GetBytes(port).CopyTo(v2, 0);
                    BitConverter.GetBytes(16).CopyTo(v2, 4);
                    BitConverter.GetBytes(7).CopyTo(v2, 8); // USB 1.1 | 2.0 | 3.0
                    if (DeviceIoControl(h, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2, v2, v2.Length, v2, v2.Length, out ret, IntPtr.Zero) && ret >= 16)
                    {
                        v2Flags = BitConverter.ToUInt32(v2, 12);
                        v2ok = true;
                    }
                }

                bool superSpeed = (v2ok && (v2Flags & 1) != 0) || speed == 3;
                bool superSpeedPlus = v2ok && (v2Flags & 4) != 0;
                bool ssCapable = v2ok && (v2Flags & 2) != 0;

                UsbLinkInfo info = new UsbLinkInfo();
                info.IsSuperSpeed = superSpeed;
                if (superSpeedPlus) info.Text = "USB 3.x (10 Gb/s)";
                else if (superSpeed) info.Text = "USB 3.0 (5 Gb/s)";
                else if (speed == 2) info.Text = "USB 2.0 (480 Mb/s)";
                else if (speed == 1) info.Text = "USB 1.1 (12 Mb/s)";
                else if (speed == 0) info.Text = "USB 1.0 (1,5 Mb/s)";
                else return null;
                info.IsSlow = !superSpeed;
                if (viaHub) info.Text += " · przez hub";

                StringBuilder tip = new StringBuilder();
                tip.Append("Połączenie grabbera: ").Append(info.Text).Append(", port ").Append(port);
                if (bcdUsb != 0) tip.Append(", urządzenie zgłasza USB ").Append(((bcdUsb >> 8) & 0xFF).ToString("X")).Append('.').Append(((bcdUsb >> 4) & 0xF).ToString("X"));
                if (!superSpeed)
                {
                    tip.Append("\nTryb USB 2.0: 1080p tylko w MJPG i do 50 fps.");
                    if (ssCapable) tip.Append("\nUrządzenie obsługuje USB 3 – sprawdź kabel i gniazdo.");
                    tip.Append("\nDo 1080p60 potrzebny kabel i gniazdo USB 3.0 (niebieskie, 9 styków)");
                    if (viaHub) tip.Append(" oraz hub USB 3.0 albo podłączenie bez huba");
                    tip.Append('.');
                }
                info.ToolTip = tip.ToString();
                return info;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>"\\?\usb#vid_..&amp;pid_..&amp;mi_00#7&amp;..#{guid}\global" -> "usb\vid_..&amp;pid_..&amp;mi_00\7&amp;.."</summary>
        static string InstanceIdFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string p = path;
            if (p.StartsWith("\\\\?\\")) p = p.Substring(4);
            int g = p.IndexOf("#{");
            if (g < 0) return null;
            return p.Substring(0, g).Replace('#', '\\');
        }

        static string GetId(int node)
        {
            StringBuilder sb = new StringBuilder(512);
            return CM_Get_Device_IDW(node, sb, sb.Capacity, 0) == 0 ? sb.ToString() : null;
        }

        static int GetAddress(int node)
        {
            byte[] buf = new byte[4];
            int len = 4, type;
            if (CM_Get_DevNode_Registry_PropertyW(node, CM_DRP_ADDRESS, out type, buf, ref len, 0) != 0) return -1;
            return BitConverter.ToInt32(buf, 0);
        }

        static string FindInterfacePath(Guid iface, string instanceId)
        {
            IntPtr set = SetupDiGetClassDevsW(ref iface, instanceId, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return null;
            try
            {
                SP_DEVICE_INTERFACE_DATA d = new SP_DEVICE_INTERFACE_DATA();
                d.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref iface, 0, ref d)) return null;
                int required;
                SetupDiGetDeviceInterfaceDetailW(set, ref d, IntPtr.Zero, 0, out required, IntPtr.Zero);
                if (required <= 0) return null;
                IntPtr buf = Marshal.AllocHGlobal(required);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref d, buf, required, out required, IntPtr.Zero)) return null;
                    return Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        // ------------------------------------------------------------------
        // P/Invoke
        // ------------------------------------------------------------------
        static readonly Guid GUID_DEVINTERFACE_USB_HUB = new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8");
        const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX = 0x220448;
        const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 = 0x22045C;
        const int CM_DRP_ADDRESS = 0x1D;
        const uint GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_WRITE = 2;
        const uint OPEN_EXISTING = 3;
        const int DIGCF_PRESENT = 0x02;
        const int DIGCF_DEVICEINTERFACE = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out int devInst, string deviceId, int flags);

        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_Parent(out int parent, int devInst, int flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_IDW(int devInst, StringBuilder buffer, int len, int flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_Registry_PropertyW(int devInst, int property, out int regType, byte[] buffer, ref int length, int flags);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, string enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid classGuid, int index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int detailSize, out int requiredSize, IntPtr devInfo);

        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int returned, IntPtr overlapped);
    }
}

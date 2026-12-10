using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace HdmiViewer
{
    // ------------------------------------------------------------------
    // GUID-y
    // ------------------------------------------------------------------
    static class DsGuid
    {
        public static readonly Guid CLSID_SystemDeviceEnum = new Guid("62BE5D10-60EB-11d0-BD3B-00A0C911CE86");
        public static readonly Guid CLSID_VideoInputDeviceCategory = new Guid("860BB310-5D01-11d0-BD3B-00A0C911CE86");
        public static readonly Guid CLSID_AudioInputDeviceCategory = new Guid("33D9A762-90C8-11d0-BD43-00A0C911CE86");
        public static readonly Guid CLSID_FilterGraph = new Guid("e436ebb3-524f-11ce-9f53-0020af0ba770");
        public static readonly Guid CLSID_CaptureGraphBuilder2 = new Guid("BF87B6E1-8C27-11d0-B3F0-00AA003761C5");
        public static readonly Guid CLSID_VideoMixingRenderer9 = new Guid("51b4abf3-748f-4e3b-a276-c828330e926a");

        public static readonly Guid PIN_CATEGORY_CAPTURE = new Guid("fb6c4281-0353-11d1-905f-0000c0cc16ba");
        public static readonly Guid PIN_CATEGORY_PREVIEW = new Guid("fb6c4282-0353-11d1-905f-0000c0cc16ba");

        public static readonly Guid MEDIATYPE_Video = new Guid("73646976-0000-0010-8000-00AA00389B71");
        public static readonly Guid MEDIATYPE_Audio = new Guid("73647561-0000-0010-8000-00AA00389B71");

        public static readonly Guid FORMAT_VideoInfo = new Guid("05589f80-c356-11ce-bf01-00aa0055595a");
        public static readonly Guid FORMAT_VideoInfo2 = new Guid("F72A76A0-EB0A-11d0-ACE4-0000C0CC16BA");
        public static readonly Guid FORMAT_WaveFormatEx = new Guid("05589f81-c356-11ce-bf01-00aa0055595a");

        public static readonly Guid MEDIASUBTYPE_RGB24 = new Guid("e436eb7d-524f-11ce-9f53-0020af0ba770");
        public static readonly Guid MEDIASUBTYPE_RGB32 = new Guid("e436eb7e-524f-11ce-9f53-0020af0ba770");

        public static readonly Guid IID_IBaseFilter = new Guid("56a86895-0ad4-11ce-b03a-0020af0ba770");
        public static readonly Guid IID_IPropertyBag = new Guid("55272A00-42CB-11CE-8135-00AA004BB851");
        public static readonly Guid IID_IAMStreamConfig = new Guid("C6E13340-30AC-11d0-A18C-00A0C9118956");
        public static readonly Guid IID_IAMBufferNegotiation = new Guid("56ED71A0-AF5F-11D0-B3F0-00AA003761C5");
    }

    // ------------------------------------------------------------------
    // Struktury
    // ------------------------------------------------------------------
    [StructLayout(LayoutKind.Sequential)]
    struct AMMediaType
    {
        public Guid majorType;
        public Guid subType;
        public int fixedSizeSamples;
        public int temporalCompression;
        public int sampleSize;
        public Guid formatType;
        public IntPtr unkPtr;
        public int formatSize;
        public IntPtr formatPtr;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AllocatorProperties
    {
        public int cBuffers;
        public int cbBuffer;
        public int cbAlign;
        public int cbPrefix;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CAUUID
    {
        public int cElems;
        public IntPtr pElems;
    }

    // Klasa (a nie struktura), żeby dało się przekazać null jako wskaźnik NULL.
    [StructLayout(LayoutKind.Sequential)]
    class DsRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public DsRect() { }

        public DsRect(Rectangle r)
        {
            Left = r.Left;
            Top = r.Top;
            Right = r.Right;
            Bottom = r.Bottom;
        }
    }

    // ------------------------------------------------------------------
    // Interfejsy COM (kolejność metod = vtable)
    // ------------------------------------------------------------------
    [ComImport, Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICreateDevEnum
    {
        [PreserveSig] int CreateClassEnumerator([In] ref Guid clsidDeviceClass, out IEnumMoniker enumMoniker, [In] int flags);
    }

    [ComImport, Guid("55272A00-42CB-11CE-8135-00AA004BB851"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyBag
    {
        [PreserveSig] int Read([In, MarshalAs(UnmanagedType.LPWStr)] string propName,
                               [MarshalAs(UnmanagedType.Struct)] out object value,
                               [In] IntPtr errorLog);
        [PreserveSig] int Write([In, MarshalAs(UnmanagedType.LPWStr)] string propName,
                                [In, MarshalAs(UnmanagedType.Struct)] ref object value);
    }

    [ComImport, Guid("56a86895-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IBaseFilter
    {
        // Metody nie są wywoływane - interfejs służy tylko do przekazywania filtrów.
    }

    [ComImport, Guid("56a868a9-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphBuilder
    {
        [PreserveSig] int AddFilter([In] IBaseFilter filter, [In, MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int RemoveFilter([In] IBaseFilter filter);
        [PreserveSig] int EnumFilters(out IntPtr enumFilters);
        [PreserveSig] int FindFilterByName([In, MarshalAs(UnmanagedType.LPWStr)] string name, out IBaseFilter filter);
        [PreserveSig] int ConnectDirect([In] IntPtr pinOut, [In] IntPtr pinIn, [In] IntPtr mediaType);
        [PreserveSig] int Reconnect([In] IntPtr pin);
        [PreserveSig] int Disconnect([In] IntPtr pin);
        [PreserveSig] int SetDefaultSyncSource();
        [PreserveSig] int Connect([In] IntPtr pinOut, [In] IntPtr pinIn);
        [PreserveSig] int Render([In] IntPtr pinOut);
        [PreserveSig] int RenderFile([In, MarshalAs(UnmanagedType.LPWStr)] string file, [In, MarshalAs(UnmanagedType.LPWStr)] string playList);
        [PreserveSig] int AddSourceFilter([In, MarshalAs(UnmanagedType.LPWStr)] string fileName, [In, MarshalAs(UnmanagedType.LPWStr)] string filterName, out IBaseFilter filter);
        [PreserveSig] int SetLogFile(IntPtr hFile);
        [PreserveSig] int Abort();
        [PreserveSig] int ShouldOperationContinue();
    }

    [ComImport, Guid("93E5A4E0-2D50-11d2-ABFA-00A0C9C6E38D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICaptureGraphBuilder2
    {
        [PreserveSig] int SetFiltergraph([In] IGraphBuilder graph);
        [PreserveSig] int GetFiltergraph(out IGraphBuilder graph);
        [PreserveSig] int SetOutputFileName([In] ref Guid type, [In, MarshalAs(UnmanagedType.LPWStr)] string file, out IBaseFilter mux, out IntPtr sink);
        [PreserveSig] int FindInterface([In] ref Guid category, [In] ref Guid type, [In] IBaseFilter filter,
                                        [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int RenderStream([In] ref Guid category, [In] ref Guid type, [In, MarshalAs(UnmanagedType.IUnknown)] object source,
                                       [In] IBaseFilter compressor, [In] IBaseFilter renderer);
        [PreserveSig] int ControlStream([In] ref Guid category, [In] ref Guid type, [In] IBaseFilter filter,
                                        [In] IntPtr start, [In] IntPtr stop, [In] short startCookie, [In] short stopCookie);
        [PreserveSig] int AllocCapFile([In, MarshalAs(UnmanagedType.LPWStr)] string file, [In] long size);
        [PreserveSig] int CopyCaptureFile([In, MarshalAs(UnmanagedType.LPWStr)] string oldFile, [In, MarshalAs(UnmanagedType.LPWStr)] string newFile,
                                          [In] int allowEscAbort, [In] IntPtr callback);
        [PreserveSig] int FindPin([In, MarshalAs(UnmanagedType.IUnknown)] object source, [In] int direction, [In] ref Guid category,
                                  [In] ref Guid type, [In, MarshalAs(UnmanagedType.Bool)] bool unconnected, [In] int index, out IntPtr pin);
    }

    [ComImport, Guid("56a86899-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMediaFilter
    {
        [PreserveSig] int GetClassID(out Guid classId);
        [PreserveSig] int Stop();
        [PreserveSig] int Pause();
        [PreserveSig] int Run(long start);
        [PreserveSig] int GetState(int msTimeout, out int state);
        [PreserveSig] int SetSyncSource(IntPtr clock);
        [PreserveSig] int GetSyncSource(out IntPtr clock);
    }

    [ComImport, Guid("C6E13340-30AC-11d0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAMStreamConfig
    {
        [PreserveSig] int SetFormat([In] IntPtr pmt);
        [PreserveSig] int GetFormat(out IntPtr pmt);
        [PreserveSig] int GetNumberOfCapabilities(out int count, out int size);
        [PreserveSig] int GetStreamCaps([In] int index, out IntPtr pmt, [In] IntPtr scc);
    }

    [ComImport, Guid("56ED71A0-AF5F-11D0-B3F0-00AA003761C5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAMBufferNegotiation
    {
        [PreserveSig] int SuggestAllocatorProperties([In] ref AllocatorProperties props);
        [PreserveSig] int GetAllocatorProperties(out AllocatorProperties props);
    }

    [ComImport, Guid("5a804648-4f66-4867-9c43-4f5c822cf1b8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVMRFilterConfig9
    {
        [PreserveSig] int SetImageCompositor([In] IntPtr compositor);
        [PreserveSig] int SetNumberOfStreams([In] int max);
        [PreserveSig] int GetNumberOfStreams(out int max);
        [PreserveSig] int SetRenderingPrefs([In] int prefs);
        [PreserveSig] int GetRenderingPrefs(out int prefs);
        [PreserveSig] int SetRenderingMode([In] int mode);
        [PreserveSig] int GetRenderingMode(out int mode);
    }

    [ComImport, Guid("8f537d09-f85e-4414-b23b-502e54c79927"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVMRWindowlessControl9
    {
        [PreserveSig] int GetNativeVideoSize(out int width, out int height, out int arWidth, out int arHeight);
        [PreserveSig] int GetMinIdealVideoSize(out int width, out int height);
        [PreserveSig] int GetMaxIdealVideoSize(out int width, out int height);
        [PreserveSig] int SetVideoPosition([In] DsRect source, [In] DsRect destination);
        [PreserveSig] int GetVideoPosition([In] IntPtr source, [In] IntPtr destination);
        [PreserveSig] int GetAspectRatioMode(out int mode);
        [PreserveSig] int SetAspectRatioMode([In] int mode);
        [PreserveSig] int SetVideoClippingWindow([In] IntPtr hwnd);
        [PreserveSig] int RepaintVideo([In] IntPtr hwnd, [In] IntPtr hdc);
        [PreserveSig] int DisplayModeChanged();
        [PreserveSig] int GetCurrentImage(out IntPtr dib);
        [PreserveSig] int SetBorderColor([In] int color);
        [PreserveSig] int GetBorderColor(out int color);
    }

    [ComImport, Guid("1bd0ecb0-f8e2-11ce-aac6-0020af0b99a3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IQualProp
    {
        [PreserveSig] int get_FramesDroppedInRenderer(out int frames);
        [PreserveSig] int get_FramesDrawn(out int frames);
        [PreserveSig] int get_AvgFrameRate(out int avgFrameRate);
        [PreserveSig] int get_Jitter(out int jitter);
        [PreserveSig] int get_AvgSyncOffset(out int avg);
        [PreserveSig] int get_DevSyncOffset(out int dev);
    }

    [ComImport, Guid("B196B28B-BAB4-101A-B69C-00AA00341D07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpecifyPropertyPages
    {
        [PreserveSig] int GetPages(out CAUUID pages);
    }

    [ComImport, Guid("56a868b1-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IMediaControl
    {
        [PreserveSig] int Run();
        [PreserveSig] int Pause();
        [PreserveSig] int Stop();
        [PreserveSig] int GetState([In] int msTimeout, out int state);
        [PreserveSig] int RenderFile([In, MarshalAs(UnmanagedType.BStr)] string fileName);
        [PreserveSig] int AddSourceFilter([In, MarshalAs(UnmanagedType.BStr)] string fileName, [MarshalAs(UnmanagedType.IDispatch)] out object filterInfo);
        [PreserveSig] int get_FilterCollection([MarshalAs(UnmanagedType.IDispatch)] out object unk);
        [PreserveSig] int get_RegFilterCollection([MarshalAs(UnmanagedType.IDispatch)] out object unk);
        [PreserveSig] int StopWhenReady();
    }

    [ComImport, Guid("56a868c0-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IMediaEventEx
    {
        [PreserveSig] int GetEventHandle(out IntPtr hEvent);
        [PreserveSig] int GetEvent(out int eventCode, out IntPtr param1, out IntPtr param2, [In] int msTimeout);
        [PreserveSig] int WaitForCompletion([In] int msTimeout, out int eventCode);
        [PreserveSig] int CancelDefaultHandling([In] int eventCode);
        [PreserveSig] int RestoreDefaultHandling([In] int eventCode);
        [PreserveSig] int FreeEventParams([In] int eventCode, [In] IntPtr param1, [In] IntPtr param2);
        [PreserveSig] int SetNotifyWindow([In] IntPtr hwnd, [In] int msg, [In] IntPtr instanceData);
        [PreserveSig] int SetNotifyFlags([In] int noNotifyFlags);
        [PreserveSig] int GetNotifyFlags(out int noNotifyFlags);
    }

    [ComImport, Guid("56a868b3-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IBasicAudio
    {
        [PreserveSig] int put_Volume([In] int volume);
        [PreserveSig] int get_Volume(out int volume);
        [PreserveSig] int put_Balance([In] int balance);
        [PreserveSig] int get_Balance(out int balance);
    }

    // ------------------------------------------------------------------
    // Wyjątek z HRESULT
    // ------------------------------------------------------------------
    class DsException : Exception
    {
        public DsException(string what, int hr)
            : base(DsUtil.FormatError(what, hr))
        {
            HResult = hr;
        }
    }

    // ------------------------------------------------------------------
    // Helpery
    // ------------------------------------------------------------------
    static class DsUtil
    {
        [DllImport("quartz.dll", CharSet = CharSet.Unicode, EntryPoint = "AMGetErrorTextW", ExactSpelling = true)]
        static extern int AMGetErrorText(int hr, StringBuilder buffer, int maxLen);

        [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int OleCreatePropertyFrame(IntPtr hwndOwner, int x, int y,
            [MarshalAs(UnmanagedType.LPWStr)] string caption, int cObjects, IntPtr ppUnk,
            int cPages, IntPtr pPageClsID, int lcid, int dwReserved, IntPtr pvReserved);

        public static object CoCreate(Guid clsid)
        {
            Type t = Type.GetTypeFromCLSID(clsid, true);
            return Activator.CreateInstance(t);
        }

        public static string GetErrorText(int hr)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int n = AMGetErrorText(hr, sb, sb.Capacity);
                if (n > 0) return sb.ToString().Trim();
            }
            catch
            {
            }
            try
            {
                Exception ex = Marshal.GetExceptionForHR(hr);
                if (ex != null) return ex.Message.Trim();
            }
            catch
            {
            }
            return null;
        }

        public static string FormatError(string what, int hr)
        {
            string s = what + " – błąd 0x" + hr.ToString("X8");
            string text = GetErrorText(hr);
            if (!string.IsNullOrEmpty(text)) s += ": " + text;
            if (hr == unchecked((int)0x800705AA) || hr == unchecked((int)0x80070020))
                s += "\nUrządzenie może być używane przez inny program (OBS/VLC).";
            return s;
        }

        public static void Check(int hr, string what)
        {
            if (hr < 0) throw new DsException(what, hr);
        }

        public static void FreeMediaType(IntPtr pmt)
        {
            if (pmt == IntPtr.Zero) return;
            AMMediaType mt = (AMMediaType)Marshal.PtrToStructure(pmt, typeof(AMMediaType));
            if (mt.formatSize != 0 && mt.formatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(mt.formatPtr);
            if (mt.unkPtr != IntPtr.Zero) Marshal.Release(mt.unkPtr);
            Marshal.FreeCoTaskMem(pmt);
        }

        public static void Release<T>(ref T obj) where T : class
        {
            if (obj == null) return;
            try { Marshal.FinalReleaseComObject(obj); }
            catch { }
            obj = null;
        }

        public static IBaseFilter BindFilter(IMoniker moniker)
        {
            Guid iid = DsGuid.IID_IBaseFilter;
            object o;
            moniker.BindToObject(null, null, ref iid, out o);
            return (IBaseFilter)o;
        }

        public static int FindInterface(ICaptureGraphBuilder2 builder, Guid category, Guid type, IBaseFilter filter, Guid riid, out object result)
        {
            result = null;
            try
            {
                return builder.FindInterface(ref category, ref type, filter, ref riid, out result);
            }
            catch (COMException ex)
            {
                result = null;
                return ex.ErrorCode;
            }
        }

        public static int RenderStream(ICaptureGraphBuilder2 builder, Guid category, Guid type, object source, IBaseFilter compressor, IBaseFilter renderer)
        {
            return builder.RenderStream(ref category, ref type, source, compressor, renderer);
        }

        public static string SubtypeName(Guid subtype)
        {
            if (subtype == DsGuid.MEDIASUBTYPE_RGB24) return "RGB24";
            if (subtype == DsGuid.MEDIASUBTYPE_RGB32) return "RGB32";
            string s = subtype.ToString();
            if (s.EndsWith("-0000-0010-8000-00aa00389b71", StringComparison.OrdinalIgnoreCase))
            {
                byte[] b = subtype.ToByteArray();
                StringBuilder sb = new StringBuilder(4);
                for (int i = 0; i < 4; i++)
                {
                    char c = (char)b[i];
                    if (c >= 32 && c < 127) sb.Append(c);
                }
                string fourcc = sb.ToString().Trim();
                if (fourcc.Length > 0) return fourcc;
            }
            return s;
        }

        static string ReadProperty(IMoniker moniker, string name)
        {
            object bagObj = null;
            try
            {
                Guid iid = DsGuid.IID_IPropertyBag;
                moniker.BindToStorage(null, null, ref iid, out bagObj);
                IPropertyBag bag = (IPropertyBag)bagObj;
                object value;
                int hr = bag.Read(name, out value, IntPtr.Zero);
                if (hr != 0) return null;
                return value as string;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (bagObj != null) Marshal.ReleaseComObject(bagObj);
            }
        }

        public static List<DeviceInfo> GetDevices(Guid category)
        {
            List<DeviceInfo> list = new List<DeviceInfo>();
            ICreateDevEnum devEnum = (ICreateDevEnum)CoCreate(DsGuid.CLSID_SystemDeviceEnum);
            IEnumMoniker enumMoniker = null;
            try
            {
                int hr = devEnum.CreateClassEnumerator(ref category, out enumMoniker, 0);
                if (hr != 0 || enumMoniker == null) return list;

                IMoniker[] arr = new IMoniker[1];
                while (enumMoniker.Next(1, arr, IntPtr.Zero) == 0)
                {
                    IMoniker m = arr[0];
                    arr[0] = null;
                    if (m == null) break;
                    string name = ReadProperty(m, "FriendlyName");
                    string path = ReadProperty(m, "DevicePath");
                    list.Add(new DeviceInfo(string.IsNullOrEmpty(name) ? "(bez nazwy)" : name, path ?? "", m));
                }
            }
            finally
            {
                if (enumMoniker != null) Marshal.ReleaseComObject(enumMoniker);
                Marshal.ReleaseComObject(devEnum);
            }

            // Numeracja duplikatów nazw: "Nazwa", "Nazwa #2", "Nazwa #3"...
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DeviceInfo d in list)
            {
                int n;
                seen.TryGetValue(d.Name, out n);
                n++;
                seen[d.Name] = n;
                d.DisplayName = n > 1 ? d.Name + " #" + n : d.Name;
            }
            return list;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace HdmiViewer
{
    class DeviceInfo
    {
        public readonly string Name;
        public readonly string DevicePath;
        public readonly IMoniker Moniker;
        public string DisplayName;

        public DeviceInfo(string name, string devicePath, IMoniker moniker)
        {
            Name = name;
            DevicePath = devicePath;
            Moniker = moniker;
            DisplayName = name;
        }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    class VideoFormat
    {
        public readonly int CapIndex;
        public readonly Guid Subtype;
        public readonly string SubtypeName;
        public readonly int Width;
        public readonly int Height;
        public readonly long TimePerFrame;
        public readonly double Fps;

        public VideoFormat(int capIndex, Guid subtype, string subtypeName, int width, int height, long timePerFrame)
        {
            CapIndex = capIndex;
            Subtype = subtype;
            SubtypeName = subtypeName;
            Width = width;
            Height = height;
            TimePerFrame = timePerFrame;
            Fps = timePerFrame > 0 ? Math.Round(10000000.0 / timePerFrame, 2) : 0;
        }

        public string Key
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}", SubtypeName, Width, Height, Fps);
            }
        }

        public int Area
        {
            get { return Width * Height; }
        }

        public bool IsUncompressed
        {
            get
            {
                switch (SubtypeName.ToUpperInvariant())
                {
                    case "YUY2":
                    case "YUYV":
                    case "UYVY":
                    case "NV12":
                    case "I420":
                    case "IYUV":
                    case "YV12":
                    case "RGB24":
                    case "RGB32":
                        return true;
                    default:
                        return false;
                }
            }
        }

        public override string ToString()
        {
            return string.Format("{0}×{1} @ {2} fps  ({3})", Width, Height, Fps.ToString("0.##"), SubtypeName);
        }
    }

    struct GraphEvent
    {
        public int Code;
        public long Param1;
        public long Param2;
    }

    class CaptureEngine : IDisposable
    {
        IGraphBuilder graph;
        ICaptureGraphBuilder2 capBuilder;
        IBaseFilter videoSrc;
        IBaseFilter audioSrc;
        IBaseFilter vmr;
        IVMRWindowlessControl9 windowless; // ten sam RCW co vmr

        public List<VideoFormat> AllFormats = new List<VideoFormat>();
        public List<VideoFormat> Formats = new List<VideoFormat>();   // pokazywane w UI (dopasowane do sygnału)
        public string FormatFilterNote;                                // opis dopasowania listy do sygnału
        public SignalInfo Signal;                                      // sygnał HDMI z chwili startu (może być null)
        public VideoFormat CurrentFormat;
        public string FormatWarning;
        public string AudioError;
        public bool HasAudio;
        public bool IsRunning;

        // --------------------------------------------------------------
        // Budowa grafu
        // --------------------------------------------------------------
        public void Start(DeviceInfo video, string formatKey, SignalInfo signal, bool showAllFormats,
                          DeviceInfo audio, int audioBufferMs, bool lowLatency,
                          IntPtr videoHwnd, IntPtr notifyHwnd, int notifyMsg)
        {
            Signal = signal;
            string stage = "Tworzenie grafu DirectShow";
            try
            {
                graph = (IGraphBuilder)DsUtil.CoCreate(DsGuid.CLSID_FilterGraph);
                capBuilder = (ICaptureGraphBuilder2)DsUtil.CoCreate(DsGuid.CLSID_CaptureGraphBuilder2);
                DsUtil.Check(capBuilder.SetFiltergraph(graph), stage);

                // Źródło wideo
                stage = "Otwieranie urządzenia wideo";
                videoSrc = DsUtil.BindFilter(video.Moniker);
                DsUtil.Check(graph.AddFilter(videoSrc, "Video Capture"), stage);

                // Formaty
                stage = "Ustawianie formatu wideo";
                object cfgObj;
                int hr = DsUtil.FindInterface(capBuilder, DsGuid.PIN_CATEGORY_CAPTURE, DsGuid.MEDIATYPE_Video, videoSrc, DsGuid.IID_IAMStreamConfig, out cfgObj);
                if (hr < 0 || cfgObj == null)
                    hr = DsUtil.FindInterface(capBuilder, DsGuid.PIN_CATEGORY_PREVIEW, DsGuid.MEDIATYPE_Video, videoSrc, DsGuid.IID_IAMStreamConfig, out cfgObj);
                if (hr >= 0 && cfgObj != null)
                {
                    try
                    {
                        IAMStreamConfig cfg = (IAMStreamConfig)cfgObj;
                        AllFormats = EnumFormats(cfg, signal);
                        Formats = showAllFormats ? AllFormats : FilterForSignal(AllFormats, signal, out FormatFilterNote);
                        CurrentFormat = ChooseFormat(Formats, formatKey, signal);
                        if (CurrentFormat != null) ApplyFormat(cfg, CurrentFormat);
                    }
                    finally
                    {
                        if (!ReferenceEquals(cfgObj, videoSrc)) Marshal.ReleaseComObject(cfgObj);
                    }
                }

                // VMR9 windowless
                stage = "Tworzenie renderera VMR9";
                vmr = (IBaseFilter)DsUtil.CoCreate(DsGuid.CLSID_VideoMixingRenderer9);
                DsUtil.Check(graph.AddFilter(vmr, "Video Renderer"), stage);
                IVMRFilterConfig9 filterConfig = (IVMRFilterConfig9)vmr;
                DsUtil.Check(filterConfig.SetRenderingMode(2 /* VMR9Mode_Windowless */), stage);
                windowless = (IVMRWindowlessControl9)vmr;
                DsUtil.Check(windowless.SetVideoClippingWindow(videoHwnd), stage);
                windowless.SetAspectRatioMode(1 /* VMR9ARMode_LetterBox */);
                windowless.SetBorderColor(0);

                // Połączenie wideo
                stage = "Łączenie strumienia wideo";
                hr = DsUtil.RenderStream(capBuilder, DsGuid.PIN_CATEGORY_CAPTURE, DsGuid.MEDIATYPE_Video, videoSrc, null, vmr);
                if (hr < 0)
                {
                    int hr2 = DsUtil.RenderStream(capBuilder, DsGuid.PIN_CATEGORY_PREVIEW, DsGuid.MEDIATYPE_Video, videoSrc, null, vmr);
                    if (hr2 < 0) throw new DsException(stage, hr);
                }

                // Audio - błąd nie przerywa podglądu
                if (audio != null)
                {
                    try
                    {
                        SetupAudio(audio, audioBufferMs);
                    }
                    catch (Exception ex)
                    {
                        AudioError = ex.Message;
                        HasAudio = false;
                        if (audioSrc != null)
                        {
                            try { graph.RemoveFilter(audioSrc); }
                            catch { }
                            DsUtil.Release(ref audioSrc);
                        }
                    }
                }

                if (lowLatency)
                {
                    // Bez zegara referencyjnego renderery wyświetlają próbki od razu.
                    ((IMediaFilter)graph).SetSyncSource(IntPtr.Zero);
                }

                stage = "Uruchamianie grafu";
                ((IMediaEventEx)graph).SetNotifyWindow(notifyHwnd, notifyMsg, IntPtr.Zero);
                hr = ((IMediaControl)graph).Run();
                if (hr < 0) throw new DsException(stage, hr);
                IsRunning = true;
            }
            catch (DsException)
            {
                Dispose();
                throw;
            }
            catch (COMException ex)
            {
                Dispose();
                throw new DsException(stage, ex.ErrorCode);
            }
            catch (Exception ex)
            {
                Dispose();
                throw new Exception(stage + " – " + ex.Message, ex);
            }
        }

        void SetupAudio(DeviceInfo audio, int bufferMs)
        {
            string stage = "Otwieranie urządzenia audio";
            try
            {
                audioSrc = DsUtil.BindFilter(audio.Moniker);
                DsUtil.Check(graph.AddFilter(audioSrc, "Audio Capture"), stage);

                // Odczyt formatu (WAVEFORMATEX)
                stage = "Odczyt formatu audio";
                int avgBytes = 0, blockAlign = 0;
                object o;
                if (DsUtil.FindInterface(capBuilder, DsGuid.PIN_CATEGORY_CAPTURE, DsGuid.MEDIATYPE_Audio, audioSrc, DsGuid.IID_IAMStreamConfig, out o) >= 0 && o != null)
                {
                    try
                    {
                        IntPtr pmt;
                        if (((IAMStreamConfig)o).GetFormat(out pmt) >= 0 && pmt != IntPtr.Zero)
                        {
                            try
                            {
                                AMMediaType mt = (AMMediaType)Marshal.PtrToStructure(pmt, typeof(AMMediaType));
                                if (mt.formatPtr != IntPtr.Zero && mt.formatSize >= 14)
                                {
                                    avgBytes = Marshal.ReadInt32(mt.formatPtr, 8);
                                    blockAlign = (ushort)Marshal.ReadInt16(mt.formatPtr, 12);
                                }
                            }
                            finally
                            {
                                DsUtil.FreeMediaType(pmt);
                            }
                        }
                    }
                    finally
                    {
                        if (!ReferenceEquals(o, audioSrc)) Marshal.ReleaseComObject(o);
                    }
                }

                // Mały bufor przechwytywania - domyślny waveIn to ~500 ms opóźnienia.
                stage = "Ustawianie bufora audio";
                if (avgBytes > 0 && bufferMs > 0)
                {
                    int cb = (int)((long)avgBytes * bufferMs / 1000);
                    if (blockAlign > 0) cb = Math.Max(blockAlign, cb - cb % blockAlign);
                    object bn;
                    if (DsUtil.FindInterface(capBuilder, DsGuid.PIN_CATEGORY_CAPTURE, DsGuid.MEDIATYPE_Audio, audioSrc, DsGuid.IID_IAMBufferNegotiation, out bn) >= 0 && bn != null)
                    {
                        try
                        {
                            AllocatorProperties props = new AllocatorProperties();
                            props.cBuffers = 6;
                            props.cbBuffer = cb;
                            props.cbAlign = -1;
                            props.cbPrefix = -1;
                            ((IAMBufferNegotiation)bn).SuggestAllocatorProperties(ref props);
                        }
                        finally
                        {
                            if (!ReferenceEquals(bn, audioSrc)) Marshal.ReleaseComObject(bn);
                        }
                    }
                }

                stage = "Łączenie strumienia audio";
                int hr = DsUtil.RenderStream(capBuilder, DsGuid.PIN_CATEGORY_CAPTURE, DsGuid.MEDIATYPE_Audio, audioSrc, null, null);
                if (hr < 0) throw new DsException(stage, hr);
                HasAudio = true;
            }
            catch (COMException ex)
            {
                throw new DsException(stage, ex.ErrorCode);
            }
        }

        // --------------------------------------------------------------
        // Formaty
        // --------------------------------------------------------------
        static bool ReadVideoHeader(AMMediaType mt, out int width, out int height, out long avgTimePerFrame)
        {
            width = height = 0;
            avgTimePerFrame = 0;
            if (mt.formatPtr == IntPtr.Zero) return false;
            if (mt.formatType == DsGuid.FORMAT_VideoInfo && mt.formatSize >= 88)
            {
                avgTimePerFrame = Marshal.ReadInt64(mt.formatPtr, 40);
                width = Marshal.ReadInt32(mt.formatPtr, 52);
                height = Math.Abs(Marshal.ReadInt32(mt.formatPtr, 56));
            }
            else if (mt.formatType == DsGuid.FORMAT_VideoInfo2 && mt.formatSize >= 112)
            {
                avgTimePerFrame = Marshal.ReadInt64(mt.formatPtr, 40);
                width = Marshal.ReadInt32(mt.formatPtr, 76);
                height = Math.Abs(Marshal.ReadInt32(mt.formatPtr, 80));
            }
            else
            {
                return false;
            }
            return width > 0 && height > 0;
        }

        /// <summary>
        /// Jedna pozycja na (subtype, rozmiar): maksymalna liczba klatek, domyślna z capa
        /// oraz częstotliwość sygnału HDMI, jeśli mieści się w zakresie. Duplikaty (VideoInfo/VideoInfo2) usuwane po kluczu.
        /// </summary>
        static List<VideoFormat> EnumFormats(IAMStreamConfig cfg, SignalInfo signal)
        {
            List<VideoFormat> result = new List<VideoFormat>();
            Dictionary<string, bool> keys = new Dictionary<string, bool>();
            int count, size;
            if (cfg.GetNumberOfCapabilities(out count, out size) < 0) return result;

            IntPtr caps = Marshal.AllocCoTaskMem(Math.Max(size, 128));
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr pmt;
                    if (cfg.GetStreamCaps(i, out pmt, caps) < 0 || pmt == IntPtr.Zero) continue;
                    try
                    {
                        AMMediaType mt = (AMMediaType)Marshal.PtrToStructure(pmt, typeof(AMMediaType));
                        int w, h;
                        long avg;
                        if (!ReadVideoHeader(mt, out w, out h, out avg)) continue;

                        long minInterval = Marshal.ReadInt64(caps, 104);
                        long maxInterval = Marshal.ReadInt64(caps, 112);
                        string sub = DsUtil.SubtypeName(mt.subType);

                        List<long> intervals = new List<long>();
                        if (minInterval > 0) intervals.Add(minInterval);
                        if (avg > 0) intervals.Add(avg);
                        if (signal != null && minInterval > 0 && maxInterval > 0)
                        {
                            long t = (long)Math.Round(10000000.0 / SnapRefresh(signal.RefreshHz));
                            bool nearExisting = false;
                            foreach (long e in intervals)
                                if (Math.Abs(e - t) <= e * 0.01) nearExisting = true; // np. 50,01 Hz vs 50 fps – bez duplikatu
                            if (!nearExisting && t >= minInterval * 0.99 && t <= maxInterval * 1.01) intervals.Add(t);
                        }

                        foreach (long t in intervals)
                        {
                            VideoFormat vf = new VideoFormat(i, mt.subType, sub, w, h, t);
                            if (vf.Fps <= 0 || keys.ContainsKey(vf.Key)) continue;
                            keys[vf.Key] = true;
                            result.Add(vf);
                        }
                    }
                    finally
                    {
                        DsUtil.FreeMediaType(pmt);
                    }
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(caps);
            }

            // Lista: powierzchnia malejąco, fps malejąco, nieskompresowane najpierw.
            result.Sort(delegate (VideoFormat a, VideoFormat b)
            {
                int c = b.Area.CompareTo(a.Area);
                if (c != 0) return c;
                c = b.Fps.CompareTo(a.Fps);
                if (c != 0) return c;
                c = (b.IsUncompressed ? 1 : 0).CompareTo(a.IsUncompressed ? 1 : 0);
                if (c != 0) return c;
                return string.CompareOrdinal(a.SubtypeName, b.SubtypeName);
            });
            return result;
        }

        static readonly double[] StandardRates = { 120, 100, 60, 60000.0 / 1001, 50, 30, 30000.0 / 1001, 25, 24, 24000.0 / 1001 };

        /// <summary>Zmierzona częstotliwość sygnału (np. 50,01 Hz) -> najbliższa standardowa (±0,3%).</summary>
        static double SnapRefresh(double hz)
        {
            double best = hz, bestDiff = double.MaxValue;
            foreach (double r in StandardRates)
            {
                double d = Math.Abs(hz - r);
                if (d <= r * 0.003 && d < bestDiff)
                {
                    best = r;
                    bestDiff = d;
                }
            }
            return best;
        }

        static bool SameAspect(int w1, int h1, int w2, int h2)
        {
            double a = (double)w1 / h1, b = (double)w2 / h2;
            return Math.Abs(a - b) / b < 0.01;
        }

        /// <summary>
        /// Tryby o proporcjach sygnału (±1%) i rozmiarze nie większym od sygnału (skalowanie w górę nie ma sensu).
        /// Bez sygnału albo bez żadnego pasującego trybu – wszystkie.
        /// </summary>
        static List<VideoFormat> FilterForSignal(List<VideoFormat> all, SignalInfo signal, out string note)
        {
            note = null;
            if (signal == null || all.Count == 0) return all;

            List<VideoFormat> fit = all.FindAll(delegate (VideoFormat f)
            {
                return f.Width <= signal.Width && f.Height <= signal.Height &&
                       SameAspect(f.Width, f.Height, signal.Width, signal.Height);
            });
            if (fit.Count == 0)
            {
                note = "brak trybu pasującego do sygnału – pokazano wszystkie";
                return all;
            }

            bool exact = fit.Exists(delegate (VideoFormat f) { return f.Width == signal.Width && f.Height == signal.Height; });
            note = exact ? "tryby dopasowane do sygnału"
                         : "brak trybu " + signal.Width + "×" + signal.Height + " – pokazano mniejsze o tych samych proporcjach";
            return fit;
        }

        static VideoFormat ChooseFormat(List<VideoFormat> list, string key, SignalInfo signal)
        {
            if (list.Count == 0) return null;
            if (!string.IsNullOrEmpty(key))
            {
                foreach (VideoFormat f in list)
                    if (f.Key == key) return f;
            }

            // Auto: fps >= 49, największa rozdzielczość, fps = częstotliwość sygnału, nieskompresowany, wyższe fps.
            double refresh = signal != null ? signal.RefreshHz : 0;
            VideoFormat best = null;
            foreach (VideoFormat f in list)
            {
                if (best == null || IsBetterAuto(f, best, refresh)) best = f;
            }
            return best;
        }

        static bool IsBetterAuto(VideoFormat a, VideoFormat b, double refresh)
        {
            bool aHigh = a.Fps >= 49, bHigh = b.Fps >= 49;
            if (aHigh != bHigh) return aHigh;
            if (a.Area != b.Area) return a.Area > b.Area;
            if (refresh > 0)
            {
                bool aMatch = Math.Abs(a.Fps - refresh) <= refresh * 0.01;
                bool bMatch = Math.Abs(b.Fps - refresh) <= refresh * 0.01;
                if (aMatch != bMatch) return aMatch;
            }
            if (a.IsUncompressed != b.IsUncompressed) return a.IsUncompressed;
            return a.Fps > b.Fps;
        }

        void ApplyFormat(IAMStreamConfig cfg, VideoFormat f)
        {
            int count, size;
            DsUtil.Check(cfg.GetNumberOfCapabilities(out count, out size), "Odczyt formatów wideo");
            IntPtr caps = Marshal.AllocCoTaskMem(Math.Max(size, 128));
            try
            {
                IntPtr pmt;
                DsUtil.Check(cfg.GetStreamCaps(f.CapIndex, out pmt, caps), "Odczyt formatu wideo");
                int hr;
                try
                {
                    AMMediaType mt = (AMMediaType)Marshal.PtrToStructure(pmt, typeof(AMMediaType));
                    Marshal.WriteInt64(mt.formatPtr, 40, f.TimePerFrame);
                    hr = cfg.SetFormat(pmt);
                }
                finally
                {
                    DsUtil.FreeMediaType(pmt);
                }

                if (hr < 0)
                {
                    // Ponów z niezmienionym capem (domyślna liczba klatek).
                    DsUtil.Check(cfg.GetStreamCaps(f.CapIndex, out pmt, caps), "Odczyt formatu wideo");
                    try
                    {
                        hr = cfg.SetFormat(pmt);
                    }
                    finally
                    {
                        DsUtil.FreeMediaType(pmt);
                    }
                    if (hr < 0) throw new DsException("Ustawianie formatu wideo " + f, hr);
                    FormatWarning = "urządzenie odrzuciło " + f.Fps.ToString("0.##") + " fps, użyto domyślnej liczby klatek";
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(caps);
            }
        }

        // --------------------------------------------------------------
        // Sterowanie w trakcie działania
        // --------------------------------------------------------------
        public void SetVideoPosition(Rectangle dst)
        {
            if (windowless == null) return;
            try { windowless.SetVideoPosition(null, new DsRect(dst)); }
            catch { }
        }

        public void Repaint(IntPtr hwnd, IntPtr hdc)
        {
            if (windowless == null) return;
            try { windowless.RepaintVideo(hwnd, hdc); }
            catch { }
        }

        public void DisplayModeChanged()
        {
            if (windowless == null) return;
            try { windowless.DisplayModeChanged(); }
            catch { }
        }

        public bool GetNativeSize(out int width, out int height)
        {
            width = height = 0;
            if (windowless == null) return false;
            try
            {
                int arW, arH;
                return windowless.GetNativeVideoSize(out width, out height, out arW, out arH) >= 0 && width > 0 && height > 0;
            }
            catch
            {
                return false;
            }
        }

        public bool GetStats(out double fps, out int dropped, out int drawn)
        {
            fps = 0;
            dropped = 0;
            drawn = 0;
            if (vmr == null) return false;
            try
            {
                IQualProp q = vmr as IQualProp;
                if (q == null) return false;
                int avg;
                if (q.get_AvgFrameRate(out avg) < 0) return false;
                fps = avg / 100.0;
                q.get_FramesDroppedInRenderer(out dropped);
                q.get_FramesDrawn(out drawn);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>percent 0..100</summary>
        public void SetVolume(int percent, bool mute)
        {
            if (graph == null || !HasAudio) return;
            int v;
            if (mute || percent <= 0) v = -10000;
            else if (percent >= 100) v = 0;
            else v = Math.Max(-10000, (int)Math.Round(2000.0 * Math.Log10(percent / 100.0)));
            try
            {
                IBasicAudio ba = graph as IBasicAudio;
                if (ba != null) ba.put_Volume(v);
            }
            catch { }
        }

        public List<GraphEvent> GetEvents()
        {
            List<GraphEvent> list = new List<GraphEvent>();
            if (graph == null) return list;
            try
            {
                IMediaEventEx ev = (IMediaEventEx)graph;
                int code;
                IntPtr p1, p2;
                while (ev.GetEvent(out code, out p1, out p2, 0) == 0)
                {
                    GraphEvent ge = new GraphEvent();
                    ge.Code = code;
                    ge.Param1 = p1.ToInt64();
                    ge.Param2 = p2.ToInt64();
                    list.Add(ge);
                    ev.FreeEventParams(code, p1, p2);
                }
            }
            catch { }
            return list;
        }

        public Bitmap GetCurrentImage()
        {
            if (windowless == null) throw new InvalidOperationException("Podgląd nie jest uruchomiony.");
            IntPtr dib;
            int hr = windowless.GetCurrentImage(out dib);
            if (hr < 0 || dib == IntPtr.Zero) throw new DsException("Pobieranie klatki", hr);
            try
            {
                int biSize = Marshal.ReadInt32(dib, 0);
                int width = Marshal.ReadInt32(dib, 4);
                int height = Marshal.ReadInt32(dib, 8);
                int bitCount = Marshal.ReadInt16(dib, 14);
                int compression = Marshal.ReadInt32(dib, 16);

                PixelFormat pf;
                if (bitCount == 32) pf = PixelFormat.Format32bppRgb;
                else if (bitCount == 24) pf = PixelFormat.Format24bppRgb;
                else throw new NotSupportedException("Nieobsługiwana głębia kolorów zrzutu: " + bitCount + " bpp.");

                int absHeight = Math.Abs(height);
                int stride = ((width * bitCount + 31) / 32) * 4;
                long bits = dib.ToInt64() + biSize + (compression == 3 /* BI_BITFIELDS */ ? 12 : 0);

                Bitmap bmp = new Bitmap(width, absHeight, pf);
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, width, absHeight), ImageLockMode.WriteOnly, pf);
                try
                {
                    int copy = Math.Min(stride, Math.Abs(bd.Stride));
                    byte[] row = new byte[stride];
                    for (int y = 0; y < absHeight; y++)
                    {
                        int srcRow = height > 0 ? absHeight - 1 - y : y; // DIB bottom-up gdy height > 0
                        Marshal.Copy(new IntPtr(bits + (long)srcRow * stride), row, 0, copy);
                        Marshal.Copy(row, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), copy);
                    }
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }
                return bmp;
            }
            finally
            {
                Marshal.FreeCoTaskMem(dib);
            }
        }

        public void ShowVideoPropertyPages(IntPtr owner, string caption)
        {
            if (videoSrc == null) throw new InvalidOperationException("Podgląd nie jest uruchomiony.");
            ISpecifyPropertyPages spp = videoSrc as ISpecifyPropertyPages;
            if (spp == null) throw new InvalidOperationException("Urządzenie nie udostępnia stron właściwości.");

            CAUUID pages;
            DsUtil.Check(spp.GetPages(out pages), "Pobieranie stron właściwości");
            IntPtr unk = Marshal.GetIUnknownForObject(videoSrc);
            IntPtr arr = Marshal.AllocCoTaskMem(IntPtr.Size);
            try
            {
                Marshal.WriteIntPtr(arr, unk);
                int hr = DsUtil.OleCreatePropertyFrame(owner, 0, 0, caption, 1, arr, pages.cElems, pages.pElems, 0, 0, IntPtr.Zero);
                DsUtil.Check(hr, "Otwieranie okna właściwości");
            }
            finally
            {
                Marshal.FreeCoTaskMem(arr);
                Marshal.Release(unk);
                if (pages.pElems != IntPtr.Zero) Marshal.FreeCoTaskMem(pages.pElems);
            }
        }

        // --------------------------------------------------------------
        // Sprzątanie
        // --------------------------------------------------------------
        public void Dispose()
        {
            IsRunning = false;
            if (graph != null)
            {
                try { ((IMediaControl)graph).Stop(); }
                catch { }
                try { ((IMediaEventEx)graph).SetNotifyWindow(IntPtr.Zero, 0, IntPtr.Zero); }
                catch { }
            }
            windowless = null;
            DsUtil.Release(ref vmr);
            DsUtil.Release(ref audioSrc);
            DsUtil.Release(ref videoSrc);
            DsUtil.Release(ref capBuilder);
            DsUtil.Release(ref graph);
            HasAudio = false;

            // Bez tego przy szybkim restarcie urządzenie bywa jeszcze "zajęte".
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }
}

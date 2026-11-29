using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace Gili
{
    class FpsSample
    {
        public int Pid;
        public string Name;
        public float Fps;
    }

    class FrameStats
    {
        public float OnePercentLow;
        public float PointOnePercentLow;
        public float JitterMs;
        public int Samples;
    }

    /// <summary>
    /// Per-process frame rate from Windows ETW. The DxgKrnl provider reports one Present_Info event
    /// per presented frame; counting those events for a PID gives that process' real FPS, without
    /// hooking the game or requiring administrator rights. A real-time session is opened only while
    /// the Monitoring tab is visible and is torn down as soon as the tab closes.
    /// </summary>
    class FpsMonitor
    {
        static readonly string SessionName = "RAMeSiAsNotch-FPS-" + UserKey();
        const ushort EventPresentInfo = 184;
        const uint EventTraceRealTimeMode = 0x00000100;
        const uint ProcessTraceModeEventRecord = 0x10000000;
        const uint ProcessTraceModeRealTime = 0x00000100;
        const uint WnodeFlagTracedGuid = 0x00020000;
        const uint EventControlCodeEnableProvider = 1;
        const uint EventControlCodeStop = 1;
        const int EventFilterTypeEventId = unchecked((int)0x80000200);
        const int EventEnablePropertyIgnoreKeyword0 = 1;

        struct Frame
        {
            public long Time;
            public int Pid;
        }

        static readonly Guid DxgkProvider = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");

        static string UserKey()
        {
            try { return WindowsIdentity.GetCurrent().User.Value; }
            catch (Exception) { return Environment.UserName; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WNODE_HEADER
        {
            public uint BufferSize;
            public uint ProviderId;
            public ulong HistoricalContext;
            public ulong TimeStamp;
            public Guid Guid;
            public uint ClientContext;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize;
            public uint MinimumBuffers;
            public uint MaximumBuffers;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint FlushTimer;
            public uint EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers;
            public uint FreeBuffers;
            public uint EventsLost;
            public uint BuffersWritten;
            public uint LogBuffersLost;
            public uint RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset;
            public uint LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_HEADER
        {
            public ushort Size;
            public ushort FieldTypeFlags;
            public byte Type;
            public byte Level;
            public ushort Version;
            public int ThreadId;
            public int ProcessId;
            public long TimeStamp;
            public Guid Guid;
            public uint KernelTime;
            public uint UserTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ETW_BUFFER_CONTEXT
        {
            public byte ProcessorNumber;
            public byte Alignment;
            public ushort LoggerId;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE
        {
            public EVENT_TRACE_HEADER Header;
            public uint InstanceId;
            public uint ParentInstanceId;
            public Guid ParentGuid;
            public IntPtr MofData;
            public int MofLength;
            public ETW_BUFFER_CONTEXT BufferContext;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TIME_ZONE_INFORMATION
        {
            public uint bias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string standardName;
            [MarshalAs(UnmanagedType.ByValArray, ArraySubType = UnmanagedType.U2, SizeConst = 8)] public ushort[] standardDate;
            public uint standardBias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string daylightName;
            [MarshalAs(UnmanagedType.ByValArray, ArraySubType = UnmanagedType.U2, SizeConst = 8)] public ushort[] daylightDate;
            public uint daylightBias;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize;
            public uint Version;
            public uint ProviderVersion;
            public uint NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint BuffersWritten;
            public uint StartBuffers;
            public uint PointerSize;
            public uint EventsLost;
            public uint CpuSpeedInMHz;
            public IntPtr LoggerName;
            public IntPtr LogFileName;
            public TIME_ZONE_INFORMATION TimeZone;
            public long BootTime;
            public long PerfFreq;
            public long StartTime;
            public uint ReservedFlags;
            public uint BuffersLost;
        }

        delegate void EventRecordCallback(IntPtr record);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct EVENT_TRACE_LOGFILE
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string LogFileName;
            [MarshalAs(UnmanagedType.LPWStr)] public string LoggerName;
            public long CurrentTime;
            public uint BuffersRead;
            public uint ProcessTraceMode;
            public EVENT_TRACE CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public IntPtr BufferCallback;
            public int BufferSize;
            public int Filled;
            public int EventsLost;
            public EventRecordCallback EventCallback;
            public int IsKernelTrace;
            public IntPtr Context;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_FILTER_DESCRIPTOR
        {
            public IntPtr Ptr;
            public int Size;
            public int Type;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ENABLE_TRACE_PARAMETERS
        {
            public uint Version;
            public uint EnableProperty;
            public uint ControlFlags;
            public Guid SourceId;
            public IntPtr EnableFilterDesc;
            public int FilterDescCount;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int StartTraceW(out ulong handle, string name, IntPtr properties);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int ControlTraceW(ulong handle, string name, IntPtr properties, uint code);
        [DllImport("advapi32.dll")]
        static extern int EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong any, ulong all, int timeout, ref ENABLE_TRACE_PARAMETERS parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILE logfile);
        [DllImport("advapi32.dll")]
        static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")]
        static extern int CloseTrace(ulong handle);
        [DllImport("kernel32.dll")]
        static extern bool QueryPerformanceFrequency(out long frequency);

        readonly object sync = new object();
        readonly List<Frame> frames = new List<Frame>();
        readonly Dictionary<int, string> names = new Dictionary<int, string>();
        readonly EventRecordCallback callback;
        readonly long frequency;
        int framesSincePrune;
        ulong session, trace;
        IntPtr properties;
        Thread consumer;
        DateTime lastSample = DateTime.MinValue;
        DateTime retryAfterUtc = DateTime.MinValue;
        volatile bool running;
        string error = "";

        public FpsMonitor()
        {
            callback = OnEvent;
            if (!QueryPerformanceFrequency(out frequency) || frequency <= 0) frequency = Stopwatch.Frequency;
            try { StopStaleSession(); } catch (Exception) { } // clean up a session left by a crash
        }

        public bool Running { get { return running; } }

        /// <summary>Last failure reason, or an empty string while the session is healthy.</summary>
        public string Error
        {
            get { lock (sync) return error; }
        }

        public void Start()
        {
            if (running && consumer != null && consumer.IsAlive) return;
            if (DateTime.UtcNow < retryAfterUtc) return; // a failed session should not retry every second
            if (running) Stop();
            try
            {
                OpenSession();
                lock (sync) { frames.Clear(); names.Clear(); error = ""; }
                framesSincePrune = 0;
                lastSample = DateTime.UtcNow;
                retryAfterUtc = DateTime.MinValue;
                running = true;
            }
            catch (Exception ex)
            {
                lock (sync) error = ex.Message;
                Stop();
                retryAfterUtc = DateTime.UtcNow.AddSeconds(30);
            }
        }

        public void Stop()
        {
            running = false;
            if (trace != 0)
            {
                try { CloseTrace(trace); } catch (Exception) { }
                trace = 0;
            }
            if (session != 0)
            {
                try { if (properties != IntPtr.Zero) ControlTraceW(session, SessionName, properties, EventControlCodeStop); } catch (Exception) { }
                session = 0;
            }
            if (properties != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(properties);
                properties = IntPtr.Zero;
            }
            consumer = null;
            lock (sync) { frames.Clear(); }
        }

        /// <summary>
        /// FPS for every process that presented frames since the previous call. Returns null when
        /// less than a quarter second has passed, so the caller can keep its existing numbers.
        /// </summary>
        public List<FpsSample> Sample()
        {
            if (!running) return null;
            var now = DateTime.UtcNow;
            if ((now - lastSample).TotalSeconds < 0.25) return null;
            lastSample = now;

            var list = new List<FpsSample>();
            lock (sync)
            {
                if (frames.Count == 0) return list;

                long newest = frames[0].Time;
                for (int i = 1; i < frames.Count; i++) if (frames[i].Time > newest) newest = frames[i].Time;
                long cutoff = newest - frequency; // exactly one second of event timestamps
                long oldest = newest;
                var counts = new Dictionary<int, int>();
                for (int i = 0; i < frames.Count; i++)
                {
                    Frame frame = frames[i];
                    if (frame.Time < cutoff) continue;
                    if (frame.Time < oldest) oldest = frame.Time;
                    int count;
                    counts.TryGetValue(frame.Pid, out count);
                    counts[frame.Pid] = count + 1;
                }

                double span = (newest - oldest) / (double)frequency;
                if (span < 0.5) return list; // still warming up: do not flash a bogus 4 FPS
                if (span > 1.0) span = 1.0;
                foreach (var pair in counts)
                {
                    list.Add(new FpsSample
                    {
                        Pid = pair.Key,
                        Name = ProcessName(pair.Key),
                        Fps = (float)(pair.Value / span)
                    });
                }

                // Keep a minute of history: the expanded Monitoring page also computes
                // 1% / 0.1% lows and jitter over selectable 10/30/60 s windows.
                long keep = newest - frequency * 62;
                frames.RemoveAll(delegate (Frame frame) { return frame.Time < keep; });
            }
            list.Sort(delegate (FpsSample a, FpsSample b) { return b.Fps.CompareTo(a.Fps); });
            return list;
        }

        /// <summary>
        /// Frame-time statistics for one process over the last <paramref name="seconds"/>.
        /// Pauses longer than 500 ms are ignored so alt-tabs and loading screens do not
        /// poison the 1% lows. The 1% low is the mean of the slowest 1% of frame times,
        /// expressed in FPS; 0.1% low is the same for the slowest 0.1%.
        /// </summary>
        public FrameStats StatsFor(int pid, int seconds)
        {
            if (!running || pid <= 0) return null;
            long[] times;
            lock (sync)
            {
                if (frames.Count == 0) return null;
                long newest = frames[0].Time;
                for (int i = 1; i < frames.Count; i++) if (frames[i].Time > newest) newest = frames[i].Time;
                long cutoff = newest - (long)seconds * frequency;
                var list = new List<long>();
                for (int i = 0; i < frames.Count; i++)
                {
                    Frame frame = frames[i];
                    if (frame.Pid == pid && frame.Time >= cutoff) list.Add(frame.Time);
                }
                if (list.Count < 2) return null;
                times = list.ToArray();
            }

            Array.Sort(times);
            var intervals = new List<double>(times.Length - 1);
            for (int i = 1; i < times.Length; i++)
            {
                double ms = (times[i] - times[i - 1]) * 1000.0 / frequency;
                if (ms <= 0 || ms > 500.0) continue; // ignore pauses / loading screens
                intervals.Add(ms);
            }
            if (intervals.Count < 2) return null;
            intervals.Sort();

            int count = intervals.Count;
            int k1 = Math.Max(1, (int)Math.Ceiling(count * 0.01));
            int k01 = Math.Max(1, (int)Math.Ceiling(count * 0.001));
            double worst1 = 0, worst01 = 0, mean = 0;
            for (int i = 0; i < count; i++) mean += intervals[i];
            for (int i = count - k1; i < count; i++) worst1 += intervals[i];
            for (int i = count - k01; i < count; i++) worst01 += intervals[i];
            mean /= count;
            double variance = 0;
            for (int i = 0; i < count; i++)
            {
                double d = intervals[i] - mean;
                variance += d * d;
            }
            variance /= count;

            return new FrameStats
            {
                OnePercentLow = (float)(1000.0 / (worst1 / k1)),
                PointOnePercentLow = (float)(1000.0 / (worst01 / k01)),
                JitterMs = (float)Math.Sqrt(variance),
                Samples = count
            };
        }

        void OpenSession()
        {
            StopStaleSession();

            int size = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            int total = size + (SessionName.Length + 1) * 2;
            properties = Marshal.AllocHGlobal(total);
            for (int i = 0; i < total; i++) Marshal.WriteByte(properties, i, 0);

            var props = new EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = (uint)total;
            props.Wnode.ClientContext = 1; // QPC timestamps
            props.Wnode.Flags = WnodeFlagTracedGuid;
            props.LogFileMode = EventTraceRealTimeMode;
            props.FlushTimer = 1;
            props.BufferSize = 64;
            props.MinimumBuffers = 32;
            props.MaximumBuffers = 128;
            props.LoggerNameOffset = (uint)size;
            Marshal.StructureToPtr(props, properties, false);

            byte[] name = System.Text.Encoding.Unicode.GetBytes(SessionName + "\0");
            Marshal.Copy(name, 0, new IntPtr(properties.ToInt64() + size), name.Length);

            int status = StartTraceW(out session, SessionName, properties);
            if (status != 0) throw new Exception("ETW StartTrace " + status);
            var started = (EVENT_TRACE_PROPERTIES)Marshal.PtrToStructure(properties, typeof(EVENT_TRACE_PROPERTIES));

            EnablePresentProvider(started.Wnode.Guid);

            var logfile = new EVENT_TRACE_LOGFILE();
            logfile.LoggerName = SessionName;
            logfile.ProcessTraceMode = ProcessTraceModeEventRecord | ProcessTraceModeRealTime;
            logfile.EventCallback = callback;
            trace = OpenTraceW(ref logfile);
            if (trace == ulong.MaxValue)
            {
                int err = Marshal.GetLastWin32Error();
                throw new Exception("ETW OpenTrace " + err);
            }

            consumer = new Thread(delegate ()
            {
                try { ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero); }
                catch (Exception) { }
            });
            consumer.IsBackground = true;
            consumer.Name = "FPS ETW";
            consumer.Start();
        }

        void StopStaleSession()
        {
            int size = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            int total = size + (SessionName.Length + 1) * 2;
            IntPtr buffer = Marshal.AllocHGlobal(total);
            try
            {
                for (int i = 0; i < total; i++) Marshal.WriteByte(buffer, i, 0);
                var props = new EVENT_TRACE_PROPERTIES();
                props.Wnode.BufferSize = (uint)total;
                props.LoggerNameOffset = (uint)size;
                Marshal.StructureToPtr(props, buffer, false);
                byte[] name = System.Text.Encoding.Unicode.GetBytes(SessionName + "\0");
                Marshal.Copy(name, 0, new IntPtr(buffer.ToInt64() + size), name.Length);
                ControlTraceW(0, SessionName, buffer, EventControlCodeStop); // ignore "not found"
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        void EnablePresentProvider(Guid sessionGuid)
        {
            // Only Present_Info is needed: one event per displayed frame.
            const int filterSize = 4 + 2;
            IntPtr filter = Marshal.AllocHGlobal(filterSize);
            IntPtr descriptor = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(EVENT_FILTER_DESCRIPTOR)));
            try
            {
                Marshal.WriteByte(filter, 0, 1); // FilterIn = TRUE
                Marshal.WriteByte(filter, 1, 0);
                Marshal.WriteInt16(filter, 2, 1);
                Marshal.WriteInt16(filter, 4, unchecked((short)EventPresentInfo));

                var desc = new EVENT_FILTER_DESCRIPTOR();
                desc.Ptr = filter;
                desc.Size = filterSize;
                desc.Type = EventFilterTypeEventId;
                Marshal.StructureToPtr(desc, descriptor, false);

                var parameters = new ENABLE_TRACE_PARAMETERS();
                parameters.Version = 2;
                parameters.EnableProperty = EventEnablePropertyIgnoreKeyword0;
                parameters.SourceId = sessionGuid;
                parameters.EnableFilterDesc = descriptor;
                parameters.FilterDescCount = 1;

                var provider = DxgkProvider;
                int status = EnableTraceEx2(session, ref provider, EventControlCodeEnableProvider, 0, 0, 0, 0, ref parameters);
                if (status != 0) throw new Exception("ETW EnableTrace " + status);
            }
            finally
            {
                Marshal.FreeHGlobal(descriptor);
                Marshal.FreeHGlobal(filter);
            }
        }

        void OnEvent(IntPtr record)
        {
            try
            {
                // EVENT_HEADER: ProcessId at 12, ProviderId at 24, Id at 40.
                if (Marshal.ReadInt16(record, 40) != EventPresentInfo) return;
                Guid provider = (Guid)Marshal.PtrToStructure(new IntPtr(record.ToInt64() + 24), typeof(Guid));
                if (provider != DxgkProvider) return;
                int pid = Marshal.ReadInt32(record, 12);
                if (pid <= 0) return;
                long stamp = Marshal.ReadInt64(record, 16); // QPC, same clock as QueryPerformanceFrequency
                lock (sync)
                {
                    frames.Add(new Frame { Time = stamp, Pid = pid });
                    if (++framesSincePrune >= 2048)
                    {
                        framesSincePrune = 0;
                        if (frames.Count > 64)
                        {
                            long newest = frames[frames.Count - 1].Time;
                            long keep = newest - frequency * 62;
                            frames.RemoveAll(delegate (Frame frame) { return frame.Time < keep; });
                        }
                    }
                }
            }
            catch (Exception) { }
        }

        string ProcessName(int pid)
        {
            string name;
            lock (sync)
            {
                if (names.TryGetValue(pid, out name)) return name;
            }
            try
            {
                name = Process.GetProcessById(pid).ProcessName;
            }
            catch (Exception)
            {
                name = "PID " + pid;
            }
            lock (sync) names[pid] = name;
            return name;
        }
    }
}

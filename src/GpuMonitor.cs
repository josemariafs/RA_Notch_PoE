using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Gili
{
    /// <summary>
    /// GPU utilisation and dedicated VRAM from the Windows "GPU Engine" / "GPU Adapter Memory"
    /// performance counters (PDH). Works for NVIDIA, AMD and Intel without administrator rights.
    /// </summary>
    class GpuMonitor : IDisposable
    {
        const uint PdhFmtDouble = 0x00000200;
        const uint PdhMoreData = 0x800007D2;

        [StructLayout(LayoutKind.Sequential)]
        struct FMT_COUNTERVALUE
        {
            public uint CStatus;
            public double DoubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FMT_COUNTERVALUE_ITEM
        {
            public IntPtr Name;
            public FMT_COUNTERVALUE Value;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string dataSource, IntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        IntPtr query, engines, memory;
        bool failed, primed;
        float usage;
        double vramGb;

        public bool Available { get { return !failed; } }
        public float Usage { get { return usage; } }
        public double VramGb { get { return vramGb; } }

        public GpuMonitor()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { failed = true; return; }
                if (PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines) != 0 ||
                    PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out memory) != 0)
                {
                    failed = true;
                    Close();
                    return;
                }
                PdhCollectQueryData(query); // prime the rate counters
            }
            catch (Exception)
            {
                failed = true;
                Close();
            }
        }

        public void Sample()
        {
            if (failed) return;
            try
            {
                if (PdhCollectQueryData(query) != 0)
                {
                    failed = true;
                    Close();
                    return;
                }
                if (!primed) { primed = true; return; }

                string[] engineNames;
                double[] engineValues;
                if (!Read(engines, out engineNames, out engineValues)) return;

                // Group the 3D engines by adapter (LUID) and report the busiest one. This keeps the
                // number meaningful on laptops with both an iGPU and a discrete GPU.
                var byLuid = new Dictionary<string, double>();
                string activeLuid = null;
                double best = 0;
                for (int i = 0; i < engineNames.Length; i++)
                {
                    string name = engineNames[i];
                    if (name == null || name.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string luid = Luid(name);
                    if (luid == null) continue;
                    double sum;
                    byLuid.TryGetValue(luid, out sum);
                    sum += engineValues[i];
                    byLuid[luid] = sum;
                    if (sum > best) { best = sum; activeLuid = luid; }
                }
                usage = (float)Math.Max(0, Math.Min(1, best / 100.0));
                vramGb = 0;

                if (activeLuid != null)
                {
                    string[] memNames;
                    double[] memValues;
                    if (Read(memory, out memNames, out memValues))
                    {
                        for (int i = 0; i < memNames.Length; i++)
                        {
                            if (memNames[i] == null || Luid(memNames[i]) != activeLuid) continue;
                            vramGb = memValues[i] / 1073741824.0;
                            break;
                        }
                    }
                }
            }
            catch (Exception)
            {
                failed = true;
                Close();
            }
        }

        static string Luid(string name)
        {
            // Engine instances look like "..._luid_0x..._0x..._phys_0_eng_..."; adapter
            // memory instances look like "luid_0x..._0x..._phys_0" (no leading underscore).
            int i = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            i += 5;
            int j = name.IndexOf("_phys_", i, StringComparison.OrdinalIgnoreCase);
            return j > i ? name.Substring(i, j - i) : name.Substring(i);
        }

        static bool Read(IntPtr counter, out string[] names, out double[] values)
        {
            names = new string[0];
            values = new double[0];
            uint size = 0, count = 0;
            uint status = PdhGetFormattedCounterArray(counter, PdhFmtDouble, ref size, out count, IntPtr.Zero);
            if (status == 0 && count == 0) return false;
            if (status != PdhMoreData && status != 0) return false;
            if (size == 0) return false;

            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                status = PdhGetFormattedCounterArray(counter, PdhFmtDouble, ref size, out count, buffer);
                if (status != 0) return false;
                int itemSize = Marshal.SizeOf(typeof(FMT_COUNTERVALUE_ITEM));
                names = new string[count];
                values = new double[count];
                for (int i = 0; i < count; i++)
                {
                    var item = (FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(
                        new IntPtr(buffer.ToInt64() + (long)i * itemSize), typeof(FMT_COUNTERVALUE_ITEM));
                    names[i] = item.Name == IntPtr.Zero ? null : Marshal.PtrToStringUni(item.Name);
                    // 0 = valid, 1 = new data; everything else is an invalid/stale sample.
                    values[i] = item.Value.CStatus <= 1 ? item.Value.DoubleValue : 0;
                }
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        void Close()
        {
            if (query != IntPtr.Zero)
            {
                try { PdhCloseQuery(query); } catch (Exception) { }
                query = IntPtr.Zero;
            }
            engines = memory = IntPtr.Zero;
        }

        public void Dispose()
        {
            failed = true;
            Close();
        }
    }
}

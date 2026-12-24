using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace FrameBar
{
    /// <summary>
    /// Samples CPU, GPU and RAM entirely through built-in Windows facilities.
    /// No WMI calls and no background service are used.
    /// </summary>
    internal sealed class SystemSampler : IDisposable
    {
        private readonly Thread _thread;
        private volatile bool _stopping;
        private volatile float _cpu = -1f;
        private volatile float _gpu = -1f;
        private volatile float _ram = -1f;
        private PerformanceCounter _cpuCounter;

        public float Cpu { get { return _cpu; } }
        public float Gpu { get { return _gpu; } }
        public float Ram { get { return _ram; } }

        public SystemSampler()
        {
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Name = "FrameBar system sampler";
            _thread.Priority = ThreadPriority.BelowNormal;
            _thread.Start();
        }

        private void Run()
        {
            PerformanceCounterCategory gpuCategory = null;
            Dictionary<string, double> previousGpu = null;
            long previousGpuStamp = 0;
            Stopwatch sw = new Stopwatch();

            try
            {
                try
                {
                    _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                    _cpuCounter.NextValue();
                }
                catch
                {
                    _cpuCounter = null;
                }

                var memory = new Native.MEMORYSTATUSEX();
                if (Native.GlobalMemoryStatusEx(memory))
                    _ram = ClampPercent(memory.dwMemoryLoad);

                while (!_stopping)
                {
                    sw.Restart();

                    if (_cpuCounter != null)
                    {
                        try
                        {
                            float v = _cpuCounter.NextValue();
                            if (!float.IsNaN(v) && !float.IsInfinity(v))
                                _cpu = ClampPercent(v);
                        }
                        catch
                        {
                            // Keep the last valid sample. Some systems block
                            // performance counters while a game is starting.
                        }
                    }

                    try
                    {
                        if (gpuCategory == null)
                            gpuCategory = new PerformanceCounterCategory("GPU Engine");

                        Dictionary<string, double> current = ReadGpu(gpuCategory);
                        long stamp = Stopwatch.GetTimestamp();
                        if (current != null && previousGpu != null && stamp > previousGpuStamp)
                        {
                            double elapsed = (stamp - previousGpuStamp) / (double)Stopwatch.Frequency;
                            if (elapsed > 0.15)
                            {
                                _gpu = ComputeGpuUtilization(previousGpu, current, elapsed);
                            }
                        }
                        if (current != null)
                        {
                            previousGpu = current;
                            previousGpuStamp = stamp;
                        }
                    }
                    catch
                    {
                        // GPU counters are present on Windows 10/11, but a
                        // particular display driver may not expose them.
                    }

                    try
                    {
                        var memoryNow = new Native.MEMORYSTATUSEX();
                        if (Native.GlobalMemoryStatusEx(memoryNow))
                            _ram = ClampPercent(memoryNow.dwMemoryLoad);
                    }
                    catch { }

                    int slept = (int)sw.ElapsedMilliseconds;
                    int remaining = 1000 - slept;
                    while (remaining > 0 && !_stopping)
                    {
                        int chunk = Math.Min(remaining, 100);
                        Thread.Sleep(chunk);
                        remaining -= chunk;
                    }
                }
            }
            finally
            {
                try { if (_cpuCounter != null) _cpuCounter.Dispose(); } catch { }
            }
        }

        private static Dictionary<string, double> ReadGpu(PerformanceCounterCategory category)
        {
            InstanceDataCollectionCollection data = category.ReadCategory();
            InstanceDataCollection utilization = null;
            foreach (InstanceDataCollection collection in data.Values)
            {
                if (string.Equals(collection.CounterName, "Utilization Percentage",
                        StringComparison.OrdinalIgnoreCase))
                {
                    utilization = collection;
                    break;
                }
            }
            if (utilization == null) return null;

            var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (InstanceData instance in utilization.Values)
            {
                string key = EngineKey(instance.InstanceName);
                if (key == null) continue;
                double previous;
                totals.TryGetValue(key, out previous);
                totals[key] = previous + instance.Sample.RawValue;
            }
            return totals;
        }

        /// <summary>
        /// One GPU engine's counter is the sum of every process using that
        /// engine. Its raw value is accumulated busy time in 100 ns units.
        /// Windows reports the busiest engine as overall GPU utilisation, not
        /// the sum of every engine (which can exceed 100% on a single frame).
        /// </summary>
        internal static float ComputeGpuUtilization(Dictionary<string, double> previous,
            Dictionary<string, double> current, double elapsedSeconds)
        {
            if (previous == null || current == null || elapsedSeconds <= 0) return 0f;
            double busiest = 0;
            foreach (KeyValuePair<string, double> kv in current)
            {
                double old;
                if (!previous.TryGetValue(kv.Key, out old)) continue;
                double delta = kv.Value - old;
                if (delta <= 0) continue;
                double percent = delta / 10000000.0 / elapsedSeconds * 100.0;
                if (percent > busiest) busiest = percent;
            }
            if (busiest < 0) busiest = 0;
            if (busiest > 100) busiest = 100;
            return (float)busiest;
        }

        internal static string EngineKey(string instanceName)
        {
            if (string.IsNullOrEmpty(instanceName)) return null;
            int a = instanceName.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (a < 0) return null;
            // Keep physical adapter, engine number and engine type; drop only
            // the process-specific pid prefix so instances of one engine add
            // up while different engines stay separate.
            return instanceName.Substring(a).ToLowerInvariant();
        }

        private static float ClampPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return -1f;
            if (value < 0) return 0f;
            if (value > 100) return 100f;
            return (float)value;
        }

        public void Dispose()
        {
            _stopping = true;
            try { if (_thread.IsAlive) _thread.Join(1500); } catch { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace FrameBar
{
    internal struct FrameStat
    {
        public bool Valid;
        public float Fps;
        public float Low1;
        public float FrameMs;
        public int Samples;
    }

    /// <summary>
    /// Keeps a few seconds of presented-frame intervals per process. PresentMon
    /// emits one row per presented frame; arrival order is the display order.
    /// </summary>
    internal sealed class FrameStore
    {
        private struct Entry
        {
            public double Time;
            public float Ms;
        }

        private readonly object _gate = new object();
        private readonly Dictionary<int, Queue<Entry>> _frames = new Dictionary<int, Queue<Entry>>();

        public void Add(int pid, float frameMs)
        {
            if (pid <= 0 || frameMs <= 0f || frameMs > 5000f) return;
            double now = Now;
            lock (_gate)
            {
                Queue<Entry> queue;
                if (!_frames.TryGetValue(pid, out queue))
                {
                    queue = new Queue<Entry>();
                    _frames[pid] = queue;
                }
                queue.Enqueue(new Entry { Time = now, Ms = frameMs });
                while (queue.Count > 0 && queue.Peek().Time < now - 4.5)
                    queue.Dequeue();
                while (queue.Count > 6000)
                    queue.Dequeue();
            }
        }

        public FrameStat Snapshot(int pid)
        {
            var result = new FrameStat();
            if (pid <= 0) return result;
            double now = Now;
            lock (_gate)
            {
                Queue<Entry> queue;
                if (!_frames.TryGetValue(pid, out queue) || queue.Count < 2) return result;

                // FPS and average frame time use the last 750 ms. Keep roughly
                // three seconds for the 1% low calculation.
                double recentStart = now - 0.75;
                double lowStart = now - 3.0;
                double sum = 0;
                int recentCount = 0;
                double latest = -1000;
                var slow = new List<float>();

                foreach (Entry e in queue)
                {
                    if (e.Time > latest) latest = e.Time;
                    if (e.Time >= recentStart)
                    {
                        sum += e.Ms;
                        recentCount++;
                    }
                    if (e.Time >= lowStart) slow.Add(e.Ms);
                }
                if (recentCount < 2 || now - latest > 0.65) return result;

                double averageMs = sum / recentCount;
                if (averageMs <= 0) return result;

                result.Valid = true;
                result.FrameMs = (float)averageMs;
                result.Fps = (float)(1000.0 / averageMs);
                result.Samples = recentCount;

                if (slow.Count >= 30)
                {
                    slow.Sort();
                    int n = Math.Max(1, (int)Math.Ceiling(slow.Count * 0.01));
                    double slowSum = 0;
                    for (int i = 0; i < n; i++)
                        slowSum += slow[slow.Count - 1 - i];
                    double slowAvg = slowSum / n;
                    if (slowAvg > 0) result.Low1 = (float)(1000.0 / slowAvg);
                }
                return result;
            }
        }

        public void Reset(int pid)
        {
            lock (_gate) { _frames.Remove(pid); }
        }

        private static double Now
        {
            get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; }
        }
    }
}

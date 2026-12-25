using System;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Threading;

namespace FrameBar
{
    internal enum NetworkState
    {
        Sampling,
        Ready,
        NoLink,
        Unavailable
    }

    internal sealed class NetworkSample
    {
        public readonly NetworkState State;
        public readonly double DownloadBytesPerSecond;
        public readonly double UploadBytesPerSecond;

        public NetworkSample(NetworkState state, double downloadBytesPerSecond, double uploadBytesPerSecond)
        {
            State = state;
            DownloadBytesPerSecond = Sanitize(downloadBytesPerSecond);
            UploadBytesPerSecond = Sanitize(uploadBytesPerSecond);
        }

        private static double Sanitize(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0) return 0;
            return value;
        }

        public static NetworkSample Sampling()
        {
            return new NetworkSample(NetworkState.Sampling, 0, 0);
        }

        public static NetworkSample Ready(double downloadBytesPerSecond, double uploadBytesPerSecond)
        {
            return new NetworkSample(NetworkState.Ready, downloadBytesPerSecond, uploadBytesPerSecond);
        }

        public static NetworkSample NoLink()
        {
            return new NetworkSample(NetworkState.NoLink, 0, 0);
        }

        public static NetworkSample Unavailable()
        {
            return new NetworkSample(NetworkState.Unavailable, 0, 0);
        }
    }

    internal sealed class NetworkCounters
    {
        public readonly bool HasLink;
        public readonly long ReceivedBytes;
        public readonly long SentBytes;

        public NetworkCounters(bool hasLink, long receivedBytes, long sentBytes)
        {
            HasLink = hasLink;
            ReceivedBytes = receivedBytes;
            SentBytes = sentBytes;
        }
    }

    /// <summary>
    /// Estimates real receive/transmit throughput from the byte counters of all
    /// active non-loopback network adapters. It never opens sockets or sends
    /// traffic, so sampling does not affect the numbers it reports.
    /// </summary>
    internal sealed class NetworkMonitor : IDisposable
    {
        private readonly Thread _thread;
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);
        private readonly int _intervalMs;
        private readonly Func<NetworkCounters> _reader;
        private volatile bool _stopping;
        private bool _wakeDisposed;
        private volatile NetworkSample _sample = NetworkSample.Sampling();

        public NetworkSample Latest { get { return _sample; } }

        public NetworkMonitor(int intervalMs)
            : this(intervalMs, null)
        {
        }

        /// <summary>The reader is injectable so rate calculations can be tested without real traffic.</summary>
        internal NetworkMonitor(int intervalMs, Func<NetworkCounters> reader)
        {
            _intervalMs = Math.Max(100, Math.Min(60000, intervalMs));
            _reader = reader ?? ReadSystemCounters;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Name = "FrameBar network speed";
            _thread.Priority = ThreadPriority.BelowNormal;
            _thread.Start();
        }

        private void Run()
        {
            long previousStamp = 0;
            long previousReceived = 0;
            long previousSent = 0;
            bool hasPrevious = false;
            while (!_stopping)
            {
                NetworkCounters now = null;
                bool failed = false;
                try { now = _reader(); }
                catch { failed = true; }
                long stamp = Stopwatch.GetTimestamp();

                if (failed || now == null)
                {
                    _sample = NetworkSample.Unavailable();
                    hasPrevious = false;
                }
                else if (!now.HasLink)
                {
                    _sample = NetworkSample.NoLink();
                    hasPrevious = false;
                }
                else if (!hasPrevious)
                {
                    // The first reading only establishes a baseline.
                    _sample = NetworkSample.Sampling();
                    previousStamp = stamp;
                    previousReceived = now.ReceivedBytes;
                    previousSent = now.SentBytes;
                    hasPrevious = true;
                }
                else
                {
                    double elapsed = (stamp - previousStamp) / (double)Stopwatch.Frequency;
                    long receivedDelta = now.ReceivedBytes - previousReceived;
                    long sentDelta = now.SentBytes - previousSent;
                    // Counters can reset when the adapter reconnects. Never show
                    // a negative or unsigned-wraparound rate for that interval.
                    double down = elapsed > 0 && receivedDelta > 0 ? receivedDelta / elapsed : 0;
                    double up = elapsed > 0 && sentDelta > 0 ? sentDelta / elapsed : 0;
                    _sample = NetworkSample.Ready(down, up);
                    previousStamp = stamp;
                    previousReceived = now.ReceivedBytes;
                    previousSent = now.SentBytes;
                    hasPrevious = true;
                }

                if (_stopping) break;
                _wake.WaitOne(_intervalMs);
            }
        }

        internal static NetworkCounters ReadSystemCounters()
        {
            long received = 0;
            long sent = 0;
            bool hasLink = false;
            NetworkInterface[] adapters;
            try { adapters = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { return new NetworkCounters(false, 0, 0); }
            for (int i = 0; i < adapters.Length; i++)
            {
                NetworkInterface adapter = adapters[i];
                if (adapter == null || adapter.OperationalStatus != OperationalStatus.Up) continue;
                NetworkInterfaceType type = adapter.NetworkInterfaceType;
                if (type == NetworkInterfaceType.Loopback || type == NetworkInterfaceType.Tunnel) continue;
                string description = adapter.Description ?? "";
                if (description.IndexOf("tunnel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    description.IndexOf("wintun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    description.IndexOf("teredo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    description.IndexOf("pseudo-interface", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    description.IndexOf("loopback", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                try
                {
                    IPInterfaceStatistics stats = adapter.GetIPStatistics();
                    received += stats.BytesReceived;
                    sent += stats.BytesSent;
                    hasLink = true;
                }
                catch
                {
                    // A driver may expose an operational interface without byte
                    // statistics. Keep summing the other active adapters.
                }
            }
            return new NetworkCounters(hasLink, received, sent);
        }

        public void Dispose()
        {
            if (_wakeDisposed) return;
            _stopping = true;
            _wake.Set();
            bool exited = false;
            try
            {
                if (Thread.CurrentThread == _thread) return;
                if (_thread.IsAlive) _thread.Join(1000);
                exited = !_thread.IsAlive;
            }
            catch { }
            // Only close the wait handle once the worker can no longer use it.
            if (exited)
            {
                _wakeDisposed = true;
                try { _wake.Dispose(); } catch { }
            }
        }
    }
}

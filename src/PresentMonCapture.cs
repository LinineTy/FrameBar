using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace FrameBar
{
    /// <summary>
    /// Owns the bundled PresentMon console helper. PresentMon observes ETW
    /// present events and emits one CSV row for each presented frame.
    /// </summary>
    internal sealed class PresentMonCapture : IDisposable
    {
        private readonly object _gate = new object();
        private Process _process;
        private System.IO.FileStream _helperGuard;
        private int _generation;
        private int _pid;
        private bool _running;
        private bool _hasHeader;
        private int _pidIndex = 1;
        private int _msIndex = 9;
        private int _droppedIndex = 6;
        private string _error = "";
        private bool _exited;
        private bool _loggedFirstFrame;
        private string _lastLoggedStderr = "";

        public Action<int, float> FrameArrived;

        public bool Running
        {
            get { lock (_gate) return _running; }
        }

        public string Error
        {
            get { lock (_gate) return _error; }
        }

        public bool Start(string helperPath, int pid)
        {
            return Start(helperPath, pid, null);
        }

        /// <summary>
        /// Starts the helper and takes ownership of <paramref name="helperGuard"/>,
        /// the read-only handle on which the SHA-256 check was performed. The
        /// handle denies writers/deleters and is held until this capture's
        /// process exits, closing the verify-then-launch race.
        /// </summary>
        public bool Start(string helperPath, int pid, System.IO.FileStream helperGuard)
        {
            Stop();
            if (string.IsNullOrEmpty(helperPath) || !System.IO.File.Exists(helperPath))
            {
                DisposeGuard(helperGuard);
                SetError("找不到 FPS 采集组件。");
                return false;
            }
            if (pid <= 0)
            {
                DisposeGuard(helperGuard);
                SetError("没有可监测的进程。");
                return false;
            }

            int generation;
            lock (_gate)
            {
                generation = ++_generation;
                _pid = pid;
                _error = "";
                _hasHeader = false;
                _pidIndex = 1;
                _msIndex = 9;
                _droppedIndex = 6;
                _loggedFirstFrame = false;
                _lastLoggedStderr = "";
                _exited = false;
            }

            // ETW session names are machine-wide, while FrameBar's mutex is
            // per Windows session. Include the session id so two signed-in
            // users cannot stop each other's capture.
            string args = "--process_id " + pid.ToString(CultureInfo.InvariantCulture) +
                " --session_name FrameBar-" + Process.GetCurrentProcess().SessionId.ToString(CultureInfo.InvariantCulture) +
                " --stop_existing_session" +
                " --output_stdout --no_console_stats --v1_metrics" +
                " --no_track_gpu --no_track_input --exclude_dropped" +
                " --terminate_on_proc_exit";
            DiagnosticLog.Info("PresentMon 启动：pid=" + pid + "，helper=" + helperPath);
            DiagnosticLog.Info("PresentMon 参数：" + args);

            var psi = new ProcessStartInfo(helperPath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            var process = new Process();
            process.StartInfo = psi;
            process.EnableRaisingEvents = true;
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) OnLine(generation, e.Data);
            };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) OnErrorLine(generation, e.Data);
            };
            process.Exited += delegate
            {
                string log = null;
                System.IO.FileStream guard = null;
                lock (_gate)
                {
                    if (generation != _generation) return;
                    _exited = true;
                    _running = false;
                    guard = _helperGuard;
                    _helperGuard = null;
                    if (_error.Length == 0)
                        _error = "FPS 采集进程已退出。";
                    log = "PresentMon 已退出：pid=" + pid + "，" + _error;
                }
                DisposeGuard(guard);
                DiagnosticLog.Warn(log);
            };

            try
            {
                process.Start();
            }
            catch (Exception ex)
            {
                SetError("无法启动 FPS 采集：" + ex.Message);
                DiagnosticLog.Error("无法启动 PresentMon：" + ex);
                try { process.Dispose(); } catch { }
                DisposeGuard(helperGuard);
                return false;
            }

            bool attached = false;
            lock (_gate)
            {
                if (generation == _generation && !_exited)
                {
                    _process = process;
                    _running = true;
                    _helperGuard = helperGuard;
                    helperGuard = null;
                    attached = true;
                }
                else if (generation == _generation && _error.Length == 0)
                {
                    _error = "FPS 采集进程已退出。";
                }
            }
            if (!attached)
            {
                DisposeGuard(helperGuard);
                try { if (!process.HasExited) process.Kill(); } catch { }
                try { process.Dispose(); } catch { }
                return false;
            }

            try
            {
                try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                return true;
            }
            catch (Exception ex)
            {
                System.IO.FileStream guard = null;
                lock (_gate)
                {
                    if (generation == _generation)
                    {
                        _running = false;
                        _exited = true;
                        if (_error.Length == 0) _error = "无法启动 FPS 采集：" + ex.Message;
                        if (_process == process)
                        {
                            _process = null;
                            guard = _helperGuard;
                            _helperGuard = null;
                        }
                    }
                }
                DisposeGuard(guard);
                try { if (!process.HasExited) process.Kill(); } catch { }
                try { process.Dispose(); } catch { }
                DisposeGuard(helperGuard);
                DiagnosticLog.Error("无法读取 PresentMon 输出：" + ex);
                return false;
            }
        }

        private void SetError(string message)
        {
            lock (_gate) { _error = message ?? ""; }
        }

        private void OnErrorLine(int generation, string line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) return;
            string lower = trimmed.ToLowerInvariant();
            bool first = false;
            lock (_gate)
            {
                if (generation != _generation) return;
                if (trimmed != _lastLoggedStderr)
                {
                    _lastLoggedStderr = trimmed;
                    first = true;
                }
            }
            if (first)
            {
                string shown = trimmed.Length > 260 ? trimmed.Substring(0, 260) : trimmed;
                DiagnosticLog.Warn("PresentMon 输出：" + shown);
            }
            if (lower.StartsWith("warning:")) return;
            if (lower.Contains("error") || lower.Contains("failed") || lower.Contains("denied"))
            {
                if (trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
                    trimmed = trimmed.Substring(6).Trim();
                if (trimmed.Length > 260) trimmed = trimmed.Substring(0, 260);
                lock (_gate)
                {
                    if (generation == _generation) _error = trimmed;
                }
            }
        }

        private void OnLine(int generation, string line)
        {
            int pidColumn;
            int msIndex;
            int droppedIndex;
            int targetPid;
            lock (_gate)
            {
                if (generation != _generation || !_running) return;
                if (line.Length > 0 && line[0] == '\uFEFF') line = line.Substring(1);
                if (!_hasHeader)
                {
                    if (!line.StartsWith("Application,", StringComparison.Ordinal)) return;
                    string[] header = line.Split(',');
                    int foundPid = -1, foundMs = -1, foundDropped = -1;
                    for (int i = 0; i < header.Length; i++)
                    {
                        string name = header[i].Trim().Trim('"');
                        if (string.Equals(name, "ProcessID", StringComparison.OrdinalIgnoreCase)) foundPid = i;
                        else if (string.Equals(name, "msBetweenPresents", StringComparison.OrdinalIgnoreCase)) foundMs = i;
                        else if (string.Equals(name, "Dropped", StringComparison.OrdinalIgnoreCase)) foundDropped = i;
                    }
                    if (foundPid < 0 || foundMs < 0) return;
                    _pidIndex = foundPid;
                    _msIndex = foundMs;
                    _droppedIndex = foundDropped;
                    _hasHeader = true;
                    DiagnosticLog.Info("PresentMon 表头已解析：pid列=" + foundPid + "，帧间隔列=" + foundMs);
                    return;
                }
                if (line.Length == 0) return;
                pidColumn = _pidIndex;
                msIndex = _msIndex;
                droppedIndex = _droppedIndex;
                targetPid = _pid;
            }

            string[] fields = line.Split(',');
            if (fields.Length <= msIndex || fields.Length <= pidColumn) return;
            // v1 CSV output pads narrow columns with trailing spaces.  In
            // PresentMon 2.6.1 the Dropped cell is formatted as "0   ", so an
            // exact comparison with "0" would silently reject every frame.
            if (droppedIndex >= 0 && droppedIndex < fields.Length &&
                !string.Equals(fields[droppedIndex].Trim(), "0", StringComparison.Ordinal)) return;
            int rowPid;
            if (!int.TryParse(fields[pidColumn], NumberStyles.Integer, CultureInfo.InvariantCulture, out rowPid))
                return;
            if (rowPid != targetPid) return;
            float frameMs;
            if (!float.TryParse(fields[msIndex], NumberStyles.Float, CultureInfo.InvariantCulture, out frameMs))
                return;
            if (frameMs <= 0f || frameMs > 5000f) return;
            if (!_loggedFirstFrame)
            {
                _loggedFirstFrame = true;
                DiagnosticLog.Info("PresentMon 收到第一帧：pid=" + rowPid + "，帧间隔=" +
                    frameMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms");
            }
            Action<int, float> handler = FrameArrived;
            if (handler != null) handler(rowPid, frameMs);
        }

        public void Stop()
        {
            Process p;
            System.IO.FileStream guard;
            lock (_gate)
            {
                _generation++;
                _running = false;
                _pid = 0;
                _error = "";
                _exited = false;
                p = _process;
                _process = null;
                guard = _helperGuard;
                _helperGuard = null;
            }
            if (p != null)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        p.WaitForExit(900);
                    }
                }
                catch { }
                try { p.Dispose(); } catch { }
            }
            DisposeGuard(guard);
        }

        private static void DisposeGuard(System.IO.FileStream guard)
        {
            if (guard == null) return;
            try { guard.Dispose(); } catch { }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}

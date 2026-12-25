using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using FrameBar;

static class ParserTests
{
    static int failed = 0;
    static void Assert(bool ok, string label) { Console.WriteLine((ok ? "PASS " : "FAIL ") + label); if (!ok) failed++; }

    static void Main()
    {
        if (Environment.GetCommandLineArgs().Length > 1)
        {
            // Optional non-admin smoke test: the helper should launch, fail
            // to start its ETW session, and report a useful error instead of
            // leaving a process behind.
            string helper = Environment.GetCommandLineArgs()[1];
            var live = new PresentMonCapture();
            int gotFrames = 0;
            live.FrameArrived = delegate { Interlocked.Increment(ref gotFrames); };
            var guard = new System.IO.FileStream(helper, System.IO.FileMode.Open,
                System.IO.FileAccess.Read, System.IO.FileShare.Read);
            bool started;
            try
            {
                started = live.Start(helper, 1, guard);
                guard = null; // PresentMonCapture owns/released it.
            }
            finally
            {
                if (guard != null) guard.Dispose();
            }
            Thread.Sleep(1800);
            Console.WriteLine("started=" + started + " running=" + live.Running + " frames=" + gotFrames);
            Console.WriteLine("error=" + live.Error);
            Assert(gotFrames == 0, "no frames from a non-admin capture attempt");
            Assert(!live.Running, "failed helper process does not stay running");
            Assert(live.Error.Length > 0, "helper failure exposes a diagnostic");
            live.Dispose();
            return;
        }

        var capture = new PresentMonCapture();
        var frames = new List<KeyValuePair<int, float>>();
        capture.FrameArrived = delegate(int pid, float ms) { frames.Add(new KeyValuePair<int, float>(pid, ms)); };
        var t = typeof(PresentMonCapture);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        t.GetField("_generation", flags).SetValue(capture, 1);
        t.GetField("_running", flags).SetValue(capture, true);
        t.GetField("_pid", flags).SetValue(capture, 4242);
        var onLine = t.GetMethod("OnLine", flags);
        // These are the literal padded header/row shapes emitted by
        // PresentMon 2.6.1 with --v1_metrics.  The Dropped cell ends in three
        // spaces; the old exact "0" comparison rejected every real frame.
        onLine.Invoke(capture, new object[] { 1, "Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped        ,TimeInSeconds,msInPresentAPI,msBetweenPresents ,AllowsTearing,PresentMode" });
        onLine.Invoke(capture, new object[] { 1, "game.exe,4242,0x0000000000ABC000,DXGI,1,0,0   ,1.230000000000,0.420000000000,6.944000000000        ,1,Hardware: Independent Flip" });
        onLine.Invoke(capture, new object[] { 1, "game.exe,4242,0x0000000000ABC000,DXGI,1,0,0   ,1.237000000000,0.410000000000,6.881000000000        ,1,Hardware: Independent Flip" });
        onLine.Invoke(capture, new object[] { 1, "other.exe,9999,0x0000000000DEF000,DXGI,1,0,0   ,1.240000000000,0.310000000000,5.000000000000        ,1,Composed: Flip" });
        onLine.Invoke(capture, new object[] { 1, "game.exe,4242,0x0000000000ABC000,DXGI,1,0,1   ,1.243000000000,0.410000000000,6.900000000000        ,1,Hardware: Independent Flip" });
        onLine.Invoke(capture, new object[] { 1, "game.exe,4242,0x0000000000ABC000,DXGI,1,0,0   ,1.250000000000,NA,NA        ,1,Hardware: Independent Flip" });
        Assert(frames.Count == 2, "parses padded PresentMon 2.6.1 rows for the target pid");
        Assert(frames.Count == 2 && Math.Abs(frames[0].Value - 6.944f) < 0.0001f, "parses invariant frame interval with padding");

        var store = new FrameStore();
        for (int i = 0; i < 180; i++) store.Add(4242, 6.944f);
        FrameStat s = store.Snapshot(4242);
        Assert(s.Valid, "aggregate is valid after recent frames");
        Assert(Math.Abs(s.Fps - 144.008f) < 0.2f, "FPS from mean interval (" + s.Fps.ToString("0.00") + ")");
        Assert(s.Low1 > 0f, "1% low is populated");
        Assert(s.FrameMs > 6.9f && s.FrameMs < 7.0f, "frame time is in ms");
        Assert(!store.Snapshot(9999).Valid, "no signal for another pid");
        Thread.Sleep(700);
        Assert(!store.Snapshot(4242).Valid, "signal expires when frames stop");
        Console.WriteLine(failed == 0 ? "ALL TESTS PASSED" : failed + " TEST(S) FAILED");
        Environment.ExitCode = failed;
    }
}

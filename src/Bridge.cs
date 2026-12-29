using System;
using System.Numerics;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;

// Keep reading between rebounds even when Windows throttles Sleep(1)
// for an occluded or minimised window. No busy loop or global timer change.
sealed class PollClock : IDisposable
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern IntPtr CreateWaitableTimerExW(IntPtr security, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr callback, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    readonly IntPtr timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 2, 0x100002);
    public void Next()
    {
        long due = -10000;
        if (timer == IntPtr.Zero || !SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            Thread.Sleep(1);
        else
            WaitForSingleObject(timer, 8);
    }
    public void Dispose()
    {
        if (timer != IntPtr.Zero)
            CloseHandle(timer);
    }
}
sealed class Bridge : IDisposable
{
    readonly ViGEmClient bus = new();
    readonly IXbox360Controller game;
    public int VirtualSlot { get; private set; } = -1;
    bool connected;
    Pad last;
    public Bridge()
    {
        try
        {
            var before = new bool[4];
            for (int i = 0; i < 4; i++)
                before[i] = Pad.Read(i, out _) == 0;
            game = bus.CreateXbox360Controller();
            game.AutoSubmitReport = false;
            game.Connect();
            connected = true;
            game.ResetReport();
            game.SubmitReport();
            for (int tries = 0; tries < 70 && VirtualSlot < 0; tries++)
            {
                Thread.Sleep(25);
                for (int i = 0; i < 4; i++)
                {
                    if (!before[i] && Pad.GetCaps(1, i, 0, out var cap) == 0 &&
                        cap.vendor == 0x045e && cap.product == 0x028e && Pad.Read(i, out _) == 0)
                        VirtualSlot = i;
                }
            }
            if (VirtualSlot < 0)
                throw new InvalidOperationException("Windows did not report a new Xbox pad. Close other mappers and try again.");
            // The virtual Xbox driver can cache its initial report until it sees
            // a change. Nudge just one raw count (0.003%) then explicitly center.
            game.LeftThumbX = 1;
            game.SubmitReport();
            Thread.Sleep(5);
            game.LeftThumbX = 0;
            game.SubmitReport();
            for (int i = 0; i < 10; i++)
            {
                Thread.Sleep(10);
                if (Pad.Read(VirtualSlot, out var idle) == 0 && idle.x == 0 && idle.y == 0)
                    return;
            }
            throw new Exception("The virtual stick did not start at center. Please start the filter again.");
        }
        catch { Dispose(); throw; }
    }
    public void Forward(Pad p, Vector2 v)
    {
        p.x = (short)(v.X * 32768);
        p.y = (short)(v.Y * 32768);
        if (last.x == p.x && last.y == p.y && last.rx == p.rx && last.ry == p.ry && last.buttons == p.buttons && last.lt == p.lt && last.rt == p.rt)
            return;
        game.LeftThumbX = p.x;
        game.LeftThumbY = p.y;
        game.RightThumbX = p.rx;
        game.RightThumbY = p.ry;
        game.LeftTrigger = p.lt;
        game.RightTrigger = p.rt;
        game.SetButtonsFull(p.buttons);
        game.SubmitReport();
        last = p;
    }
    public void Dispose()
    {
        if (connected)
        {
            try
            {
                game.ResetReport();
                game.SubmitReport();
            }
            catch { }
            try
            {
                game.Disconnect();
            }
            catch { }
            connected = false;
        }
        bus.Dispose();
    }
}
sealed class MonitorLoop
{
    public volatile bool Stop = false;
    public volatile bool WantOutput;
    public volatile string? Error;
    public volatile int Slot = -1, OutSlot = -1;
    public readonly object Gate = new();
    public readonly (double t, Vector2 raw, Vector2 clean)[] Samples = new (double, Vector2, Vector2)[2400];
    public int Head;
    readonly MatchRefresh refresh = new();
    public volatile bool Refreshing;
    public long LastRefresh, LastSkipped;
    public bool Pending => refresh.Waiting;
    public void ObserveMatch(int pid, long now)
    {
        if (refresh.Observe(pid, now))
            RequestRefresh();
    }
    public void RequestRefresh()
    {
        refresh.CancelPending();
        if (WantOutput && Slot > 0 && OutSlot == 0 && !Refreshing)
            refresh.Request(Environment.TickCount64);
    }
    public void ResetMatches() => refresh.Reset();

    // Never restart a USB device. Only disconnect the pad this worker owns.
    // Keep the physical controller in its current slot and leave HidHide alone.
    void ReconnectOutput(ref Bridge? bridge)
    {
        Refreshing = true;
        try
        {
            OutSlot = -1;
            bridge!.Dispose();
            bridge = null;
            // Wait for Windows to publish the removal before adding the new pad.
            long start = Environment.TickCount64;
            while (!Stop && WantOutput)
            {
                long elapsed = Environment.TickCount64 - start;
                if (elapsed >= 300 && Pad.Read(0, out _) != 0)
                {
                    bridge = new Bridge();
                    if (bridge.VirtualSlot != 0)
                        throw new InvalidOperationException("Could not restore Player 1. Check for other controllers and restart setup.");
                    OutSlot = 0;
                    Interlocked.Exchange(ref LastRefresh, Environment.TickCount64);
                    return;
                }
                if (elapsed > 1800)
                    throw new InvalidOperationException("Player 1 did not become free. Check for other controllers and restart setup.");
                Thread.Sleep(20);
            }
        }
        finally { Refreshing = false; }
    }
    public void Run()
    {
        Bridge? b = null;
        using var pace = new PollClock();
        try
        {
            var clock = Stopwatch.StartNew();
            SnapFilter filter = new();
            double check = 0;
            while (!Stop)
            {
                try
                {
                    if (!WantOutput && b != null)
                    {
                        b.Dispose();
                        b = null;
                        OutSlot = -1;
                    }
                    if (WantOutput && b == null && Pad.Read(0, out _) != 0)
                    {
                        b = new Bridge();
                        if (b.VirtualSlot != 0)
                            throw new Exception("Player 1 is in use. Unplug other controllers and try again.");
                        OutSlot = b.VirtualSlot;
                        filter = new();
                    }
                    if (Slot < 0)
                    {
                        Slot = Pad.Find();
                        if (Slot < 0)
                        {
                            Thread.Sleep(100);
                            continue;
                        }
                        filter = new();
                    }
                    double t = clock.Elapsed.TotalMilliseconds;
                    if (t >= check)
                    {
                        check = t + 150;
                        if (!Pad.IsTartarus(Slot))
                        {
                            Slot = -1;
                            b?.Forward(default, default);
                            continue;
                        }
                        if (b != null && (Pad.GetCaps(1, b.VirtualSlot, 0, out var vc) != 0 || vc.vendor != 0x045e || vc.product != 0x028e))
                            throw new Exception("The virtual controller disconnected.");
                    }
                    if (Pad.Read(Slot, out var p) != 0)
                    {
                        b?.Forward(default, default);
                        Slot = -1;
                        continue;
                    }
                    var result = filter.Tick(t, p.Stick);
                    if (b != null && refresh.Waiting)
                    {
                        bool neutral = p.Stick.LengthSquared() <= .04f * .04f && result.LengthSquared() <= .04f * .04f &&
                            p.buttons == 0 && p.lt == 0 && p.rt == 0 && p.rx == 0 && p.ry == 0;
                        if (refresh.Ready(Environment.TickCount64, neutral))
                        {
                            ReconnectOutput(ref b);
                            filter = new();
                            continue; // Get fresh input after the reconnect.
                        }
                        if (!refresh.Waiting && WantOutput)
                            Interlocked.Exchange(ref LastSkipped, Environment.TickCount64);
                    }
                    b?.Forward(p, result);
                    lock (Gate)
                    {
                        Samples[Head] = (t, p.Stick, result);
                        Head = (Head + 1) % Samples.Length;
                    }
                    pace.Next();
                }
                catch (Exception e)
                {
                    WantOutput = false;
                    OutSlot = -1;
                    b?.Dispose();
                    b = null;
                    Error = e.GetBaseException().Message;
                    Thread.Sleep(300);
                }
            }
        }
        finally
        {
            b?.Dispose();
        }
    }
}

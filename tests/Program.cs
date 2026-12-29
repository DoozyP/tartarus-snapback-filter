using System;
using System.Linq;
using System.Numerics;

// These tests use synthetic stick positions and an in-memory HidHide stand-in.
// They never attach to a device or run HidHideCLI.
static class Program
{
    static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    static int Main()
    {
        int count = 0;
        Vector2[] directions = {
            Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY,
            Vector2.Normalize(new Vector2(1, 1)), Vector2.Normalize(new Vector2(-2, 3))
        };

        foreach (var direction in directions)
        {
            foreach (var interval in new double[] { 1, 1.5, 2, 3, 4 })
            {
                for (int i = 0; i < 5; i++)
                {
                    TestRelease(direction, interval, interval * i / 5);
                    count++;
                }
            }
            TestReversal(direction);
        }
        Console.WriteLine($"{count} simulated releases passed, including a 96% rebound.");
        TestSlowTurn();
        TestEarlyRecovery();
        TestTimeout();
        Console.WriteLine("Holds, turns, intentional reversals and recovery passed.");
        TestRoute();
        Console.WriteLine("HidHide simulation passed, including cleanup and conflict handling.");
        return 0;
    }

    static void TestRelease(Vector2 axis, double step, double phase)
    {
        var filter = new SnapFilter();
        for (double t = phase; t <= 140; t += step)
        {
            float amount = t switch
            {
                < 10 => 0,
                < 40 => 1,
                < 42 => .43f,
                < 44 => .10f,
                < 54 => -.96f,
                < 55 => 0,
                < 63 => .46f,
                < 71 => -.38f,
                < 79 => .23f,
                < 86 => -.17f,
                < 94 => .12f,
                < 100 => -.08f,
                < 125 => 0,
                _ => -.65f
            };
            var input = axis * amount;
            var output = filter.Tick(t, input);
            var expected = t >= 42 && t < 125 ? Vector2.Zero : input;
            Assert(output == expected, $"Release failed at {t} ms, interval {step} ms on {axis}.");
        }
    }

    static void TestReversal(Vector2 axis)
    {
        var filter = new SnapFilter();
        Assert(filter.Tick(0, axis) == axis, "First push delayed");
        for (int t = 1; t < 18; t++)
            Assert(filter.Tick(t, -axis) == Vector2.Zero, "Premature reverse movement");
        Assert(filter.Tick(18, -axis) == -axis, "Held reversal did not pass after 17 ms");
    }

    static void TestEarlyRecovery()
    {
        var f = new SnapFilter();
        f.Tick(0, Vector2.UnitX);
        for (int t = 1; t <= 13; t++)
            Assert(f.Tick(t, Vector2.Zero) == Vector2.Zero, "Failed to center");
        Assert(f.Tick(14, Vector2.UnitY) == Vector2.UnitY, "New push blocked after 12 ms of quiet");
    }

    static void TestTimeout()
    {
        var f = new SnapFilter();
        f.Tick(0, -Vector2.UnitX);
        for (int t = 1; t <= 75; t++)
            Assert(f.Tick(t, Vector2.UnitX * .1f) == Vector2.Zero, "Rebound passed early");
        Assert(f.Tick(76, Vector2.UnitX * .1f) == Vector2.UnitX * .1f, "Guard exceeded 75 ms");
    }

    static void TestSlowTurn()
    {
        var filter = new SnapFilter();
        for (int t = 0; t < 500; t++)
        {
            float a = t / 33f;
            var p = new Vector2(MathF.Cos(a), MathF.Sin(a)) * .9f;
            Assert(filter.Tick(t, p) == p, "A continuous turn was suppressed");
        }
    }

    static void TestRoute()
    {
        var path = typeof(Program).Assembly.Location;
        var ids = new[] { @"HID\TEST_PAD", @"USB\TEST_GAME_INTERFACE" };
        const string empty = "--cloak-off\n--inv-off\n";
        string state = empty;
        int writes = 0;
        var route = new Route(args =>
        {
            if (args[0] == "--cloak-state")
                return state;
            writes++;
            if (args[0] == "--inv-on")
            {
                Assert(args.SequenceEqual(new[] { "--inv-on", "--app-reg", path,
                    "--dev-hide", ids[0], "--dev-hide", ids[1], "--cloak-on" }), "Unexpected setup");
                state = $"--inv-on\n--cloak-on\n--app-reg \"{path}\"\n" +
                    string.Join("\n", ids.Select(id => $"--dev-hide \"{id}\""));
            }
            else
            {
                Assert(args.SequenceEqual(new[] { "--cloak-off", "--app-unreg", path,
                    "--dev-unhide", ids[0], "--dev-unhide", ids[1], "--inv-off" }), "Unexpected cleanup");
                state = empty;
            }
            return state;
        })
        {
            TargetPath = path
        };
        route.Start(ids);
        route.Start(ids);
        Assert(route.Applied && writes == 1, "Duplicate setup");
        var owned = state;
        state += "\n--dev-hide \"OTHER\"";
        try
        {
            route.Stop();
        }
        catch (Exception e) when (e.Message.StartsWith("HidHide settings changed")) { }
        Assert(route.Applied && writes == 1, "Overwrote another rule");
        state = owned.Replace(ids[0], ids[0] + "_DIFFERENT");
        try { route.Stop(); } catch (Exception e) when (e.Message.StartsWith("HidHide settings changed")) { }
        Assert(route.Applied && writes == 1, "Mistook a different device for our own");
        state = owned;
        route.Stop();
        Assert(!route.Applied && state == empty && writes == 2, "Cleanup incomplete");
        state = empty + "--app-reg \"Other.exe\"";
        try
        {
            route.Start(ids);
        }
        catch (Exception e) when (e.Message.StartsWith("Other HidHide settings")) { }
        Assert(!route.Applied && writes == 2, "Accepted unrelated rules");
    }
}

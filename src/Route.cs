using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Use inverse mode only with an otherwise empty HidHide installation. Never
// register the composite parent, a keyboard, a mouse or an unrelated controller.
sealed class Route
{
    public const string Game = @"C:\Riot Games\League of Legends\Game\League of Legends.exe";
    internal string TargetPath { get; init; } = Game;
    static readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Nefarius Software Solutions\HidHide");
    public static readonly string? Cli = new[] { root, Path.Combine(root, "x64") }.Select(folder => Path.Combine(folder, "HidHideCLI.exe")).FirstOrDefault(File.Exists);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_ID_List_SizeW(out int length, string? filter, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_ID_ListW(string? filter, [Out] char[] list, int length, int flags);
    const string Usb = @"USB\VID_1532&PID_02EB&MI_00\";
    const string Hid = @"HID\VID_1532&PID_02EB&IG_";
    const string Dinput = @"HID\VID_1532&PID_02EB&MI_00&COL02\";
    public static string[] Devices()
    {
        if (CM_Get_Device_ID_List_SizeW(out int n, null, 0x100) != 0)
            throw new Exception("Windows could not list connected devices.");
        char[] ids = new char[n];
        if (CM_Get_Device_ID_ListW(null, ids, n, 0x100) != 0)
            throw new Exception("The device list changed. Try again.");
        string[] paths = new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(x => x.ToUpperInvariant())
            .Where(s => s.StartsWith(Usb) || s.StartsWith(Hid) || s.StartsWith(Dinput)).ToArray();
        if (paths.Count(p => p.StartsWith(Usb)) != 1 || paths.Count(p => p.StartsWith(Hid)) != 1 || paths.Count(p => p.StartsWith(Dinput)) > 1)
            throw new Exception("Connect just one Tartarus V2 Pro in True Analog mode and try again.");
        return paths;
    }
    readonly Func<string[], string> run;
    public Route(Func<string[], string>? runner = null)
    {
        run = runner ?? Exec;
    }
    static string Exec(string[] args)
    {
        if (Cli == null)
            throw new Exception("HidHide is required to separate the two controllers.");
        var start = new ProcessStartInfo(Cli) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        using var p = Process.Start(start) ?? throw new Exception("Could not start HidHide CLI.");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(6000))
            throw new Exception("HidHide is busy. Close its configuration window and retry.");
        if (p.ExitCode != 0)
            throw new Exception("HidHide is unavailable. Close its configuration window and check the driver.");
        return stdout.Result.Replace("\0", "").TrimStart('\uFEFF');
    }
    static string[] query = { "--cloak-state", "--inv-state", "--dev-list", "--app-list" };
    static string[] Values(string state, string command) => state.Split('\n')
        .Select(x => x.Trim())
        .Where(x => x.StartsWith(command + " ", StringComparison.OrdinalIgnoreCase))
        .Select(x => x.Substring(command.Length).Trim().Trim('"'))
        .ToArray();
    static bool IsEmpty(string state) => state.Contains("--cloak-off") && state.Contains("--inv-off") &&
        Values(state, "--dev-hide").Length == 0 &&
        Values(state, "--app-reg").All(x => x.Equals(Cli, StringComparison.OrdinalIgnoreCase));
    bool OnlyOurs(string state, string[] paths)
    {
        var apps = Values(state, "--app-reg");
        var devices = Values(state, "--dev-hide");
        return state.Contains("--inv-on") && apps.Length == 1 &&
            apps[0].Equals(TargetPath, StringComparison.OrdinalIgnoreCase) &&
            devices.Length == paths.Length && paths.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(devices);
    }
    string[] mine = Array.Empty<string>();
    public bool Applied => mine.Length > 0;
    public void Start(string[] devices)
    {
        if (!File.Exists(TargetPath))
            throw new Exception("The League game folder has changed.");
        var state = run(query);
        if (OnlyOurs(state, devices) && state.Contains("--cloak-on"))
        {
            mine = devices;
            return;
        }
        if (!IsEmpty(state))
            throw new Exception("Other HidHide settings found. Nothing changed. Use a separate, empty configuration.");
        var command = new List<string> { "--inv-on", "--app-reg", TargetPath };
        foreach (var id in devices)
        {
            command.Add("--dev-hide");
            command.Add(id);
        }
        command.Add("--cloak-on");
        mine = devices;
        run(command.ToArray());
        var applied = run(query);
        if (!OnlyOurs(applied, devices) || !applied.Contains("--cloak-on"))
            throw new Exception("Could not verify the rule for League. Check HidHide before playing.");
    }
    public void Stop()
    {
        if (!Applied)
            return;
        var state = run(query);
        if (!IsEmpty(state))
        {
            if (!OnlyOurs(state, mine))
                throw new Exception("HidHide settings changed. Check the League rule in HidHide before playing.");
            var args = new List<string> { "--cloak-off", "--app-unreg", TargetPath };
            foreach (var id in mine)
            {
                args.Add("--dev-unhide");
                args.Add(id);
            }
            args.Add("--inv-off");
            run(args.ToArray());
            if (!IsEmpty(run(query)))
                throw new Exception("Check the League rule in HidHide. The settings could not be restored.");
        }
        mine = Array.Empty<string>();
    }
}

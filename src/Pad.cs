using System;
using System.Numerics;
using System.Runtime.InteropServices;
[StructLayout(LayoutKind.Sequential)]
struct Pad
{
    public uint packet;
    public ushort buttons;
    public byte lt, rt;
    public short x, y, rx, ry;
    public Vector2 Stick => new Vector2(x, y) / 32768f;
    [StructLayout(LayoutKind.Sequential)]
    public struct Caps
    {
        public byte type, sub;
        public ushort flags, buttons;
        public byte lt, rt;
        public short x, y, rx, ry;
        public ushort lm, rm;
        public ushort vendor, product, revision, unused;
        public uint extra;
    }
    [DllImport("xinput1_4.dll", EntryPoint = "#108", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern uint GetCaps(uint reserved, int slot, uint flags, out Caps caps);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern uint Read(int slot, out Pad pad);
    public static bool IsTartarus(int slot) => GetCaps(1, slot, 0, out var c) == 0 && c.vendor == 0x1532 && c.product == 0x02EB;
    public static int Find()
    {
        int id = -1;
        for (int i = 0; i < 4; i++)
        {
            if (!IsTartarus(i))
                continue;
            if (id != -1)
                return -1;
            id = i;
        }
        return id;
    }
}

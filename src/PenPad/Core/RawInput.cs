using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace PenPad.Core;

/// <summary>
/// 直接向驱动要笔的位置。高漫的笔在 Windows Ink 下不一定驱动系统光标，
/// 所以圆盘/笔迹提示的位置必须以 HID 原始坐标为准，GetCursorPos 只做兜底。
/// </summary>
internal sealed class RawPenTracker : IDisposable
{
    private const int WM_INPUT = 0x00FF;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIDI_DEVICENAME = 0x20000007;
    private const uint RIDI_DEVICEINFO = 0x2000000B;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint RIDEV_REMOVE = 0x00000001;

    private const uint RIM_TYPEMOUSE = 0;
    private const uint RIM_TYPEHID = 2;

    private const ushort MOUSE_MOVE_ABSOLUTE = 0x8000;
    private const ushort MOUSE_VIRTUAL_DESKTOP = 0x4000;

    private const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78, SM_CYVIRTUALSCREEN = 79;

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICELIST
    {
        public IntPtr hDevice;
        public uint dwType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RID_DEVICE_INFO
    {
        public uint cbSize;
        public uint dwType;
        public uint dwVendorId;
        public uint dwProductId;
        public uint dwVersionNumber;
        public ushort usUsagePage;
        public ushort usUsage;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputDeviceList(IntPtr list, ref uint count, uint size);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint command, IntPtr data, ref uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    private readonly HwndSource _source;
    private readonly int _headerSize;
    private IntPtr _buffer;
    private int _bufferSize;

    private readonly Dictionary<IntPtr, string> _names = new();

    public int X { get; private set; }
    public int Y { get; private set; }
    public bool HasPos { get; private set; }
    public DateTime LastAt { get; private set; } = DateTime.MinValue;
    public string LastDevice { get; private set; } = "";
    /// <summary>
    /// 最近一次“真实鼠标”活动。PenPad 自己调用 SetCursorPos 不会产生 RawInput，
    /// 所以这个时间只会被物理鼠标/触控板推进，用来给「光标跟随笔尖」做输入仲裁。
    /// </summary>
    public DateTime LastMouseAt { get; private set; } = DateTime.MinValue;
    public bool PenDown { get; private set; }
    /// <summary>HID byte[1]：bit0=笔尖，bit1=在板范围内（本机实测推断）。</summary>
    public int Buttons { get; private set; }
    public bool InRange { get; private set; }
    public int Pressure { get; private set; }
    public string LastReport { get; private set; } = "";
    public int RawMinX { get; set; }
    public int RawMaxX { get; set; } = 32767;
    public int RawMinY { get; set; }
    public int RawMaxY { get; set; } = 32767;
    public string DeviceFilter { get; set; } = "";
    public bool Verbose { get; set; }

    private int _hidReports;
    private DateTime _lastHidLog = DateTime.MinValue;
    private int _mouseAccum;
    private DateTime _mouseAccumAt = DateTime.MinValue;

    public RawPenTracker()
    {
        _headerSize = Marshal.SizeOf<RAWINPUTHEADER>();
        var parameters = new HwndSourceParameters("PenPadRawInput")
        {
            PositionX = 0,
            PositionY = 0,
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);

        var devices = new[]
        {
            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = _source.Handle },
            new RAWINPUTDEVICE { usUsagePage = 0x0D, usUsage = 0x01, dwFlags = RIDEV_INPUTSINK, hwndTarget = _source.Handle },
            new RAWINPUTDEVICE { usUsagePage = 0x0D, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = _source.Handle },
            new RAWINPUTDEVICE { usUsagePage = 0x0D, usUsage = 0x04, dwFlags = RIDEV_INPUTSINK, hwndTarget = _source.Handle },
        };

        bool ok = RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        Log.Write($"rawinput register -> {ok} (lastErr={Marshal.GetLastWin32Error()})");
    }

    public void Dispose()
    {
        try
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
        }
        catch { }
        try
        {
            var off = new[]
            {
                new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_REMOVE },
                new RAWINPUTDEVICE { usUsagePage = 0x0D, usUsage = 0x01, dwFlags = RIDEV_REMOVE },
                new RAWINPUTDEVICE { usUsagePage = 0x0D, usUsage = 0x02, dwFlags = RIDEV_REMOVE },
                new RAWINPUTDEVICE { usUsagePage = 0x0D, usUsage = 0x04, dwFlags = RIDEV_REMOVE },
            };
            RegisterRawInputDevices(off, (uint)off.Length, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        }
        catch { }
        try { _source.RemoveHook(WndProc); } catch { }
        try { _source.Dispose(); } catch { }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_INPUT)
        {
            try { HandleInput(lParam); }
            catch (Exception ex) { Log.Error("rawinput 解析失败", ex); }
            handled = true;
            return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    private void HandleInput(IntPtr hRawInput)
    {
        uint size = 0;
        if (GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, (uint)_headerSize) == uint.MaxValue || size == 0)
            return;

        if (_buffer == IntPtr.Zero || _bufferSize < (int)size)
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _bufferSize = Math.Max((int)size, 2048);
            _buffer = Marshal.AllocHGlobal(_bufferSize);
        }

        uint got = GetRawInputData(hRawInput, RID_INPUT, _buffer, ref size, (uint)_headerSize);
        if (got == uint.MaxValue || got == 0) return;

        uint type = (uint)Marshal.ReadInt32(_buffer, 0);
        IntPtr device = Marshal.ReadIntPtr(_buffer, 8);

        if (type == RIM_TYPEMOUSE)
        {
            int off = _headerSize;
            ushort flags = (ushort)Marshal.ReadInt16(_buffer, off);
            int lx = Marshal.ReadInt32(_buffer, off + 12);
            int ly = Marshal.ReadInt32(_buffer, off + 16);

            // 相对位移 = 物理鼠标/触控板；绝对报告可能是数位板“鼠标模式”。
            // 两种都记录，但排除高漫笔设备本身，避免笔一动就把跟随逻辑自己停掉。
            bool moved = (flags & MOUSE_MOVE_ABSOLUTE) != 0 || lx != 0 || ly != 0;
            if (moved)
            {
                string mouseDev = NameOf(device);
                if (!IsTabletDevice(mouseDev)) NoteMouseActivity(flags, lx, ly);
            }

            if ((flags & MOUSE_MOVE_ABSOLUTE) == 0) return;
            bool virtualDesktop = (flags & MOUSE_VIRTUAL_DESKTOP) != 0;
            int vx = virtualDesktop ? GetSystemMetrics(SM_XVIRTUALSCREEN) : 0;
            int vy = virtualDesktop ? GetSystemMetrics(SM_YVIRTUALSCREEN) : 0;
            int vw = virtualDesktop ? GetSystemMetrics(SM_CXVIRTUALSCREEN) : GetSystemMetrics(0);
            int vh = virtualDesktop ? GetSystemMetrics(SM_CYVIRTUALSCREEN) : GetSystemMetrics(1);

            int x = vx + (int)Math.Round(lx / 65535.0 * vw);
            int y = vy + (int)Math.Round(ly / 65535.0 * vh);
            string name = NameOf(device);
            if (!FilterOk(name)) return;

            X = x; Y = y; LastAt = DateTime.UtcNow; LastDevice = name; HasPos = true;
            if (Verbose) Log.Write($"RAW mouse abs ({lx},{ly}) -> ({x},{y})");
            return;
        }

        if (type != RIM_TYPEHID) return;

        int hidOff = _headerSize;
        uint sizeHid = (uint)Marshal.ReadInt32(_buffer, hidOff);
        uint count = (uint)Marshal.ReadInt32(_buffer, hidOff + 4);
        int dataOff = hidOff + 8;
        if (count == 0 || sizeHid == 0) return;

        int len = (int)(sizeHid * count);
        if (len < 0 || len > 128) len = 0;
        _hidReports++;

        string dev = NameOf(device);
        if (!FilterOk(dev)) return;

        var sb = new StringBuilder();
        for (int i = 0; i < Math.Min(len, 16); i++)
            sb.Append(Marshal.ReadByte(_buffer, dataOff + i).ToString("X2")).Append(' ');
        LastReport = sb.ToString().TrimEnd();

        if (Verbose && ((_hidReports <= 8) || (DateTime.UtcNow - _lastHidLog).TotalMilliseconds >= 150))
        {
            _lastHidLog = DateTime.UtcNow;
            Log.Write($"RAW hid dev={Tail(dev)} sizeHid={sizeHid} cnt={count} bytes=[{LastReport}]");
        }

        // 本机实测：tablethid 报告 [0]=0x08 [1]=按键/笔尖 [2..3]=X [4..5]=Y
        // [6..7]=压感 [8]=倾斜X [9]=倾斜Y。不同固件可能略有偏移，所以保留原始报告日志。
        if (sizeHid < 6) return;

        // ReadU16 的第二个参数是「绝对缓冲区上限」，不是报告长度；
        // dataOff 是缓冲区里的绝对偏移，所以这里传 dataOff + len。
        int rawX = ReadU16(dataOff + 2, dataOff + len);
        int rawY = ReadU16(dataOff + 4, dataOff + len);
        int buttons = Marshal.ReadByte(_buffer, dataOff + 1);
        int pressure = sizeHid >= 8 ? ReadU16(dataOff + 6, dataOff + len) : 0;

        int spanX = RawMaxX - RawMinX;
        int spanY = RawMaxY - RawMinY;
        if (spanX <= 0) spanX = 32767;
        if (spanY <= 0) spanY = 32767;

        // 数位板默认映射到主屏；高漫驱动的工作区域也是按主屏/所选屏幕映射。
        // 如果用虚拟桌面宽度，接了副屏/虚拟屏时坐标会被放大到屏幕外。
        int screenW = GetSystemMetrics(0);
        int screenH = GetSystemMetrics(1);
        int sx = (int)Math.Round((rawX - RawMinX) / (double)spanX * screenW);
        int sy = (int)Math.Round((rawY - RawMinY) / (double)spanY * screenH);

        X = Math.Clamp(sx, -screenW, screenW * 2);
        Y = Math.Clamp(sy, -screenH, screenH * 2);
        LastAt = DateTime.UtcNow;
        LastDevice = dev;
        HasPos = true;
        Buttons = buttons;
        PenDown = (buttons & 0x01) != 0;
        InRange = (buttons & 0x02) != 0;
        Pressure = pressure;

        if (Verbose)
            Log.Write($"RAW hid pen raw=({rawX},{rawY}) -> ({X},{Y}) buttons=0x{buttons:X2} " +
                      $"down={PenDown} inRange={InRange} pressure={Pressure}");
    }

    private int ReadU16(int offset, int limit)
    {
        if (offset < 0 || offset + 1 >= limit) return 0;
        return Marshal.ReadByte(_buffer, offset) | (Marshal.ReadByte(_buffer, offset + 1) << 8);
    }

    private bool FilterOk(string name)
        => string.IsNullOrWhiteSpace(DeviceFilter) ||
           name.IndexOf(DeviceFilter, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>
    /// 只把“像样的一次移动”算成鼠标活动：单手小抖动（手掌蹭触控板）不算，
    /// 免得写字时手掌误触就把「光标跟随笔尖」停掉。
    /// </summary>
    private void NoteMouseActivity(ushort flags, int lx, int ly)
    {
        var now = DateTime.UtcNow;
        int dist = (flags & MOUSE_MOVE_ABSOLUTE) != 0 ? 999 : Math.Abs(lx) + Math.Abs(ly);
        if (dist >= 3)
        {
            LastMouseAt = now;
            _mouseAccum = 0;
            return;
        }
        if (dist <= 0) return;

        if ((now - _mouseAccumAt).TotalMilliseconds > 250)
        {
            _mouseAccumAt = now;
            _mouseAccum = 0;
        }
        _mouseAccum += dist;
        if (_mouseAccum >= 9)
        {
            LastMouseAt = _mouseAccumAt;
            _mouseAccum = 0;
        }
    }

    /// <summary>高漫笔 / tablethid / 虚拟数位板：它们不是“鼠标”，不参与鼠标仲裁。</summary>
    private static bool IsTabletDevice(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return name.Contains("tablethid", StringComparison.OrdinalIgnoreCase)
            || name.Contains("VID_256C", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Gaomon", StringComparison.OrdinalIgnoreCase)
            || name.Contains("VIRTUAL_DIGITIZER", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Pen stylus", StringComparison.OrdinalIgnoreCase);
    }

    private string NameOf(IntPtr hDevice)
    {
        if (_names.TryGetValue(hDevice, out var s)) return s;
        s = DeviceName(hDevice);
        _names[hDevice] = s;
        return s;
    }

    private static string DeviceName(IntPtr hDevice)
    {
        try
        {
            uint size = 0;
            if (GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, IntPtr.Zero, ref size) == uint.MaxValue || size == 0)
                return "";
            IntPtr p = Marshal.AllocHGlobal((int)size * 2);
            try
            {
                size = (uint)((int)size);
                if (GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, p, ref size) == uint.MaxValue) return "";
                return Marshal.PtrToStringUni(p) ?? "";
            }
            finally { Marshal.FreeHGlobal(p); }
        }
        catch { return ""; }
    }

    private static string Tail(string path)
    {
        if (string.IsNullOrEmpty(path)) return "(unknown)";
        var parts = path.Split('#');
        return parts.Length >= 3 ? string.Join("#", parts[^3..]) : path;
    }

    public static void EnumerateDevices()
    {
        uint count = 0;
        GetRawInputDeviceList(IntPtr.Zero, ref count, (uint)Marshal.SizeOf<RAWINPUTDEVICELIST>());
        if (count == 0) return;

        int size = Marshal.SizeOf<RAWINPUTDEVICELIST>();
        IntPtr list = Marshal.AllocHGlobal(size * (int)count);
        try
        {
            uint n = count;
            GetRawInputDeviceList(list, ref n, (uint)size);
            Log.Write($"rawinput: {n} 个设备");
            for (int i = 0; i < (int)n; i++)
            {
                var e = Marshal.PtrToStructure<RAWINPUTDEVICELIST>(list + i * size);
                string name = DeviceName(e.hDevice);
                string kind = e.dwType switch { 0 => "MOUSE", 1 => "KEYBOARD", 2 => "HID", _ => "?" };
                string extra = "";
                if (e.dwType == 2)
                {
                    var info = new RID_DEVICE_INFO { cbSize = (uint)Marshal.SizeOf<RID_DEVICE_INFO>() };
                    IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf<RID_DEVICE_INFO>());
                    try
                    {
                        Marshal.StructureToPtr(info, p, false);
                        uint cb = (uint)Marshal.SizeOf<RID_DEVICE_INFO>();
                        if (GetRawInputDeviceInfo(e.hDevice, RIDI_DEVICEINFO, p, ref cb) != uint.MaxValue)
                        {
                            var got = Marshal.PtrToStructure<RID_DEVICE_INFO>(p);
                            extra = $" vid=0x{got.dwVendorId:X4} pid=0x{got.dwProductId:X4} page=0x{got.usUsagePage:X2} usage=0x{got.usUsage:X2}";
                        }
                    }
                    finally { Marshal.FreeHGlobal(p); }
                }
                Log.Write($"  {kind,-8} {name}{extra}");
            }
        }
        finally { Marshal.FreeHGlobal(list); }
    }
}

internal static class PenSource
{
    public static RawPenTracker? Tracker;
    public static string Mode = "auto";

    public static (int x, int y) Get()
    {
        if (Mode != "cursor" && Tracker is { HasPos: true })
            return (Tracker.X, Tracker.Y);
        return Native.GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);
    }

    public static string Describe()
    {
        var cursor = Native.GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);
        string raw = Tracker is { HasPos: true } ? $"raw=({Tracker.X},{Tracker.Y})" : "raw=n/a";
        return $"cursor=({cursor.Item1},{cursor.Item2}) {raw} mode={Mode}";
    }
}

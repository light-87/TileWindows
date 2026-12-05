// TileWindows - press one key and every open window on each screen gets an equal share of that screen.
// 2 windows on a screen = halves, 6 = a 3x2 grid, 7 = 4 on top and 3 below, and so on.
// Minimized windows are left alone and don't count. Each monitor is tiled on its own.
//
// Build with the C# compiler that ships with Windows (see build.cmd). That compiler is C# 5,
// so this file avoids $"" strings, the ?. operator and other newer syntax.
//
// Usage:
//   TileWindows.exe                      tray icon + F6 hotkey
//   TileWindows.exe --hotkey Win+F6      any key, with optional Ctrl / Alt / Shift / Win
//   TileWindows.exe --gap 8              leave 8 px between windows and around the edges
//   TileWindows.exe --dry-run            write the plan to %TEMP%\TileWindows-report.txt, move nothing
//   TileWindows.exe --only 123,456       tile only these window handles (decimal) and report where
//                                        they landed; for testing without touching your real windows
// Running it again while it's already running just tiles once and exits.
//
// It uses RegisterHotKey only: no keyboard hook and no synthetic key presses, so anti-cheat
// software has nothing to object to. It does nothing while a fullscreen game or video is in front.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Reflection;

// Shown in the exe's Properties > Details tab, so the file says what it is and who made it.
[assembly: AssemblyTitle("TileWindows")]
[assembly: AssemblyDescription("TileWindows: one key tiles every open window into an equal grid")]
[assembly: AssemblyCompany("light-87")]
[assembly: AssemblyProduct("TileWindows")]
[assembly: AssemblyCopyright("Copyright (c) 2026 light-87. MIT License. github.com/light-87/TileWindows")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: AssemblyInformationalVersion("1.0.1")]

static class Program
{
    public static uint HotKeyMods = 0;
    public static Keys HotKey = Keys.F6;
    public static string HotKeyName = "F6";
    public static int Gap = 0;
    public static string[] Args;

    [STAThread]
    static int Main(string[] args)
    {
        // Per-monitor DPI aware before any window exists, so every coordinate below is in real pixels,
        // even when two monitors use different scaling.
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Args = args;

        bool dry = args.Contains("--dry-run");
        HashSet<long> only = null;
        try
        {
            string v = Value(args, "--only");
            if (v != null) only = new HashSet<long>(v.Split(',').Select(s => long.Parse(s.Trim())));
            v = Value(args, "--gap");
            if (v != null) Gap = Math.Max(0, int.Parse(v));
            v = Value(args, "--hotkey");
            if (v != null) ParseHotKey(v);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message + "\n\nExample: TileWindows.exe --hotkey Ctrl+Alt+T --gap 8", "TileWindows");
            return 1;
        }

        if (dry || only != null)
        {
            List<string> report = Tiler.Tile(dry, only);
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "TileWindows-report.txt"), report);
            return 0;
        }

        bool first;
        Mutex mutex = new Mutex(true, @"Local\TileWindowsHotkey", out first);
        if (!first) { Tiler.Tile(false, null); return 0; }   // already running: this launch just tiles once
        Application.Run(new TrayApp());
        GC.KeepAlive(mutex);
        return 0;
    }

    static string Value(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        if (i < 0) return null;
        if (i + 1 >= args.Length) throw new ArgumentException(name + " needs a value.");
        return args[i + 1];
    }

    // "Ctrl+Alt+T", "Win+F6", "F9". The last part is the key, the rest are modifiers.
    static void ParseHotKey(string text)
    {
        string[] parts = text.Split('+').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        if (parts.Length == 0) throw new ArgumentException("Empty --hotkey.");
        uint mods = 0;
        List<string> names = new List<string>();
        for (int i = 0; i < parts.Length - 1; i++)
        {
            string p = parts[i].ToLowerInvariant();
            if (p == "ctrl" || p == "control") { mods |= 0x2; names.Add("Ctrl"); }
            else if (p == "alt") { mods |= 0x1; names.Add("Alt"); }
            else if (p == "shift") { mods |= 0x4; names.Add("Shift"); }
            else if (p == "win" || p == "windows") { mods |= 0x8; names.Add("Win"); }
            else throw new ArgumentException("Unknown modifier '" + parts[i] + "'. Use Ctrl, Alt, Shift or Win.");
        }
        string keyText = parts[parts.Length - 1];
        if (keyText.Length == 1 && char.IsDigit(keyText[0])) keyText = "D" + keyText;   // "1" -> Keys.D1
        Keys key;
        if (!Enum.TryParse(keyText, true, out key) || key == Keys.None)
            throw new ArgumentException("Unknown key '" + parts[parts.Length - 1] + "'.");
        HotKeyMods = mods;
        HotKey = key;
        names.Add(parts[parts.Length - 1].ToUpperInvariant());
        HotKeyName = string.Join("+", names);
    }
}

class HotkeyWindow : NativeWindow
{
    public event Action Pressed;
    public HotkeyWindow() { CreateHandle(new CreateParams()); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && Pressed != null) Pressed();   // WM_HOTKEY
        base.WndProc(ref m);
    }
}

class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "TileWindows";
    readonly NotifyIcon icon;
    readonly HotkeyWindow hotkey;
    readonly ToolStripMenuItem startup;

    public TrayApp()
    {
        hotkey = new HotkeyWindow();
        bool ok = Native.RegisterHotKey(hotkey.Handle, 1, Program.HotKeyMods | 0x4000 /* MOD_NOREPEAT */, (uint)Program.HotKey);
        hotkey.Pressed += TileNow;

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Tile windows now (" + Program.HotKeyName + ")", null, delegate { TileNow(); });
        startup = new ToolStripMenuItem("Start with Windows");
        startup.Checked = StartsWithWindows();
        startup.Click += delegate { SetStartWithWindows(!startup.Checked); startup.Checked = StartsWithWindows(); };
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, delegate { ExitThread(); });

        icon = new NotifyIcon();
        icon.Icon = MakeIcon();
        icon.Text = "TileWindows: press " + Program.HotKeyName;
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += delegate { TileNow(); };
        icon.Visible = true;
        if (!ok)
            icon.ShowBalloonTip(6000, "TileWindows", Program.HotKeyName + " is already used by another app, so the key won't work. " +
                "Start TileWindows with --hotkey to pick another key, or double-click this icon to tile.", ToolTipIcon.Warning);
    }

    void TileNow()
    {
        if (Native.FullscreenAppInFront()) return;   // game or fullscreen video: leave everything alone
        try { Tiler.Tile(false, null); } catch { }   // one odd window must never kill the hotkey
    }

    static string RunCommand()
    {
        // The same options this copy was started with, so --hotkey and --gap survive a restart.
        StringBuilder s = new StringBuilder("\"" + Application.ExecutablePath + "\"");
        foreach (string a in Program.Args) s.Append(a.Contains(" ") ? " \"" + a + "\"" : " " + a);
        return s.ToString();
    }

    static bool StartsWithWindows()
    {
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
            return k != null && k.GetValue(RunName) != null;
    }

    static void SetStartWithWindows(bool on)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) k.SetValue(RunName, RunCommand());
            else k.DeleteValue(RunName, false);
        }
    }

    protected override void ExitThreadCore()
    {
        Native.UnregisterHotKey(hotkey.Handle, 1);
        hotkey.DestroyHandle();
        icon.Visible = false;
        icon.Dispose();
        base.ExitThreadCore();
    }

    // A small 2x2 grid, drawn here so the exe needs no icon file.
    static Icon MakeIcon()
    {
        int s = SystemInformation.SmallIconSize.Width;
        Bitmap bmp = new Bitmap(s, s);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            int gap = Math.Max(1, s / 8), half = (s - gap) / 2;
            using (Brush blue = new SolidBrush(Color.FromArgb(0x19, 0x76, 0xD2)))
            using (Brush light = new SolidBrush(Color.FromArgb(0xE8, 0xE8, 0xE8)))
            {
                g.FillRectangle(blue, 0, 0, half, half);
                g.FillRectangle(light, half + gap, 0, s - half - gap, half);
                g.FillRectangle(light, 0, half + gap, half, s - half - gap);
                g.FillRectangle(light, half + gap, half + gap, s - half - gap, s - half - gap);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}

static class Tiler
{
    class Win
    {
        public IntPtr H;
        public string Title, Proc;
        public Native.RECT Frame;   // what you see on screen (no invisible borders)
        public int Cx { get { return (Frame.L + Frame.R) / 2; } }
        public int Cy { get { return (Frame.T + Frame.B) / 2; } }
    }

    public static List<string> Tile(bool dry, HashSet<long> only)
    {
        List<string> report = new List<string>();
        int self = Process.GetCurrentProcess().Id;
        Dictionary<IntPtr, List<Win>> byMonitor = new Dictionary<IntPtr, List<Win>>();
        List<IntPtr> monitorOrder = new List<IntPtr>();

        Native.EnumWindows(delegate (IntPtr h, IntPtr l)
        {
            if (only != null && !only.Contains(h.ToInt64())) return true;
            if (!Eligible(h, self)) return true;
            Win w = new Win();
            w.H = h;
            w.Frame = Native.FrameRect(h);
            w.Title = Native.Title(h);
            w.Proc = Native.ProcessName(h);
            IntPtr mon = Native.MonitorFromWindow(h, 2);   // MONITOR_DEFAULTTONEAREST
            if (!byMonitor.ContainsKey(mon)) { byMonitor[mon] = new List<Win>(); monitorOrder.Add(mon); }
            byMonitor[mon].Add(w);
            return true;
        }, IntPtr.Zero);

        foreach (IntPtr mon in monitorOrder)
        {
            Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
            Native.GetMonitorInfo(mon, ref mi);
            Native.RECT work = mi.rcWork;   // the screen minus the taskbar
            int outer = Program.Gap / 2;   // half the gap around the edges
            work.L += outer; work.T += outer; work.R -= (Program.Gap - outer); work.B -= (Program.Gap - outer);
            int workW = work.R - work.L, workH = work.B - work.T;
            List<Win> list = byMonitor[mon];
            int n = list.Count;
            // 1-3 windows: one row. 4-8: two rows. 9-15: three rows. Wide screens suit more columns than rows.
            int rows = Math.Max(1, (int)Math.Floor(Math.Sqrt(n)));
            report.Add(String.Format("{0} {1}x{2}: {3} windows, {4} row(s)", mi.szDevice, workW, workH, n, rows));

            // Keep windows roughly where they already are: top band first, then left to right.
            double bandH = (double)workH / rows;
            list.Sort(delegate (Win a, Win b)
            {
                int ra = Band(a.Cy, work.T, bandH, rows), rb = Band(b.Cy, work.T, bandH, rows);
                return ra != rb ? ra.CompareTo(rb) : a.Cx.CompareTo(b.Cx);
            });

            // Each tile also shrinks by half the gap on every side: half + half = one full gap between
            // windows, and outer + half = one full gap at the screen edges.
            int idx = 0, gapA = Program.Gap / 2, gapB = Program.Gap - gapA;
            for (int r = 0; r < rows; r++)
            {
                // Rows split the leftovers from the top, so every tile in a row is the same width and
                // the screen is always fully covered (7 windows = 4 on top + 3 below).
                int inRow = n / rows + (r < n % rows ? 1 : 0);
                int top = work.T + workH * r / rows, bottom = work.T + workH * (r + 1) / rows;
                for (int c = 0; c < inRow; c++)
                {
                    Native.RECT t;
                    t.L = work.L + workW * c / inRow + gapA;
                    t.R = work.L + workW * (c + 1) / inRow - gapB;
                    t.T = top + gapA;
                    t.B = bottom - gapB;
                    Place(list[idx++], t, dry, only != null, report);
                }
            }
        }
        if (monitorOrder.Count == 0) report.Add("no windows to tile");
        return report;
    }

    static int Band(int cy, int top, double bandH, int rows)
    {
        int b = (int)((cy - top) / bandH);
        return Math.Max(0, Math.Min(rows - 1, b));
    }

    static bool Eligible(IntPtr h, int selfPid)
    {
        if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return false;
        if (Native.Cloaked(h)) return false;                              // other virtual desktop, suspended Store app
        if (Native.GetWindow(h, 4) != IntPtr.Zero) return false;          // owned: dialogs and popups
        long style = Native.GetWindowLongPtr(h, -16).ToInt64();
        long ex = Native.GetWindowLongPtr(h, -20).ToInt64();
        if ((ex & 0x80) != 0 || (ex & 0x08000000) != 0) return false;     // tool windows, no-activate overlays
        if ((style & 0x40000) == 0) return false;                         // not resizable (WS_THICKFRAME)
        if (Native.Title(h).Length == 0) return false;
        if (Native.ProcessId(h) == selfPid) return false;
        // Fullscreen with no title bar (a game or video): it owns the whole screen, leave it.
        if ((style & 0x00C00000) != 0x00C00000)
        {
            Native.RECT wr; Native.GetWindowRect(h, out wr);
            Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
            Native.GetMonitorInfo(Native.MonitorFromWindow(h, 2), ref mi);
            if (wr.L <= mi.rcMonitor.L && wr.T <= mi.rcMonitor.T && wr.R >= mi.rcMonitor.R && wr.B >= mi.rcMonitor.B) return false;
        }
        return true;
    }

    static void Place(Win w, Native.RECT t, bool dry, bool check, List<string> report)
    {
        string who = String.Format("{0} '{1}'", w.Proc, w.Title.Length > 40 ? w.Title.Substring(0, 40) : w.Title);
        string target = String.Format("[{0},{1} {2}x{3}]", t.L, t.T, t.R - t.L, t.B - t.T);
        if (dry) { report.Add("  " + target + " " + who); return; }
        if (Native.IsHungAppWindow(w.H)) { report.Add("  skipped (not responding) " + who); return; }

        // A maximized window can't be resized: restore it first, without bringing it to the front.
        if (Native.IsZoomed(w.H)) Native.ShowWindow(w.H, 4);   // SW_SHOWNOACTIVATE

        // Windows 10/11 windows have invisible resize borders (about 7 px left, right and bottom), so the
        // window rect is bigger than what you see. Grow the target by each edge's border so the visible
        // edges meet with no gaps. Right after a restore the border sizes can read back wrong, so the
        // first move can miss: check where it landed and correct, at most twice.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Native.RECT wr; Native.GetWindowRect(w.H, out wr);
            Native.RECT fr = Native.FrameRect(w.H);
            if (attempt > 0 && fr.L == t.L && fr.T == t.T && fr.R == t.R && fr.B == t.B) break;
            int bl = fr.L - wr.L, bt = fr.T - wr.T, br = wr.R - fr.R, bb = wr.B - fr.B;
            if (bl < 0 || bt < 0 || br < 0 || bb < 0 || bl > 32 || bt > 32 || br > 32 || bb > 32) bl = bt = br = bb = 0;   // stale read
            Native.SetWindowPos(w.H, IntPtr.Zero, t.L - bl, t.T - bt, (t.R - t.L) + bl + br, (t.B - t.T) + bt + bb,
                0x0004 | 0x0010 | 0x0200);   // NOZORDER | NOACTIVATE | NOOWNERZORDER
        }

        if (check)
        {
            Native.RECT now = Native.FrameRect(w.H);
            bool ok = now.L == t.L && now.T == t.T && now.R == t.R && now.B == t.B;
            report.Add(String.Format("  {0} {1} -> visible [{2},{3} {4}x{5}] {6}", ok ? "OK " : "OFF", target,
                now.L, now.T, now.R - now.L, now.B - now.T, who));
        }
    }
}

static class Native
{
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT v, int size);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    public static bool Cloaked(IntPtr h)
    {
        int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0;   // DWMWA_CLOAKED
    }

    public static RECT FrameRect(IntPtr h)
    {
        RECT r;
        if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(h, out r);   // DWMWA_EXTENDED_FRAME_BOUNDS
        return r;
    }

    public static string Title(IntPtr h)
    {
        StringBuilder s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString();
    }

    public static int ProcessId(IntPtr h)
    {
        uint pid; GetWindowThreadProcessId(h, out pid); return (int)pid;
    }

    public static string ProcessName(IntPtr h)
    {
        try { return Process.GetProcessById(ProcessId(h)).ProcessName; } catch { return "?"; }
    }

    // 2 = a fullscreen app, 3 = a Direct3D fullscreen game, 4 = presentation mode.
    public static bool FullscreenAppInFront()
    {
        int s; return SHQueryUserNotificationState(out s) == 0 && (s == 2 || s == 3 || s == 4);
    }
}

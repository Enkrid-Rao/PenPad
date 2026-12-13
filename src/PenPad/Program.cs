using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PenPad.Core;
using PenPad.UI;

namespace PenPad;

internal static class Program
{
    private const string MutexName = @"Local\PenPad.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        Log.Init(Path.Combine(ConfigStore.BaseDir, "penpad.log"));
        Log.Write("=== PenPad start === " + string.Join(' ', args));
        Log.Write($"context: integrity={Diagnostics.IntegrityLabel()} elevated={Diagnostics.IsElevated()}");

        if (args.Contains("--devices", StringComparer.OrdinalIgnoreCase))
        {
            RawPenTracker.EnumerateDevices();
            return 0;
        }

        if (args.Contains("--shot", StringComparer.OrdinalIgnoreCase))
        {
            int si = Array.FindIndex(args, a => a.Equals("--shot", StringComparison.OrdinalIgnoreCase));
            string outPng = si >= 0 && si + 1 < args.Length && !args[si + 1].StartsWith("--")
                ? args[si + 1]
                : Path.Combine(AppContext.BaseDirectory, "shot.png");
            try
            {
                var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
                using var bmp = new System.Drawing.Bitmap(vs.Width, vs.Height);
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                    g.CopyFromScreen(vs.X, vs.Y, 0, 0, new System.Drawing.Size(vs.Width, vs.Height));
                bmp.Save(outPng, System.Drawing.Imaging.ImageFormat.Png);
                Log.Write($"shot {vs.Width}x{vs.Height} -> {outPng}");
                return 0;
            }
            catch (Exception ex) { Log.Error("shot failed", ex); return 1; }
        }

        if (args.Contains("--screen", StringComparer.OrdinalIgnoreCase))
        {
            Log.Write($"screen dpiSystem={Native.GetDpiForSystem()} " +
                      $"SM={Native.GetSystemMetrics(0)}x{Native.GetSystemMetrics(1)} " +
                      $"virtual={Native.GetSystemMetrics(78)}x{Native.GetSystemMetrics(79)}");
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
                Log.Write($"  screen {s.DeviceName} bounds={s.Bounds} work={s.WorkingArea} primary={s.Primary}");
            return 0;
        }

        // 诊断：监听 10 秒 F1~F24 / 修饰键，用来确认驱动到底发了什么。
        if (args.Contains("--watch-keys", StringComparer.OrdinalIgnoreCase))
        {
            int sec = ArgSeconds(args, "--watch-keys", 10);
            var watchApp = new Application();
            var hook = new KeyboardHook
            {
                OnKey = (vk, down) =>
                {
                    if (vk >= 0x70 && vk <= 0x87 || vk is 0x11 or 0x12 or 0x10 or 0x5B)
                    {
                        var m = Keys.CurrentModifiers();
                        Log.Write($"WATCH key vk=0x{vk:X} {Keys.NameOf(vk)} down={down} " +
                                  $"ctrl={m.ctrl} alt={m.alt} shift={m.shift} win={m.win}");
                    }
                    return false;
                },
            };
            hook.Install();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) };
            timer.Tick += (_, _) => { timer.Stop(); watchApp.Shutdown(); };
            timer.Start();
            Log.Write($"WATCH keys for {sec}s ...");
            watchApp.Run();
            hook.Dispose();
            Log.Write("WATCH keys done");
            return 0;
        }

        // 诊断：监听 10 秒原始 HID 报告（含 byte[1] 的按键位），用来确认笔侧键/坐标。
        if (args.Contains("--watch-pen", StringComparer.OrdinalIgnoreCase))
        {
            int sec = ArgSeconds(args, "--watch-pen", 10);
            var watchApp = new Application();
            // 诊断模式不过滤设备，日志里能看清笔报告到底来自 tablethid 还是 VID_256C。
            var tracker = new RawPenTracker { DeviceFilter = "", Verbose = true };
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) };
            timer.Tick += (_, _) => { timer.Stop(); watchApp.Shutdown(); };
            timer.Start();
            Log.Write($"WATCH pen for {sec}s ...");
            watchApp.Run();
            tracker.Dispose();
            Log.Write("WATCH pen done");
            return 0;
        }

        if (args.Contains("--preview", StringComparer.OrdinalIgnoreCase))
        {
            int i = Array.FindIndex(args, a => a.Equals("--preview", StringComparison.OrdinalIgnoreCase));
            string path = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--")
                ? args[i + 1]
                : Path.Combine(AppContext.BaseDirectory, "preview.png");
            return Preview(path);
        }

        if (args.Contains("--test", StringComparer.OrdinalIgnoreCase))
            return SelfTest();

        // 诊断：把“为什么没生效”需要的路径、权限、完整性级别一次写全，不改任何状态。
        if (args.Contains("--diagnose", StringComparer.OrdinalIgnoreCase))
            return Diagnose();

        if (args.Contains("--settings", StringComparer.OrdinalIgnoreCase))
        {
            var settingsCfg = ConfigStore.LoadOrCreate(out _);
            var settingsApp = new Application();
            var settingsWin = new SettingsWindow(settingsCfg);
            settingsApp.Run(settingsWin);
            return 0;
        }

        if (args.Contains("--send-preset", StringComparer.OrdinalIgnoreCase))
        {
            int i = Array.FindIndex(args, a => a.Equals("--send-preset", StringComparison.OrdinalIgnoreCase));
            int n = i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int v) ? v : 1;
            var sendCfg = ConfigStore.LoadOrCreate(out _);
            var preset = sendCfg.Presets.ElementAtOrDefault(n - 1);
            if (preset is null) return 2;
            var sendPlugin = new PluginClient();
            sendPlugin.SendPreset(preset, n);
            return 0;
        }

        if (args.Contains("--send-toggle", StringComparer.OrdinalIgnoreCase))
        {
            int i = Array.FindIndex(args, a => a.Equals("--send-toggle", StringComparison.OrdinalIgnoreCase));
            string what = i >= 0 && i + 1 < args.Length ? args[i + 1] : "eraser";
            new PluginClient().SendToggle(what);
            return 0;
        }

        if (args.Contains("--send-action", StringComparer.OrdinalIgnoreCase))
        {
            int i = Array.FindIndex(args, a => a.Equals("--send-action", StringComparison.OrdinalIgnoreCase));
            string cmd = i >= 0 && i + 1 < args.Length ? args[i + 1] : "undo";
            string arg = i >= 0 && i + 2 < args.Length ? args[i + 2] : "";
            new PluginClient().SendSimple(cmd, arg);
            return 0;
        }

        using var mutex = new Mutex(true, MutexName, out bool created);
        if (!created)
        {
            Log.Write("another instance is running; exit");
            // 以前这里静默退出：用户双击后只看到一个后台进程，却不知道旧实例还在。
            if (args.Length == 0)
            {
                System.Windows.Forms.MessageBox.Show(
                    "PenPad 已经在运行。\n\n" +
                    "双击不会启动第二个实例。要重启，请先在托盘菜单里「退出」再启动。\n" +
                    "托盘图标可能收在顶栏右侧的展开按钮里。",
                    "PenPad",
                    System.Windows.Forms.MessageBoxButtons.OK,
                    System.Windows.Forms.MessageBoxIcon.Information);
            }
            return 0;
        }

        var cfg = ConfigStore.LoadOrCreate(out string? cfgError);
        if (cfgError is not null) Log.Write("config error: " + cfgError);
        if (args.Contains("--cursor", StringComparer.OrdinalIgnoreCase))
        {
            PenSource.Mode = "cursor";
            Log.Write("pen source forced to cursor");
        }

        // 启动自检：写不了命令文件时圆盘再漂亮也不会在 Xournal++ 里生效，必须明说。
        var guard = Diagnostics.CheckStartup();
        if (guard.Message.Length > 0)
        {
            Log.Write("!! 启动自检失败\n" + guard.Message);
            System.Windows.Forms.MessageBox.Show(
                guard.Message,
                guard.Fatal ? "PenPad · 无法生效" : "PenPad · 提醒",
                System.Windows.Forms.MessageBoxButtons.OK,
                guard.Fatal ? System.Windows.Forms.MessageBoxIcon.Error : System.Windows.Forms.MessageBoxIcon.Warning);
            if (guard.Fatal) return 3;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var radial = new RadialWindow();
        var hud = new HudWindow();
        var plugin = new PluginClient();
        var controller = new PenPadController(cfg, radial, hud, plugin);

        RawPenTracker? penTracker = null;
        try
        {
            bool sniff = args.Contains("--sniff", StringComparer.OrdinalIgnoreCase);
            penTracker = new RawPenTracker
            {
                DeviceFilter = "tablethid",
                Verbose = sniff,
            };
            PenSource.Tracker = penTracker;
            Log.Write("raw pen tracker ready" + (sniff ? " (sniff)" : ""));
        }
        catch (Exception ex)
        {
            Log.Error("RawInput 初始化失败，改用系统光标", ex);
        }

        controller.RequestSettings += () => OpenSettings(cfg, controller);

        radial.Prewarm();
        hud.ShowAt(-20000, -20000, "", "", Colors.Transparent, 400, 0, 0);
        hud.HideNow();

        controller.Start();

        using var tray = BuildTray(controller, cfg);
        tray.Visible = true;

        try
        {
            app.Run();
        }
        finally
        {
            controller.Dispose();
            penTracker?.Dispose();
            tray.Visible = false;
            Log.Write("=== PenPad stop ===");
        }
        return 0;
    }

    private static int ArgSeconds(string[] args, string name, int fallback)
    {
        int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int v))
            return Math.Clamp(v, 2, 120);
        return fallback;
    }

    private static System.Windows.Forms.NotifyIcon BuildTray(PenPadController controller, AppConfig cfg)
    {
        var tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Visible = false,
            Text = "PenPad · 数位板笔盘",
        };

        var menu = new System.Windows.Forms.ContextMenuStrip();
        var miSettings = new System.Windows.Forms.ToolStripMenuItem("设置…");
        var miReload = new System.Windows.Forms.ToolStripMenuItem("重载配置");
        var miTest = new System.Windows.Forms.ToolStripMenuItem("在鼠标处测试笔盘");
        var miPause = new System.Windows.Forms.ToolStripMenuItem("暂停") { CheckOnClick = true };
        var miExit = new System.Windows.Forms.ToolStripMenuItem("退出");

        miSettings.Click += (_, _) => OpenSettings(cfg, controller);
        miReload.Click += (_, _) =>
        {
            var fresh = ConfigStore.LoadOrCreate(out _);
            CopyConfig(fresh, cfg);
            controller.ReloadPresets();
        };
        miTest.Click += (_, _) =>
        {
            var p = System.Windows.Forms.Cursor.Position;
            Native.SetCursorPos(p.X, p.Y);
            controller.TestOpenAt(p.X, p.Y);
        };
        miPause.Click += (_, _) => controller.Paused = miPause.Checked;
        miExit.Click += (_, _) => Application.Current.Shutdown();

        menu.Items.AddRange(new System.Windows.Forms.ToolStripItem[]
        {
            miSettings, miReload, miTest, new System.Windows.Forms.ToolStripSeparator(),
            miPause, miExit,
        });
        tray.ContextMenuStrip = menu;
        return tray;
    }

    private static Icon LoadTrayIcon()
    {
        try
        {
            string exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "PenPad.exe");
            var icon = Icon.ExtractAssociatedIcon(exe);
            if (icon is not null) return icon;
        }
        catch { }
        return SystemIcons.Application;
    }

    private static void CopyConfig(AppConfig from, AppConfig to)
    {
        to.TargetProcess = from.TargetProcess;
        to.Triggers = from.Triggers;
        to.Menu = from.Menu;
        to.Hud = from.Hud;
        to.Cursor = from.Cursor;
        to.Cycle = from.Cycle;
        to.Presets = from.Presets;
        to.Normalize();
    }

    private static void OpenSettings(AppConfig cfg, PenPadController controller)
    {
        try
        {
            var win = new SettingsWindow(cfg);
            win.Saved += () =>
            {
                controller.ReloadPresets();
                Log.Write("settings saved -> controller reloaded");
            };
            win.ShowDialog();
        }
        catch (Exception ex)
        {
            Log.Error("打开设置失败", ex);
            MessageBox.Show("打开设置失败：" + ex.Message, "PenPad");
        }
    }

    // ------------------------------------------------------------ 预览

    private static int Preview(string outPath)
    {
        try
        {
            var cfg = ConfigStore.LoadOrCreate(out _);
            var presets = cfg.Presets.Where(p => p.Enabled).ToList();
            double size = 2 * (cfg.Menu.OuterRadius + 56);
            int px = (int)Math.Ceiling(size);

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var root = new Grid
            {
                Width = px,
                Height = px,
                Background = new LinearGradientBrush(
                    Color.FromRgb(0xF6, 0xF7, 0xF9), Color.FromRgb(0xE9, 0xED, 0xF3),
                    new Point(0, 0), new Point(1, 1)),
            };

            // 模拟一页笔记纸，让圆盘在真实背景上看起来是什么样。
            var page = new Border
            {
                Width = px - 40,
                Height = px - 40,
                Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(18),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 30,
                    ShadowDepth = 8,
                    Opacity = 0.16,
                    Color = Colors.Black,
                },
            };
            var lines = new StackPanel { Margin = new Thickness(26, 28, 26, 28) };
            for (int i = 0; i < 12; i++)
            {
                lines.Children.Add(new Border
                {
                    Height = 6,
                    Width = i % 4 == 3 ? 160 : 360,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Color.FromRgb(0xE3, 0xE8, 0xEF)),
                    CornerRadius = new CornerRadius(3),
                    Margin = new Thickness(0, 0, 0, 17),
                });
            }
            page.Child = lines;
            root.Children.Add(page);

            var view = new RadialView { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            view.SetPresets(presets, cfg.Menu);
            view.SetActivePreset("red-medium");
            view.SetHighlight(3, 0.62);
            view.SetOpenProgress(1);
            view.SetCenter(presets.Count > 2 ? presets[2].Label : "笔盘", "钢笔 · 中");
            root.Children.Add(view);
            root.Measure(new Size(px, px));
            root.Arrange(new Rect(0, 0, px, px));
            root.UpdateLayout();

            var bmp = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(outPath);
            encoder.Save(fs);
            Log.Write("preview saved -> " + outPath);
            Console.WriteLine(outPath);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("preview failed", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static int Diagnose()
    {
        try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch { }
        var (ok, text) = Diagnostics.Report();
        Log.Write("diagnose:\n" + text);
        string path = Diagnostics.WriteReport();
        Console.WriteLine(text);
        Console.WriteLine(path.Length > 0 ? "report -> " + path : "(报告未能写入文件)");
        return ok ? 0 : 3;
    }

    private static int SelfTest()
    {
        try
        {
            var cfg = ConfigStore.LoadOrCreate(out _);
            if (cfg.Presets.Count == 0) throw new Exception("没有预设");
            if (cfg.Bindings.Count == 0) throw new Exception("没有触发键");

            var radial = new RadialWindow();
            radial.UpdateSize(cfg.Menu);
            var view = radial.View;
            view.SetPresets(cfg.Presets, cfg.Menu);
            view.SetHighlight(1, 0.5);
            view.SetHighlight(0, 0);
            if (view.Count != cfg.Presets.Count) throw new Exception("预设数量不一致");

            var plugin = new PluginClient();
            if (string.IsNullOrWhiteSpace(plugin.CommandPath)) throw new Exception("命令路径为空");

            Log.Write("SELF TEST PASS");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("SELF TEST FAILED", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}

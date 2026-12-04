using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace PenPad.Core;

/// <summary>
/// 启动自检与诊断。
///
/// PenPad「生效」依赖三处可写位置：配置目录、Xournal++ 插件命令目录、日志。
/// 一旦进程没有写权限（典型场景：PenPad.exe 所在的目录被打了 Low 完整性标签，
/// 从这种目录启动的程序只能以低完整性运行），所有写入都会静默失败——
/// 托盘还有图标、进程也在跑，但圆盘/按键在 Xournal++ 里毫无反应。
/// 这里把这种失败显式化，并给出可执行的修复步骤。
/// </summary>
internal static class Diagnostics
{
    private const int TokenIntegrityLevel = 25;
    private const int TokenElevation = 20;
    private const uint TokenQuery = 0x0008;

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr buffer, int length, out int needed);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>当前进程的完整性级别：Low / Medium / High / System …</summary>
    public static string IntegrityLabel()
    {
        try
        {
            IntPtr token = IntPtr.Zero;
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out token)) return "unknown";
            try
            {
                GetTokenInformation(token, TokenIntegrityLevel, IntPtr.Zero, 0, out int needed);
                if (needed <= 0) return "unknown";
                IntPtr buffer = Marshal.AllocHGlobal(needed);
                try
                {
                    if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, needed, out _)) return "unknown";
                    // TOKEN_MANDATORY_LABEL { SID_AND_ATTRIBUTES { PSID Sid; DWORD Attributes } }
                    IntPtr sid = Marshal.ReadIntPtr(buffer);
                    byte count = Marshal.ReadByte(sid, 1);
                    int rid = Marshal.ReadInt32(sid, 8 + (count - 1) * 4);
                    return rid switch
                    {
                        0x0000 => "Untrusted",
                        0x1000 => "Low",
                        0x2000 => "Medium",
                        0x3000 => "High",
                        0x4000 => "System",
                        0x5000 => "Protected",
                        _ => "0x" + rid.ToString("X4"),
                    };
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { CloseHandle(token); }
        }
        catch { return "unknown"; }
    }

    public static bool IsElevated()
    {
        try
        {
            IntPtr token = IntPtr.Zero;
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out token)) return false;
            try
            {
                GetTokenInformation(token, TokenElevation, IntPtr.Zero, 0, out int needed);
                if (needed <= 0) return false;
                IntPtr buffer = Marshal.AllocHGlobal(needed);
                try
                {
                    if (!GetTokenInformation(token, TokenElevation, buffer, needed, out _)) return false;
                    return Marshal.ReadInt32(buffer) != 0;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { CloseHandle(token); }
        }
        catch { return false; }
    }

    /// <summary>真实的写测试：创建、写入、校验、删除。只看 ACL 不够，标签/沙箱同样会拦。</summary>
    public static (bool Ok, string Error) ProbeWrite(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, ".penpad-write-probe-" + Environment.ProcessId);
            File.WriteAllText(probe, "penpad", new UTF8Encoding(false));
            long length = new FileInfo(probe).Length;
            File.Delete(probe);
            return length == 6 ? (true, "") : (false, "写入长度不符");
        }
        catch (Exception ex)
        {
            return (false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>
    /// 启动自检。返回 (是否致命, 说明)。致命 = 插件命令目录不可写，
    /// 此时圆盘/按键在 Xournal++ 里不可能生效，继续运行只会骗人。
    /// </summary>
    public static (bool Fatal, string Message) CheckStartup()
    {
        var config = ProbeWrite(ConfigStore.BaseDir);
        var commands = ProbeWrite(ConfigStore.PluginStateDir);
        if (config.Ok && commands.Ok) return (false, "");

        var sb = new StringBuilder();
        sb.AppendLine(commands.Ok
            ? "PenPad 无法写入配置目录：设置和预设保存不会生效，但笔盘操作本身还能用。"
            : "PenPad 无法写入与 Xournal++ 通信的命令目录：圆盘和所有按键都不会在 Xournal++ 里生效。");
        sb.AppendLine();

        if (!commands.Ok)
        {
            sb.AppendLine("命令目录：" + ConfigStore.PluginStateDir);
            sb.AppendLine("  错误：" + commands.Error);
        }
        if (!config.Ok)
        {
            sb.AppendLine("配置目录：" + ConfigStore.BaseDir);
            sb.AppendLine("  错误：" + config.Error);
        }

        sb.AppendLine();
        string integrity = IntegrityLabel();
        sb.AppendLine("当前进程完整性级别：" + integrity + (IsElevated() ? "（已提权）" : "（未提权）"));
        if (integrity is "Low" or "Medium")
        {
            sb.AppendLine();
            sb.AppendLine("常见原因：PenPad.exe 所在目录带有“低完整性”标签（沙箱工具、安全软件或");
            sb.AppendLine("某些开发环境会给工作区加这个标签）。从这种目录启动的程序只能以低完整性");
            sb.AppendLine("运行，既写不了 %LOCALAPPDATA%，也无法把按键发送给提权的 Xournal++。");
            sb.AppendLine();
            sb.AppendLine("解决办法（任选其一）：");
            sb.AppendLine("  1. 把 PenPad 放到普通目录再运行，例如 " + Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PenPad"));
            sb.AppendLine("     （build\\deploy.ps1 就是复制到那里）");
            sb.AppendLine("  2. 在管理员 PowerShell 里清掉目录的低完整性标签：");
            sb.AppendLine("     icacls \"<PenPad.exe 所在目录>\" /setintegritylevel (OI)(CI)Medium /T");
        }

        string reportPath = WriteReport();
        if (reportPath.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("完整诊断报告：" + reportPath);
        }
        return (!commands.Ok, sb.ToString());
    }

    /// <summary>诊断报告：把判断“为什么没生效”需要的所有事实写全。</summary>
    public static (bool Ok, string Text) Report()
    {
        var sb = new StringBuilder();
        var configProbe = ProbeWrite(ConfigStore.BaseDir);
        var commands = ProbeWrite(ConfigStore.PluginStateDir);
        var temp = ProbeWrite(Path.Combine(Path.GetTempPath(), "PenPad"));
        bool ok = commands.Ok;

        sb.AppendLine("PenPad 诊断报告");
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("版本：" + Version());
        sb.AppendLine("程序：" + (Environment.ProcessPath ?? "(unknown)"));
        sb.AppendLine("完整性级别：" + IntegrityLabel() + (IsElevated() ? "（已提权）" : "（未提权）"));
        sb.AppendLine("会话：" + Environment.ProcessId + " / session " + Process.GetCurrentProcess().SessionId);
        sb.AppendLine();

        sb.AppendLine("[写入检查]");
        sb.AppendLine("  配置目录  " + ConfigStore.BaseDir + "  " + Result(configProbe));
        sb.AppendLine("  命令目录  " + ConfigStore.PluginStateDir + "  " + Result(commands));
        sb.AppendLine("  临时目录  " + Path.Combine(Path.GetTempPath(), "PenPad") + "  " + Result(temp));
        sb.AppendLine();

        sb.AppendLine("[路径]");
        sb.AppendLine("  配置文件  " + ConfigStore.ConfigPath);
        sb.AppendLine("  命令文件  " + ConfigStore.CommandPath);
        sb.AppendLine("  状态文件  " + ConfigStore.PluginStatePath);
        sb.AppendLine("  日志      " + (Log.Path.Length > 0 ? Log.Path : "(未打开)"));
        if (Log.InitError.Length > 0) sb.AppendLine("  日志错误  " + Log.InitError);
        string pluginMain = Path.Combine(ConfigStore.PluginDir, "main.lua");
        sb.AppendLine("  Xournal++ 插件  " + (File.Exists(pluginMain) ? "已安装 " + pluginMain : "未安装 " + pluginMain));
        sb.AppendLine();

        sb.AppendLine("[运行环境]");
        var config = ConfigStore.LoadOrCreate(out string? error);
        if (error is not null) sb.AppendLine("  配置读取错误  " + error);
        sb.AppendLine("  目标进程  " + config.TargetProcess);
        string foreground = Native.ForegroundProcessName();
        sb.AppendLine("  前台进程  " + (foreground.Length > 0 ? foreground : "(none)"));
        sb.AppendLine("  预设      " + config.Presets.Count + "（启用 " + config.Presets.Count(p => p.Enabled) + "）");
        sb.AppendLine("  触发键    " + config.Bindings.Count);
        bool targetRunning = Process.GetProcesses()
            .Any(p => string.Equals((p.ProcessName + ".exe"), config.TargetProcess,
                                    StringComparison.OrdinalIgnoreCase));
        sb.AppendLine("  目标进程运行中  " + (targetRunning ? "是" : "否"));
        sb.AppendLine();

        sb.AppendLine("[结论]");
        if (!commands.Ok)
        {
            sb.AppendLine("  命令目录不可写：所有笔盘动作都无法传达给 Xournal++，软件等于没生效。");
            if (IntegrityLabel() is "Low" or "Medium")
                sb.AppendLine("  进程完整性级别偏低，优先怀疑 PenPad.exe 所在目录带 Low 完整性标签。");
            sb.AppendLine("  修复：把程序移到普通目录，或（管理员）执行");
            sb.AppendLine("    icacls \"<PenPad.exe 所在目录>\" /setintegritylevel (OI)(CI)Medium /T");
        }
        else if (!configProbe.Ok)
        {
            sb.AppendLine("  命令链路正常，但配置目录不可写：设置保存不会生效。");
        }
        else if (!targetRunning)
        {
            sb.AppendLine("  写入正常，但目标进程没有运行：先启动 Xournal++，再按触发键。");
        }
        else
        {
            sb.AppendLine("  写入与命令链路正常。若仍无反应，用 --watch-keys 确认驱动是否发出 F12-F24。");
        }

        return (ok, sb.ToString());
    }

    /// <summary>把报告写到第一个能写的目录，返回路径；全都写不了就返回空串。</summary>
    public static string WriteReport()
    {
        string text;
        try { text = Report().Text; }
        catch { return ""; }

        foreach (string dir in ReportDirs())
        {
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "diagnose.txt");
                File.WriteAllText(path, text, new UTF8Encoding(false));
                return path;
            }
            catch { }
        }
        return "";
    }

    /// <summary>按“最不容易被权限挡住”的顺序列出可写的报告目录。</summary>
    private static IEnumerable<string> ReportDirs()
    {
        yield return Path.Combine(Path.GetTempPath(), "PenPad");
        string baseDir = AppContext.BaseDirectory;
        if (baseDir.Length > 0) yield return baseDir;
        yield return ConfigStore.BaseDir;
    }

    private static string Result((bool Ok, string Error) probe)
        => probe.Ok ? "可写" : "不可写（" + probe.Error + "）";

    private static string Version()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrEmpty(info)) return info;
            return asm.GetName().Version?.ToString() ?? "unknown";
        }
        catch { return "unknown"; }
    }
}

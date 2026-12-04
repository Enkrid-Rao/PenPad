using System.IO;
using System.Text;

namespace PenPad.Core;

/// <summary>非常小的滚动日志。高频路径只写一行，不抛异常。</summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static string _path = "";
    private static StreamWriter? _writer;
    private static long _written;

    public static string Path => _path;

    /// <summary>首选日志路径打不开时的原因，供诊断报告说明情况。</summary>
    public static string InitError { get; private set; } = "";

    /// <summary>
    /// 首选路径写不了（目录权限、Low 完整性标签、只读介质…）时退到 %TEMP%\PenPad，
    /// 至少还能留下现场；两个都失败才真的没有日志。
    /// </summary>
    public static void Init(string path)
    {
        if (TryOpen(path)) return;
        string primaryError = InitError;

        foreach (string candidate in Fallbacks(path))
        {
            if (!TryOpen(candidate)) continue;
            // 报告里要说明“首选路径为什么不通”，所以保留最初的错误。
            InitError = primaryError;
            Write($"!! 日志无法写入 {path}（{primaryError}），改用 {_path}");
            return;
        }
        InitError = primaryError;
        _writer = null;
    }

    /// <summary>首选路径写不了时依次尝试：%TEMP%\PenPad，最后是 exe 同目录（低完整性进程常只有这里可写）。</summary>
    private static IEnumerable<string> Fallbacks(string primary)
    {
        string temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PenPad", "penpad.log");
        if (!string.Equals(temp, primary, StringComparison.OrdinalIgnoreCase)) yield return temp;

        string near = System.IO.Path.Combine(AppContext.BaseDirectory, "penpad.log");
        if (!string.Equals(near, primary, StringComparison.OrdinalIgnoreCase)) yield return near;
    }

    private static bool TryOpen(string path)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            RotateIfNeeded(path);
            var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            _writer = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
            _written = fs.Length;
            _path = path;
            return true;
        }
        catch (Exception ex)
        {
            InitError = path + " -> " + ex.GetType().Name + ": " + ex.Message;
            _writer = null;
            return false;
        }
    }

    private static void RotateIfNeeded(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > 2 * 1024 * 1024)
            {
                var old = path + ".1";
                if (File.Exists(old)) File.Delete(old);
                File.Move(path, old);
            }
        }
        catch { }
    }

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                if (_writer is null) return;
                _writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}");
                _written += message.Length + 30;
                if (_written > 2 * 1024 * 1024)
                {
                    _writer.Dispose();
                    _writer = null;
                    Init(_path);
                }
            }
        }
        catch { }
    }

    public static void Error(string message, Exception? ex = null)
        => Write("!! " + message + (ex is null ? "" : "  " + ex.GetType().Name + ": " + ex.Message));
}

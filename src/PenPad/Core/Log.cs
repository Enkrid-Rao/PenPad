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

    public static void Init(string path)
    {
        _path = path;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            RotateIfNeeded(path);
            var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            _writer = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
            _written = fs.Length;
        }
        catch
        {
            _writer = null;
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

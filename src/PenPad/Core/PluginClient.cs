using System.Text;

namespace PenPad.Core;

/// <summary>
/// 与 Xournal++ 的 Lua 插件通信：写 command.txt，再模拟 Ctrl+Alt+F13。
/// 插件没有定时器/监听 API，所以按键是唯一入口；文件只是参数载体。
/// </summary>
internal sealed class PluginClient
{
    private static readonly KeyChord CommandChord = new()
    {
        Vk = 0x7C, // F13
        Ctrl = true,
        Alt = true,
    };

    private readonly object _gate = new();
    private long _seq;

    public string CommandPath => ConfigStore.CommandPath;
    public string StatePath => ConfigStore.PluginStatePath;

    public bool SendPreset(Preset preset, int index)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["cmd"] = "apply",
            ["preset"] = index.ToString(),
            ["tool"] = preset.Tool,
            ["size"] = preset.Size,
            ["color"] = preset.ColorHex,
            ["style"] = preset.LineStyle,
            ["label"] = preset.Label,
        };
        return Send(fields);
    }

    public bool SendToggle(string what)
        => Send(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["cmd"] = "toggle",
            ["arg"] = what,
        });

    public bool SendSimple(string command, string arg = "")
        => Send(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["cmd"] = command,
            ["arg"] = arg,
        });

    public bool SendSync()
        => SendSimple("sync");

    private bool Send(Dictionary<string, string> fields)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(ConfigStore.PluginStateDir);
                _seq = Math.Max(_seq + 1, DateTime.UtcNow.Ticks);
                fields["seq"] = _seq.ToString();

                var sb = new StringBuilder();
                foreach (var kv in fields)
                    sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');

                string tmp = CommandPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                File.Move(tmp, CommandPath, true);

                uint inserted = Native.SendChord(CommandChord);
                if (inserted == 0)
                {
                    Log.Write($"plugin: SendInput 失败 lastErr={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
                    return false;
                }
                Log.Write($"plugin: cmd={fields.GetValueOrDefault("cmd")} arg={fields.GetValueOrDefault("arg")} " +
                          $"preset={fields.GetValueOrDefault("preset")} inserted={inserted}");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("plugin: 写命令失败", ex);
                return false;
            }
        }
    }

    /// <summary>读插件写回的状态；文件不存在/半写入时返回空表。</summary>
    public Dictionary<string, string> ReadState()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(StatePath)) return result;
            foreach (var raw in File.ReadAllLines(StatePath))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                result[raw[..eq].Trim()] = raw[(eq + 1)..].Trim();
            }
        }
        catch (Exception ex)
        {
            Log.Error("plugin: 读状态失败", ex);
        }
        return result;
    }
}

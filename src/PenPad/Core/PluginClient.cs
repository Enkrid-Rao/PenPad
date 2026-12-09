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

    /// <summary>最后一条成功写出的命令序号；插件回写 state.ini 时会带上同一个 seq。</summary>
    public long LastSeq { get; private set; }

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
                LastSeq = _seq;
                Log.Write($"plugin: cmd={fields.GetValueOrDefault("cmd")} arg={fields.GetValueOrDefault("arg")} " +
                          $"preset={fields.GetValueOrDefault("preset")} seq={_seq} inserted={inserted}");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("plugin: 写命令失败", ex);
                return false;
            }
        }
    }

    /// <summary>读插件写回的状态；文件不存在/正在被插件写时返回空表。</summary>
    public Dictionary<string, string> ReadState()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(StatePath)) return result;
            // 插件会原地覆盖写 state.ini，这里必须允许共享读写，否则读的那一刻会抛共享冲突。
            using var stream = new FileStream(StatePath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? raw;
            while ((raw = reader.ReadLine()) is not null)
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                result[raw[..eq].Trim()] = raw[(eq + 1)..].Trim();
            }
        }
        catch (FileNotFoundException)
        {
            // 插件换状态文件的一瞬间可能读不到，属于正常现象，不记日志。
        }
        catch (IOException)
        {
            // 同上：共享冲突时下次 Tick 再读。
        }
        catch (Exception ex)
        {
            Log.Error("plugin: 读状态失败", ex);
        }
        return result;
    }

    /// <summary>
    /// 只有插件已经把序号不小于 <paramref name="minSeq"/> 的命令处理完，才返回状态；
    /// 用来确认「真实工具/粗细/线型」已经落地，而不是拿配置里的预设值冒充。
    /// </summary>
    public Dictionary<string, string>? ReadStateAfter(long minSeq)
    {
        if (minSeq <= 0) return null;
        var state = ReadState();
        if (state.Count == 0) return null;
        if (!state.TryGetValue("seq", out var raw) || !long.TryParse(raw, out long seq)) return null;
        return seq >= minSeq ? state : null;
    }
}

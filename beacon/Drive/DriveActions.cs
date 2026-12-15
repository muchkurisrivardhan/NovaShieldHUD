using System.Runtime.InteropServices;
using System.Windows.Automation;
using Beacon.Interop;

namespace Beacon.Drive;

/// <summary>What the model asked for in one step.</summary>
public sealed record DriveAction(string Kind, int? Target, string? Text, string? Keys, string Say, bool ModelSaysRisky)
{
    public string Describe(UiaSnapshot snap)
    {
        var el = Target is int id && snap.Nodes.TryGetValue(id, out var n) ? $"{n.ControlType} \"{n.Name}\" [{id}]" : Target is int t ? $"[{t}]" : "";
        return Kind switch
        {
            "click" => $"Click {el}",
            "type" => $"Type \"{Short(Text)}\"{(el.Length > 0 ? " into " + el : "")}",
            "key" => $"Press {Keys}",
            "done" => "Done",
            _ => Kind,
        };
    }

    static string Short(string? s) => s is null ? "" : s.Length > 40 ? s[..37] + "..." : s;
}

/// <summary>
/// BETA. Carries out exactly one action on the target window: a UI Automation pattern first
/// (Invoke, Toggle, SelectionItem, Value), and only when the element offers none, real input
/// through SendInput (a click at the element's centre, typed text, a key chord).
/// </summary>
public static class DriveActions
{
    public static string Execute(DriveAction a, UiaSnapshot snap, IntPtr window)
    {
        UiaNode? node = null;
        if (a.Target is int id && !snap.Nodes.TryGetValue(id, out node))
            return $"There is no element [{id}] in the latest snapshot.";

        switch (a.Kind)
        {
            case "click":
                if (node is null) return "click needs a target element.";
                return Click(node, window);

            case "type":
                if (string.IsNullOrEmpty(a.Text)) return "type needs text.";
                return Type(node, a.Text, window);

            case "key":
                if (string.IsNullOrWhiteSpace(a.Keys)) return "key needs keys, e.g. \"enter\" or \"ctrl+s\".";
                ForegroundTracker.FocusWindow(window);
                Thread.Sleep(60);
                return SendChord(a.Keys) ? $"Pressed {a.Keys}." : $"Did not understand the keys \"{a.Keys}\".";

            default:
                return $"Unknown action \"{a.Kind}\".";
        }
    }

    static string Click(UiaNode node, IntPtr window)
    {
        var el = node.Element;
        try
        {
            if (node.CanInvoke && el.TryGetCurrentPattern(InvokePattern.Pattern, out var p))
            {
                ((InvokePattern)p).Invoke();
                return $"Invoked {node.ControlType} \"{node.Name}\".";
            }
            if (node.CanToggle && el.TryGetCurrentPattern(TogglePattern.Pattern, out var t))
            {
                ((TogglePattern)t).Toggle();
                return $"Toggled {node.ControlType} \"{node.Name}\".";
            }
            if (node.CanSelect && el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var s))
            {
                ((SelectionItemPattern)s).Select();
                return $"Selected {node.ControlType} \"{node.Name}\".";
            }
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException)
        {
            // Fall through to a real click.
        }

        ForegroundTracker.FocusWindow(window);
        Thread.Sleep(60);
        var r = node.Bounds;
        int x = (int)(r.X + r.Width / 2), y = (int)(r.Y + r.Height / 2);
        if (!Belongs(x, y, window))
            return $"Did not click: {node.ControlType} \"{node.Name}\" is covered by another window (perhaps the Beacon Drive panel). Move it aside and run again.";
        ClickAt(x, y);
        return $"Clicked {node.ControlType} \"{node.Name}\" at its centre.";
    }

    static string Type(UiaNode? node, string text, IntPtr window)
    {
        if (node is not null)
        {
            try
            {
                if (node.CanSetValue && node.Element.TryGetCurrentPattern(ValuePattern.Pattern, out var p)
                    && !((ValuePattern)p).Current.IsReadOnly)
                {
                    ((ValuePattern)p).SetValue(text);
                    return $"Set {node.ControlType} \"{node.Name}\" to the text.";
                }
            }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or ElementNotEnabledException)
            {
                // Fall back to typing.
            }
        }

        ForegroundTracker.FocusWindow(window);
        Thread.Sleep(60);
        if (node is not null)
        {
            try { node.Element.SetFocus(); }
            catch
            {
                var r = node.Bounds;
                int x = (int)(r.X + r.Width / 2), y = (int)(r.Y + r.Height / 2);
                if (!Belongs(x, y, window))
                    return $"Did not type: {node.ControlType} \"{node.Name}\" is covered by another window. Move it aside and run again.";
                ClickAt(x, y);
            }
            Thread.Sleep(60);
        }
        TypeText(text);
        return node is null ? "Typed the text into the focused field." : $"Typed into {node.ControlType} \"{node.Name}\".";
    }

    // ------------------------------------------------------------------ SendInput

    const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_KEYUP = 0x2, KEYEVENTF_UNICODE = 0x4;
    const uint MOUSEEVENTF_LEFTDOWN = 0x2, MOUSEEVENTF_LEFTUP = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    static extern bool SetCursorPos(int x, int y);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(POINT p);

    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    /// <summary>True when a real click at (x, y) would land in the driven window, not on something covering it.</summary>
    static bool Belongs(int x, int y, IntPtr window)
    {
        var hit = WindowFromPoint(new POINT { X = x, Y = y });
        return hit != IntPtr.Zero && GetAncestor(hit, 2 /* GA_ROOT */) == GetAncestor(window, 2);
    }

    static void Send(params INPUT[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

    static void ClickAt(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(30);
        Send(
            new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN } } },
            new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP } } });
    }

    static void TypeText(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var ch in text)
        {
            inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE } } });
            inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } } });
        }
        Send([.. inputs]);
    }

    static readonly Dictionary<string, ushort> Vk = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12, ["win"] = 0x5B,
        ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B,
        ["space"] = 0x20, ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E,
        ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27,
        ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22,
    };

    /// <summary>Parses a chord like "ctrl+s", "enter", "alt+f4" into virtual keys. Null when unknown.</summary>
    public static ushort[]? ParseChord(string keys)
    {
        var list = new List<ushort>();
        foreach (var raw in keys.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Vk.TryGetValue(raw, out var v)) list.Add(v);
            else if (raw.Length == 1 && char.IsLetterOrDigit(raw[0])) list.Add(char.ToUpperInvariant(raw[0]));
            else if (raw.Length is 2 or 3 && (raw[0] is 'f' or 'F') && int.TryParse(raw[1..], out var f) && f is >= 1 and <= 12) list.Add((ushort)(0x70 + f - 1));
            else return null;
        }
        return list.Count == 0 ? null : [.. list];
    }

    static bool SendChord(string keys)
    {
        var vks = ParseChord(keys);
        if (vks is null) return false;
        var inputs = new List<INPUT>();
        foreach (var v in vks) inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = v } } });
        foreach (var v in vks.Reverse()) inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = v, dwFlags = KEYEVENTF_KEYUP } } });
        Send([.. inputs]);
        return true;
    }
}

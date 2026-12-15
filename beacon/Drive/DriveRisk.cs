using System.Text.RegularExpressions;

namespace Beacon.Drive;

/// <summary>
/// BETA. Sentinel-style check for one Beacon Drive action: anything that looks destructive or
/// outward-facing (delete, send, purchase, close without saving...) waits for the user's yes.
/// Deliberately over-cautious: a needless question costs a click, a missed one can cost an email.
/// </summary>
public static partial class DriveRisk
{
    [GeneratedRegex(@"\b(delete|remove|erase|discard|don['’]?t save|do not save|without saving|trash|bin|uninstall|format|wipe|reset|send|submit|post|publish|reply|forward|share|purchase|buy|pay|checkout|check out|place order|order|subscribe|confirm|transfer|close|exit|quit|sign out|log ?out|empty|overwrite|replace all)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Words();

    /// <summary>Key chords that delete, close or send on their own.</summary>
    static readonly HashSet<string> RiskyKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "delete", "del", "shift+delete", "shift+del", "alt+f4", "ctrl+w", "ctrl+f4", "ctrl+enter", "ctrl+shift+delete", "ctrl+d",
    };

    /// <summary>Why this needs the user's yes, or null when it may run.</summary>
    public static string? Check(DriveAction a, UiaSnapshot snap, string command)
    {
        if (a.ModelSaysRisky) return "the AI flagged it as hard to undo";

        if (a.Kind == "key" && a.Keys is { } keys)
        {
            var norm = string.Join('+', keys.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
            if (RiskyKeys.Contains(norm)) return $"the key {keys} can delete, close or send";
            // Enter in a window whose command mentions sending/buying is the classic "send" click.
            if (norm == "enter" && Words().IsMatch(command)) return "Enter may send or submit here";
        }

        if (a.Target is int id && snap.Nodes.TryGetValue(id, out var node) && a.Kind == "click")
        {
            var m = Words().Match(node.Name);
            if (m.Success) return $"the button says \"{m.Value}\"";
        }

        return null;
    }
}

using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Beacon.Core;
using Microsoft.Win32;

namespace Beacon.Assistant;

/// <summary>
/// How Nova teaches itself new skills. For something Beacon's own commands can't do ("connect
/// NordVPN to India"), Nova looks for the app on this PC (<see cref="FindApp"/>), writes a small
/// PowerShell script or a site-search link for it, and saves that as a custom command the user
/// reviews once (<see cref="Make"/>). From then on it's a skill: Nova picks it by name and runs
/// it with an input ("India"), and the user can edit or delete it in Settings like any other.
///
/// Safety:
/// <list type="bullet">
/// <item>The user sees every script before it's saved; nothing is saved without their yes.</item>
/// <item>A script never has its input pasted into it: it reads $env:NOVA_INPUT, so text Nova
/// passes it (perhaps from an email) is data, not code.</item>
/// <item><see cref="Risky"/> lets a script run without asking only when everything in it is on a
/// short list of things known to be harmless (start an app by its path, wait, check, print).
/// Anything else (deleting, downloading, other code, settings) asks before every run.</item>
/// <item>Sentinel won't let Nova write a script while untrusted text is in view.</item>
/// </list>
/// </summary>
public static partial class ScriptSmith
{
    public const int MaxScript = 4000;

    /// <summary>What Nova found for an app name: installed programs, their folders and the programs inside.</summary>
    public static string FindApp(string name)
    {
        name = name.Trim();
        if (name.Length < 2) return "Say which app to look for.";

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (display, folder, icon) in Installed())
        {
            if (!Matches(display, name) && !Matches(Path.GetFileName(folder.TrimEnd('\\')), name)) continue;
            if (!seen.Add(display + "|" + folder)) continue;
            var line = new StringBuilder($"- {display}");
            if (folder.Length > 0) line.Append($", installed in {folder}");
            var exes = Programs(folder, icon);
            if (exes.Count > 0) line.Append(". Programs: " + string.Join("; ", exes));
            found.Add(line.ToString());
            if (found.Count >= 5) break;
        }

        // A command-line tool on PATH ("nordvpn", "git", "winget").
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var exe = Path.Combine(Environment.ExpandEnvironmentVariables(dir.Trim()), name.Replace(" ", "") + ".exe");
                if (File.Exists(exe) && seen.Add(exe)) { found.Add($"- {exe} (on PATH)"); break; }
            }
            catch (ArgumentException) { }
        }

        return found.Count == 0
            ? $"\"{name}\" isn't installed on this PC (not in the installed programs list or on PATH)."
            : $"Found on this PC:\n{string.Join("\n", found)}";
    }

    static bool Matches(string? text, string name) =>
        !string.IsNullOrEmpty(text) &&
        Squash(text).Contains(Squash(name), StringComparison.OrdinalIgnoreCase);

    static string Squash(string s) => new(s.Where(char.IsLetterOrDigit).ToArray());

    /// <summary>Installed programs from the uninstall lists (machine, 32-bit and this user).</summary>
    static IEnumerable<(string Display, string Folder, string Icon)> Installed()
    {
        foreach (var (hive, path) in new[]
                 {
                     (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                     (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
                     (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                 })
        {
            using var root = hive.OpenSubKey(path);
            if (root is null) continue;
            foreach (var sub in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(sub);
                if (key?.GetValue("DisplayName") is not string display || display.Length == 0) continue;
                var folder = (key.GetValue("InstallLocation") as string ?? "").Trim('"', ' ');
                var icon = (key.GetValue("DisplayIcon") as string ?? "").Split(',')[0].Trim('"', ' ');
                if (folder.Length == 0 && icon.Length > 0) folder = Path.GetDirectoryName(icon) ?? "";
                yield return (display, folder, icon);
            }
        }
    }

    /// <summary>Up to a dozen .exe files in the app's folder (and one level down), uninstallers left out.</summary>
    static List<string> Programs(string folder, string icon)
    {
        var list = new List<string>();
        try
        {
            if (folder.Length > 0 && Directory.Exists(folder))
            {
                foreach (var exe in Directory.EnumerateFiles(folder, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true }))
                {
                    var file = Path.GetFileName(exe);
                    if (file.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || file.Contains("update", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(exe);
                    if (list.Count >= 12) break;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (list.Count == 0 && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon)) list.Add(icon);
        return list;
    }

    /// <summary>
    /// Checks and builds the command Nova wants to save. Returns the command, or the reason it can't be
    /// saved (for Nova to fix and try again).
    /// </summary>
    public static (CustomCommand? Command, string? Error) Make(string name, string description, string keywords,
        string kind, string body, string input, IReadOnlyList<CustomCommand> existing)
    {
        name = OneLine(name, 60);
        if (name.Length < 3) return (null, "Give the command a short name, for example \"NordVPN connect\".");
        body = body.Trim();
        if (body.Length == 0) return (null, "The script (or search link) is empty.");
        if (body.Length > MaxScript) return (null, $"The script is too long (over {MaxScript} characters). Keep it short and to one job.");

        var mine = existing.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        if (mine is { MadeByNova: false })
            return (null, $"The user already has a command called \"{name}\". Use run_command with it, or pick another name.");

        var command = new CustomCommand
        {
            Id = mine?.Id ?? Guid.NewGuid().ToString("n")[..12],
            Name = name,
            Description = OneLine(description, 200),
            Keywords = OneLine(keywords, 120),
            Input = OneLine(input, 60),
            MadeByNova = true,
            ExposeToAi = true,
            Glyph = "",
        };

        if (kind.Trim().ToLowerInvariant() is "search" or "link" or "url" or "web")
        {
            if (!Uri.TryCreate(body.Replace(CustomCommand.QueryToken, "x", StringComparison.OrdinalIgnoreCase), UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || !LiveAnswers.IsPublic(uri))
                return (null, "A search command needs an https link to a public site, with {query} where the search words go.");
            command.Kind = CustomCommandKind.WebSearch;
            command.Target = body;
            if (command.Input.Length == 0 && command.TakesQuery) command.Input = "what to search for";
        }
        else
        {
            if (body.Contains(CustomCommand.QueryToken, StringComparison.OrdinalIgnoreCase))
                return (null, "Don't use {query} in a script: read the input from $env:NOVA_INPUT instead.");
            command.Kind = CustomCommandKind.PowerShell;
            command.Target = body;
            command.RequiresConfirmation = Risky(body) is not null;
        }

        // Rewriting one of Nova's own commands keeps what the user chose for it in Settings.
        if (mine is not null)
        {
            command.RequiresConfirmation |= mine.RequiresConfirmation;
            command.ExposeToAi = mine.ExposeToAi;
            command.HotkeyModifiers = mine.HotkeyModifiers;
            command.HotkeyVirtualKey = mine.HotkeyVirtualKey;
            command.WorkingDirectory = mine.WorkingDirectory;
            command.Glyph = mine.Glyph;
            command.Replaces = mine.Target;
        }
        return (command, null);
    }

    static string OneLine(string s, int max)
    {
        var t = Regex.Replace(s ?? "", @"\s+", " ").Trim();
        return t.Length <= max ? t : t[..max];
    }

    /// <summary>The commands Nova can pick from, one line each, for its instructions.</summary>
    public static string Catalog(IEnumerable<CustomCommand> commands)
    {
        var lines = commands.Where(c => c.ExposeToAi).Take(40).Select(c =>
            $"- \"{c.Name}\"" +
            (c.TakesQuery ? $" (input: {(c.Input.Length > 0 ? c.Input : "text")})" : "") +
            (c.Description.Length > 0 ? $": {c.Description}" : "") +
            (c.MadeByNova ? " [you made this]" : "")).ToList();
        return lines.Count == 0 ? "" : "\n\nSaved commands you can run with run_command:\n" + string.Join("\n", lines);
    }
}

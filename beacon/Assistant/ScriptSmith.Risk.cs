using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Beacon.Assistant;

public static partial class ScriptSmith
{
    /// <summary>
    /// Why a script needs asking before every run, or null when it only drives apps.
    ///
    /// An allowlist, not a list of bad words: a script runs freely only when every command in it
    /// is one known to be harmless (start a program by its full path, wait, check a process or a
    /// path, print a line), it calls no .NET methods beyond a few string ones, and every program
    /// it starts is named in the script itself and isn't one that runs other code (cmd, mshta,
    /// powershell...). Anything else, or anything this can't read for certain, asks every run.
    /// A false alarm costs a tap; a miss could cost files.
    /// </summary>
    public static string? Risky(string script)
    {
        try { return new RiskReader().Check(script ?? "", 0); }
        catch (Exception e) when (e is not OutOfMemoryException) { return "I couldn't read all of it to check it"; }
    }

    sealed partial class RiskReader
    {
        const char Mark = '\u0001';   // a quoted string, replaced by Mark + its number + Mark

        readonly List<(string Text, bool Expands)> _literals = [];
        readonly Dictionary<string, string?> _vars = new(StringComparer.OrdinalIgnoreCase);

        public string? Check(string script, int depth)
        {
            if (depth > 4) return "it nests code too deeply to check";
            foreach (var ch in script)
                if ((char.IsControl(ch) && ch is not ('\r' or '\n' or '\t')) || char.GetUnicodeCategory(ch) == UnicodeCategory.Format)
                    return "it has hidden characters in it";

            var inner = new List<string>();
            var (code, problem) = Strip(script, inner);
            if (problem is not null) return problem;
            Learn(code);
            foreach (var sub in inner)
                if (Check(sub, depth + 1) is { } why) return why;
            return Scan(code);
        }

        // ---------------------------------------------------------------- strings and comments out

        static bool IsSq(char c) => c is '\'' or '‘' or '’' or '‚' or '‛';
        static bool IsDq(char c) => c is '"' or '“' or '”' or '„';

        string Literal(string text, bool expands)
        {
            _literals.Add((text, expands));
            return $"{Mark}{_literals.Count - 1}{Mark}";
        }

        /// <summary>The code with every string replaced by a placeholder and comments removed;
        /// code inside "$( )" in a string goes to <paramref name="inner"/>, to be checked too.</summary>
        (string Code, string? Problem) Strip(string s, List<string> inner)
        {
            var sb = new StringBuilder();
            var i = 0;
            while (i < s.Length)
            {
                var c = s[i];

                // Here-strings: @" or @' at the end of a line, closed by "@ or '@ at the start of one.
                if (c == '@' && i + 1 < s.Length && (IsSq(s[i + 1]) || IsDq(s[i + 1])))
                {
                    var nl = s.IndexOf('\n', i + 2);
                    if (nl >= 0 && s[(i + 2)..nl].Trim().Length == 0)
                    {
                        var dq = IsDq(s[i + 1]);
                        var end = -1;
                        for (var k = nl + 1; k < s.Length - 1; k++)
                            if ((k == nl + 1 || s[k - 1] == '\n') && (dq ? IsDq(s[k]) : IsSq(s[k])) && s[k + 1] == '@') { end = k; break; }
                        if (end < 0) return ("", "it has text that's never closed");
                        var body = s[(nl + 1)..end].TrimEnd('\r', '\n');
                        var bad = false;
                        var expands = dq && Subexpressions(body, inner, out bad);
                        if (bad) return ("", "it has code inside text that I can't read");
                        sb.Append(Literal(body, expands));
                        i = end + 2;
                        continue;
                    }
                }

                if (IsSq(c))
                {
                    var text = new StringBuilder();
                    var j = i + 1;
                    for (; j < s.Length; j++)
                    {
                        if (!IsSq(s[j])) { text.Append(s[j]); continue; }
                        if (j + 1 < s.Length && IsSq(s[j + 1])) { text.Append('\''); j++; continue; }
                        break;
                    }
                    if (j >= s.Length) return ("", "it has text that's never closed");
                    sb.Append(Literal(text.ToString(), false));
                    i = j + 1;
                    continue;
                }

                if (IsDq(c))
                {
                    var j = i + 1;
                    for (; j < s.Length; j++)
                    {
                        if (s[j] == '`') { j++; continue; }
                        if (s[j] == '$' && j + 1 < s.Length && s[j + 1] == '(')
                        {
                            var close = Balanced(s, j + 1);
                            if (close < 0) return ("", "it has code inside text that I can't read");
                            j = close;
                            continue;
                        }
                        if (!IsDq(s[j])) continue;
                        if (j + 1 < s.Length && IsDq(s[j + 1])) { j++; continue; }
                        break;
                    }
                    if (j >= s.Length) return ("", "it has text that's never closed");
                    var raw = s[(i + 1)..j];
                    var expands = Subexpressions(raw, inner, out var bad);
                    if (bad) return ("", "it has code inside text that I can't read");
                    sb.Append(Literal(raw, expands));
                    i = j + 1;
                    continue;
                }

                if (c == '#' || (c == '<' && i + 1 < s.Length && s[i + 1] == '#'))
                {
                    // A comment only where a new word starts; "a#b" is one word to PowerShell.
                    var prev = sb.Length == 0 ? ' ' : sb[^1];
                    if (!char.IsWhiteSpace(prev) && ";|{}()&=,".IndexOf(prev) < 0)
                        return ("", "it has a # inside a word, which can hide what runs");
                    if (c == '#')
                    {
                        var nl = s.IndexOf('\n', i);
                        i = nl < 0 ? s.Length : nl;
                    }
                    else
                    {
                        var end = s.IndexOf("#>", i + 2, StringComparison.Ordinal);
                        if (end < 0) return ("", "it has a comment that's never closed");
                        sb.Append(' ');
                        i = end + 2;
                    }
                    continue;
                }

                sb.Append(c);
                i++;
            }
            return (sb.ToString(), null);
        }

        /// <summary>Index of the ")" closing the "(" at <paramref name="open"/>, skipping strings; -1 if none.</summary>
        static int Balanced(string s, int open)
        {
            var depth = 0;
            for (var k = open; k < s.Length; k++)
            {
                var c = s[k];
                if (IsSq(c) || IsDq(c))
                {
                    var dq = IsDq(c);
                    k++;
                    while (k < s.Length && !(dq ? IsDq(s[k]) : IsSq(s[k]))) { if (s[k] == '`') k++; k++; }
                    continue;
                }
                if (c == '`') { k++; continue; }
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0) return k;
            }
            return -1;
        }

        /// <summary>Collects the code in each "$( )" of a double-quoted string. True when the string expands anything.</summary>
        static bool Subexpressions(string text, List<string> inner, out bool bad)
        {
            bad = false;
            var expands = false;
            for (var j = 0; j < text.Length; j++)
            {
                if (text[j] == '`') { j++; continue; }
                if (text[j] != '$' || j + 1 >= text.Length) continue;
                var next = text[j + 1];
                if (next == '(')
                {
                    var close = Balanced(text, j + 1);
                    if (close < 0) { bad = true; return true; }
                    inner.Add(text[(j + 2)..close]);
                    expands = true;
                    j = close;
                }
                else if (char.IsLetterOrDigit(next) || next is '_' or '{' or ':' or '?' or '$') expands = true;
            }
            return expands;
        }

        // ---------------------------------------------------------------- what variables hold

        [GeneratedRegex(@"\$(?:script:|global:|local:|private:)?\{?(\w+)\}?\s*([+\-*/%]?=)(?!=)\s*([^\r\n;|}]*)")]
        private static partial Regex AssignRx();

        /// <summary>Records which variables only ever hold one fixed piece of text, like a program's path.</summary>
        void Learn(string code)
        {
            foreach (Match m in AssignRx().Matches(code))
            {
                var name = m.Groups[1].Value;
                var value = m.Groups[3].Value.Trim();
                string? text = null;
                if (m.Groups[2].Value == "=" && PlaceholderRx().Match(value) is { Success: true } p)
                    text = Resolve(p.Value);
                _vars[name] = _vars.TryGetValue(name, out var before) && before != text ? null : text;
            }
        }

        [GeneratedRegex("^\u0001(\\d+)\u0001$")]
        private static partial Regex PlaceholderRx();

        [GeneratedRegex(@"^\$(?:script:|global:|local:|private:)?\{?(\w+)\}?$")]
        private static partial Regex VariableRx();

        [GeneratedRegex(@"\$\{?env:(ProgramFiles\(x86\)|ProgramFiles|ProgramW6432|LOCALAPPDATA|APPDATA|USERPROFILE|SystemRoot|windir|ProgramData|PUBLIC)\}?", RegexOptions.IgnoreCase)]
        private static partial Regex KnownFolderRx();

        /// <summary>The fixed text a word stands for (a string, or a variable holding one); null when it's decided while running.</summary>
        string? Resolve(string token)
        {
            token = token.Trim().TrimEnd(',');
            if (PlaceholderRx().Match(token) is { Success: true } p)
            {
                var (text, expands) = _literals[int.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture)];
                if (!expands) return text;
                var known = KnownFolderRx().Replace(text, m => Environment.ExpandEnvironmentVariables($"%{m.Groups[1].Value}%"));
                return known.Contains('$') ? null : known.Replace("`", "");
            }
            if (VariableRx().Match(token) is { Success: true } v)
                return _vars.TryGetValue(v.Groups[1].Value, out var held) ? held : null;
            if (token.StartsWith('$') || token.Contains(Mark)) return null;
            return token;
        }

        // ---------------------------------------------------------------- the checks

        [GeneratedRegex(@"\.\s*([A-Za-z_]\w*)\s*\(")]
        private static partial Regex MethodRx();

        [GeneratedRegex(@"[\d*]?>{1,2}(?!&[12])(?!\s*\$null\b)")]
        private static partial Regex RedirectRx();

        [GeneratedRegex(@"\r?\n|;|\|\||&&|\||\{|\}|\(|\)")]
        private static partial Regex StatementRx();

        static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
        {
            "Trim", "TrimStart", "TrimEnd", "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "Contains",
            "StartsWith", "EndsWith", "Replace", "Split", "Substring", "IndexOf", "LastIndexOf", "ToString", "PadLeft",
            "PadRight", "Equals", "CompareTo", "GetType", "AddDays", "AddHours", "AddMinutes", "AddSeconds", "WaitForExit", "Refresh",
        };

        string? Scan(string code)
        {
            if (code.Contains("::", StringComparison.Ordinal)) return "it calls .NET code directly";
            if (Regex.IsMatch(code, @"\.\s*[\$\u0001]")) return "it picks what to call while it runs";
            foreach (Match m in MethodRx().Matches(code))
                if (!SafeMethods.Contains(m.Groups[1].Value)) return $"it calls .{m.Groups[1].Value}()";
            if (Regex.IsMatch(code, @"\$\{?(ExecutionContext|Host)\b", RegexOptions.IgnoreCase)) return "it reaches into PowerShell itself";
            if (RedirectRx().IsMatch(code)) return "it writes to files";
            if (Regex.IsMatch(code, @"&\s*\(")) return "it runs something chosen while it runs";
            if (Regex.IsMatch(code, @"(^|[\s;|{(=])@\w")) return "it passes a bundle of settings I can't check (@splatting)";

            foreach (var part in StatementRx().Split(code))
                if (Statement(part) is { } why) return why;
            return null;
        }

        static readonly Regex[] Leading =
        [
            new(@"^\[[^\]\u0001]*\]\s*"),                                              // [void], [int]
            new(@"^\$[\w:{}]+(\.\w+)*(\[[^\]]*\])?\s*([+\-*/%]?=)(?!=)\s*"),           // $x = ..., $p.Name = ...
            new(@"^(return|throw|exit|else|elseif|try|finally|do|in)\b\s*", RegexOptions.IgnoreCase),
        ];

        string? Statement(string s)
        {
            s = s.Trim();
            for (var changed = true; changed && s.Length > 0;)
            {
                changed = false;
                foreach (var rx in Leading)
                {
                    var m = rx.Match(s);
                    if (m.Success && m.Length > 0) { s = s[m.Length..].TrimStart(); changed = true; }
                }
            }
            if (s.Length == 0) return null;

            var c = s[0];
            if (c == '&') return s.Length == 1 ? null : CallTarget(s[1..].Trim());
            // ".Name" after a ")" is a member (methods were checked already); ". x" or ".\x" runs a script.
            if (c == '.') return s.Length > 1 && (char.IsLetterOrDigit(s[1]) || s[1] == '_') ? null : "it runs another script (dot-sourcing)";
            if (c == Mark || c is '$' or '[' or '@' or '-' or '+' or '!' or ',' || char.IsDigit(c)) return null;   // an expression
            if (char.IsLetter(c) || c is '_' or '%' or '?' or '\\') return Command(s);
            return $"I couldn't read part of it ({Short(s)})";
        }

        static string Short(string s) => s.Length <= 30 ? s : s[..30] + "…";

        static (string Token, string After) First(string s)
        {
            var cut = 0;
            while (cut < s.Length && !char.IsWhiteSpace(s[cut])) cut++;
            return (s[..cut], s[cut..].Trim());
        }

        string? Command(string s)
        {
            var (token, rest) = First(s);
            if (token.Contains(Mark)) return "it builds a program's name from text";
            var name = token.ToLowerInvariant();

            if (name is "%" or "foreach-object" or "foreach")
                return rest.Length == 0 || Regex.IsMatch(rest, @"^-(process|begin|end)\b", RegexOptions.IgnoreCase)
                    ? null : "it calls a method on each item";
            if (Keywords.Contains(name)) return null;
            if (name is "start-process" or "start" or "saps") return StartProcess(rest);
            if (Allowed.Contains(name)) return null;
            if (Families.TryGetValue(name, out var why)) return why;
            if (name.Contains('\\') || name.Contains('/') || name.EndsWith(".exe", StringComparison.Ordinal) || Path.HasExtension(name))
                return Program(token);
            return $"it uses {token}, which isn't on my list of harmless commands";
        }

        /// <summary>After "&amp;": a program by its path (fixed in the script), or a command's name.</summary>
        string? CallTarget(string rest)
        {
            var (token, _) = First(rest);
            var text = Resolve(token);
            if (text is null) return "it runs a program chosen while it runs";
            if (text.Contains('\\') || text.Contains('/') || text.Contains(':') || Path.HasExtension(text)) return Program(text);
            return Command(text);
        }

        static readonly string[] StartParams =
            ["filepath", "argumentlist", "wait", "passthru", "nonewwindow", "windowstyle", "workingdirectory", "verb",
             "redirectstandardoutput", "redirectstandarderror", "redirectstandardinput", "loaduserprofile"];

        string? StartProcess(string rest)
        {
            var tokens = rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string? file = null;
            var hadArgs = false;
            for (var i = 0; i < tokens.Length; i++)
            {
                var t = tokens[i];
                string TakeValue()
                {
                    var value = i + 1 < tokens.Length ? tokens[++i] : "";
                    while (value.EndsWith(',') && i + 1 < tokens.Length) value += tokens[++i];   // -ArgumentList "a", "b"
                    return value;
                }

                if (t.Length > 1 && t[0] == '-' && char.IsLetter(t[1]))
                {
                    var p = t[1..].TrimEnd(':').ToLowerInvariant();
                    p = p switch { "args" => "argumentlist", "path" or "pspath" => "filepath", _ => p };
                    var hits = StartParams.Where(k => k.StartsWith(p, StringComparison.Ordinal)).ToList();
                    var full = StartParams.Contains(p) ? p : hits.Count == 1 ? hits[0] : null;
                    if (full is null) return $"it starts a program in a way I can't check ({t})";
                    if (full is "wait" or "passthru" or "nonewwindow" or "loaduserprofile") continue;
                    if (full.StartsWith("redirect", StringComparison.Ordinal)) return "it writes to files";
                    var value = TakeValue();
                    if (full == "filepath") file = value;
                    else if (full == "argumentlist") hadArgs = true;
                    else if (full == "verb")
                    {
                        var verb = Resolve(value)?.Trim();
                        if (verb is null || !verb.Equals("open", StringComparison.OrdinalIgnoreCase))
                            return verb is not null && verb.Equals("runas", StringComparison.OrdinalIgnoreCase)
                                ? "it asks for admin rights" : $"it starts a program with -Verb {verb ?? "(chosen while it runs)"}";
                    }
                    continue;
                }
                if (file is null) file = t;
                else if (!hadArgs) { hadArgs = true; i--; TakeValue(); }
                else return $"it starts a program in a way I can't check ({t})";
            }
            if (file is null) return "it starts a program it doesn't name";
            var text = Resolve(file);
            return text is null ? "it starts a program chosen while it runs" : Program(text);
        }

        /// <summary>A program or link named in full in the script: fine unless it's one that runs other code.</summary>
        static string? Program(string text)
        {
            text = text.Trim().Trim('"', '\'');
            if (text.Length == 0) return "it starts a program it doesn't name";
            if (Regex.IsMatch(text, @"^https?://", RegexOptions.IgnoreCase) || text.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
                return null;
            if (Regex.IsMatch(text, @"^[a-z][a-z0-9+.\-]+:(?![\\/])", RegexOptions.IgnoreCase))
                return "it opens a kind of link that can run things";
            string file;
            try { file = Path.GetFileName(text); }
            catch (ArgumentException) { return "it starts a program I can't make out"; }
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is not ("" or ".exe")) return $"it opens {file}, which could run other code";
            var bare = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            if (RunsCode.Contains(bare)) return $"it runs {file}, which can run other code or change the system";
            return null;
        }

        // ---------------------------------------------------------------- the lists

        static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
        {
            "if", "elseif", "else", "switch", "while", "for", "do", "until", "try", "catch", "finally", "return", "exit",
            "break", "continue", "throw", "param", "function", "filter", "begin", "process", "end", "default", "trap", "in",
        };

        /// <summary>Commands that only look, wait or print.</summary>
        static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
        {
            "write-output", "write-host", "write-error", "write-warning", "write-verbose", "write-information", "echo",
            "start-sleep", "sleep", "get-process", "gps", "ps", "wait-process", "get-date", "test-path", "join-path",
            "split-path", "resolve-path", "get-item", "gi", "get-childitem", "gci", "dir", "ls", "get-content", "gc", "cat",
            "get-itemproperty", "gp", "get-itempropertyvalue", "gpv", "select-object", "select", "where-object", "where", "?",
            "sort-object", "sort", "measure-object", "measure", "group-object", "group", "out-null", "out-string", "out-host",
            "format-list", "fl", "format-table", "ft", "get-service", "gsv", "get-netadapter", "get-netconnectionprofile",
            "get-netipaddress", "test-connection", "test-netconnection", "get-clipboard", "set-clipboard", "get-location", "gl",
            "pwd", "set-location", "cd", "sl", "chdir", "push-location", "pushd", "pop-location", "popd", "new-timespan",
            "get-random", "convertto-json", "convertfrom-json", "select-string", "sls", "compare-object", "compare", "diff",
            "get-member", "gm", "get-culture", "get-uptime", "get-volume", "get-psdrive", "gdr", "get-ciminstance",
            "get-wmiobject", "gwmi", "get-filehash", "get-computerinfo", "get-appxpackage", "get-startapps", "get-host",
            "get-variable", "gv", "test-json", "out-default",
        };

        /// <summary>Commands that aren't harmless, with what they do in the user's words.</summary>
        static readonly Dictionary<string, string> Families = Build(
            ("it deletes files", "remove-item ri rm rmdir rd del erase clear-content clc clear-item cli clear-recyclebin remove-itemproperty rp format-volume clear-disk"),
            ("it downloads or uploads", "invoke-webrequest iwr wget curl invoke-restmethod irm start-bitstransfer"),
            ("it runs other code", "invoke-expression iex invoke-command icm add-type import-module ipmo start-job sajb invoke-item ii new-object set-alias sal new-alias nal register-objectevent register-engineevent invoke-cimmethod invoke-wmimethod get-command gcm"),
            ("it writes or moves files", "out-file set-content sc add-content ac new-item ni copy-item cp copy cpi move-item mv move mi rename-item ren rni tee-object tee export-csv export-clixml set-item si"),
            ("it changes system or security settings", "set-itemproperty sp new-itemproperty set-mppreference add-mppreference set-executionpolicy set-service new-service register-scheduledtask set-acl new-netfirewallrule set-netfirewallprofile"),
            ("it closes, installs or removes programs, or shuts down", "stop-process kill spps stop-service restart-service stop-computer restart-computer uninstall-package remove-appxpackage install-package"));

        static Dictionary<string, string> Build(params (string Why, string Names)[] families)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (why, names) in families)
                foreach (var name in names.Split(' ')) map[name] = why;
            return map;
        }

        /// <summary>Programs that run other code, fetch files or change the system, whatever they're given.</summary>
        static readonly HashSet<string> RunsCode = new(StringComparer.OrdinalIgnoreCase)
        {
            "cmd", "powershell", "pwsh", "powershell_ise", "wscript", "cscript", "mshta", "rundll32", "regsvr32", "certutil",
            "bitsadmin", "reg", "regedit", "regini", "schtasks", "at", "sc", "net", "net1", "netsh", "msiexec", "wmic", "curl",
            "wget", "bash", "wsl", "wslhost", "python", "python3", "pythonw", "py", "node", "java", "javaw", "msbuild",
            "installutil", "regasm", "regsvcs", "cmstp", "forfiles", "explorer", "bcdedit", "vssadmin", "wevtutil", "takeown",
            "icacls", "cacls", "attrib", "shutdown", "taskkill", "format", "diskpart", "cipher", "robocopy", "xcopy", "ftp",
            "tftp", "winget", "choco", "scoop", "msdt", "hh", "conhost", "runas", "sdbinst", "odbcconf", "mavinject", "pcalua",
            "mmc", "control", "msconfig", "sfc", "dism", "pnputil", "fsutil", "setx", "wusa", "ieexec", "presentationhost",
            "dotnet", "csc", "vbc", "jsc", "git", "ssh", "scp", "sftp", "tar", "expand", "extrac32", "makecab", "esentutl",
            "replace", "finger", "msxsl", "infdefaultinstall", "syncappvpublishingserver", "scriptrunner", "appvlp",
        };
    }
}

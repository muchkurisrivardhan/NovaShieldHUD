using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Beacon.Core;

/// <summary>
/// PC Care: finds and removes junk, frees memory, manages startup and background apps, and sets
/// the Windows power mode. Everything here runs as the signed-in user (Beacon never runs as
/// administrator); the few jobs that need admin go through <see cref="PcCareAdmin"/>, which
/// asks once with a UAC prompt and then helps for the rest of the session.
///
/// Safety rules for every delete: only inside a known junk folder, never through a link or
/// junction out of it, never the folder itself, files in use are skipped, and temp folders only
/// lose files older than a day (as Windows Storage Sense does), so nothing a running app or
/// installer is still using.
/// </summary>
public static class PcCare
{
    // ------------------------------------------------------------------ junk

    /// <summary>One kind of junk: where it lives, what it is, and whether to clean it by default.</summary>
    public sealed record JunkSpot(string Key, string Name, string About, IReadOnlyList<string> Roots, TimeSpan MinAge, bool OnByDefault);

    public sealed record JunkFound(JunkSpot Spot, long Bytes, int Files);

    public const string RecycleKey = "recycle";

    public static IReadOnlyList<JunkSpot> Spots()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var temp = Path.GetTempPath();
        var spots = new List<JunkSpot>
        {
            new("temp", "Temporary files", "Left behind by apps and installers. Only files older than a day, so nothing in use now.",
                [temp], TimeSpan.FromDays(1), true),
            new("crash", "Crash dumps", "Memory snapshots saved when apps crashed. Only useful to developers.",
                [Path.Combine(local, "CrashDumps")], TimeSpan.Zero, true),
            new("reports", "Error reports", "Problem reports Windows keeps after they were sent (or not).",
                [Path.Combine(local, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(local, @"Microsoft\Windows\WER\ReportQueue")], TimeSpan.Zero, true),
            new("inet", "Windows internet cache", "Web files saved by Windows and apps that show web pages.",
                [Path.Combine(local, @"Microsoft\Windows\INetCache")], TimeSpan.Zero, true),
            new("browsers", "Browser caches", "Saved copies of web pages in Chrome, Edge, Brave and Firefox. Sites load a bit slower once; you stay signed in. Close browsers first for the most.",
                BrowserCaches(local), TimeSpan.Zero, true),
        };
        return spots.Select(s => s with { Roots = s.Roots.Where(Safe).ToList() }).Where(s => s.Roots.Count > 0).ToList();
    }

    /// <summary>The cache folders of every Chromium profile and Firefox profile on this account.</summary>
    static List<string> BrowserCaches(string local)
    {
        var roots = new List<string>();
        foreach (var data in new[] { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data" })
        {
            var dir = Path.Combine(local, data);
            if (!Directory.Exists(dir)) continue;
            foreach (var profile in SafeDirs(dir))
                foreach (var cache in new[] { "Cache", "Code Cache", "GPUCache" })
                {
                    var path = Path.Combine(profile, cache);
                    if (Directory.Exists(path)) roots.Add(path);
                }
        }
        var firefox = Path.Combine(local, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(firefox))
            foreach (var profile in SafeDirs(firefox))
            {
                var path = Path.Combine(profile, "cache2");
                if (Directory.Exists(path)) roots.Add(path);
            }
        return roots;
    }

    static IEnumerable<string> SafeDirs(string dir)
    {
        try { return new DirectoryInfo(dir).EnumerateDirectories().Where(d => !d.Attributes.HasFlag(FileAttributes.ReparsePoint)).Select(d => d.FullName).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>A root we may clean: a real, absolute folder deep inside the profile, never a drive or the profile itself.</summary>
    static bool Safe(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) return false;
        var full = Path.GetFullPath(root).TrimEnd('\\');
        if (full.Length < 12 || Path.GetPathRoot(full)?.TrimEnd('\\') == full) return false;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
        if (string.Equals(full, profile, StringComparison.OrdinalIgnoreCase)) return false;
        return Directory.Exists(full) && !new DirectoryInfo(full).Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,   // never follow a link out
    };

    static IEnumerable<FileInfo> FilesIn(JunkSpot spot)
    {
        var cutoff = DateTime.UtcNow - spot.MinAge;
        foreach (var root in spot.Roots)
        {
            IEnumerable<FileInfo> files;
            try { files = new DirectoryInfo(root).EnumerateFiles("*", Walk); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var f in files)
                if (spot.MinAge == TimeSpan.Zero || f.LastWriteTimeUtc < cutoff) yield return f;
        }
    }

    /// <summary>How much junk there is, per spot, plus the Recycle Bin. Reads only.</summary>
    public static Task<List<JunkFound>> ScanAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var found = new List<JunkFound>();
        foreach (var spot in Spots())
        {
            long bytes = 0; var count = 0;
            foreach (var f in FilesIn(spot))
            {
                ct.ThrowIfCancellationRequested();
                try { bytes += f.Length; count++; } catch (IOException) { }
            }
            found.Add(new(spot, bytes, count));
        }
        var bin = RecycleBin();
        found.Add(new(new JunkSpot(RecycleKey, "Recycle Bin", "Files you deleted. Emptying it can't be undone.", [], TimeSpan.Zero, false), bin.Bytes, (int)Math.Min(int.MaxValue, bin.Items)));
        return found;
    }, ct);

    public sealed record CleanResult(long Freed, int Removed, int Skipped);

    /// <summary>Removes the junk in the chosen spots. Files in use are skipped, not forced.</summary>
    public static Task<CleanResult> CleanAsync(IReadOnlyCollection<string> keys, CancellationToken ct = default) => Task.Run(() =>
    {
        long freed = 0; int removed = 0, skipped = 0;
        foreach (var spot in Spots().Where(s => keys.Contains(s.Key)))
        {
            foreach (var f in FilesIn(spot).ToList())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var size = f.Length;
                    if (f.IsReadOnly) f.IsReadOnly = false;
                    f.Delete();
                    freed += size; removed++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped++; }
            }
            foreach (var root in spot.Roots) RemoveEmptyFolders(root);
        }
        if (keys.Contains(RecycleKey))
        {
            var bin = RecycleBin();
            if (bin.Items > 0 && SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) == 0) { freed += bin.Bytes; removed += (int)Math.Min(int.MaxValue, bin.Items); }
        }
        return new CleanResult(freed, removed, skipped);
    }, ct);

    /// <summary>Empty folders left behind inside a root (deepest first). The root itself stays.</summary>
    static void RemoveEmptyFolders(string root)
    {
        try
        {
            var dirs = new DirectoryInfo(root).EnumerateDirectories("*", Walk).OrderByDescending(d => d.FullName.Length).ToList();
            foreach (var d in dirs)
                try { if (!d.EnumerateFileSystemInfos().Any()) d.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static (long Bytes, long Items) RecycleBin()
    {
        var info = new ShQueryRbInfo { Size = Marshal.SizeOf<ShQueryRbInfo>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.Bytes, info.Items) : (0, 0);
    }

    // ------------------------------------------------------------------ memory

    public sealed record Memory(long TotalMb, long AvailableMb, int LoadPercent, long CommittedMb, long CommitLimitMb)
    {
        public long InUseMb => TotalMb - AvailableMb;
    }

    public static Memory ReadMemory()
    {
        var s = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref s)) return new(0, 0, 0, 0, 0);
        const long mb = 1024 * 1024;
        return new((long)(s.TotalPhys / mb), (long)(s.AvailPhys / mb), (int)s.MemoryLoad,
            (long)((s.TotalPageFile - s.AvailPageFile) / mb), (long)(s.TotalPageFile / mb));
    }

    /// <summary>
    /// Trims every app's working set that this account may touch (the same first step as the
    /// RAM-booster tools): pages that haven't been used lately go back to Windows. Returns the MB
    /// of memory that became available. Apps fetch pages back as they need them.
    /// </summary>
    /// <remarks>
    /// Left alone, so the PC never feels frozen afterwards: Beacon itself, the app you're working
    /// in, and the Windows shell (they would all have to page back in at once). Only one boost
    /// runs at a time, and it stops after a few seconds whatever is left. With admin mode on, the
    /// admin helper then also empties the standby cache (the strong boost).
    /// Returns null if a boost is already running.
    /// </remarks>
    public static async Task<long?> BoostAsync()
    {
        if (Interlocked.Exchange(ref _boosting, 1) == 1) return null;
        try
        {
            var before = ReadMemory().AvailableMb;
            await Task.Run(TrimApps).ConfigureAwait(true);
            await Task.Delay(500).ConfigureAwait(true);
            var freed = Math.Max(0, ReadMemory().AvailableMb - before);
            if (PcCareAdmin.IsOn)
            {
                var strong = await PcCareAdmin.SendAsync("purge", TimeSpan.FromSeconds(30)).ConfigureAwait(true);
                freed += strong.Mb;
            }
            return freed;
        }
        finally { Interlocked.Exchange(ref _boosting, 0); }
    }

    static int _boosting;

    public static bool Boosting => Volatile.Read(ref _boosting) == 1;

    static void TrimApps()
    {
        var self = Environment.ProcessId;
        GetWindowThreadProcessId(GetForegroundWindow(), out var foreground);
        var session = Process.GetCurrentProcess().SessionId;
        var clock = Stopwatch.StartNew();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (clock.Elapsed > TimeSpan.FromSeconds(6)) continue;   // enough; dispose the rest
                try
                {
                    if (p.Id == self || p.Id == foreground || p.SessionId != session || Protected.Contains(p.ProcessName)) continue;
                    var handle = OpenProcess(0x1000 | 0x0100, false, p.Id);   // QUERY_LIMITED_INFORMATION | SET_QUOTA
                    if (handle == IntPtr.Zero) continue;
                    try { K32EmptyWorkingSet(handle); }
                    finally { CloseHandle(handle); }
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }
        }
    }

    // ------------------------------------------------------------------ background apps

    public sealed record AppUse(string Name, string Path, long RamMb, double CpuSeconds, int Count, bool HasWindow);

    /// <summary>Never offered for closing: Windows itself, the shell, security, and this suite.</summary>
    static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "csrss", "winlogon", "lsass", "svchost", "services", "smss", "wininit", "fontdrvhost", "sihost",
        "ctfmon", "taskhostw", "RuntimeBroker", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost",
        "conhost", "dllhost", "audiodg", "MsMpEng", "SecurityHealthSystray", "SecurityHealthService", "ApplicationFrameHost",
        "Beacon", "Dotline", "Filee", "WindowsTerminal", "OpenConsole", "LockApp", "SystemSettings",
    };

    /// <summary>Apps of this account by memory; with <paramref name="backgroundOnly"/>, those with no window (tray and helpers).</summary>
    public static Task<List<AppUse>> AppsAsync(bool backgroundOnly) => Task.Run(() =>
    {
        var session = Process.GetCurrentProcess().SessionId;
        var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var rows = new List<(string Name, string Path, long Ram, double Cpu, bool Window)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.SessionId != session || Protected.Contains(p.ProcessName)) continue;
                    var path = p.MainModule?.FileName;
                    if (string.IsNullOrEmpty(path) || path.StartsWith(windir, StringComparison.OrdinalIgnoreCase)) continue;
                    rows.Add((p.ProcessName, path, p.WorkingSet64, p.TotalProcessorTime.TotalSeconds, p.MainWindowHandle != IntPtr.Zero));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUse(g.Key, g.First().Path, g.Sum(r => r.Ram) / (1024 * 1024), g.Sum(r => r.Cpu), g.Count(), g.Any(r => r.Window)))
            .Where(a => !backgroundOnly || !a.HasWindow)
            .OrderByDescending(a => a.RamMb).ToList();
    });

    /// <summary>Ends every process of an app (asked for twice in the UI first). Returns how many ended.</summary>
    public static int Close(string name)
    {
        if (Protected.Contains(name)) return 0;
        var ended = 0;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
                try { p.Kill(); ended++; } catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { }
        return ended;
    }

    // ------------------------------------------------------------------ startup apps

    /// <summary>One app that starts at sign-in, where it's registered, and whether this account may switch it.</summary>
    public sealed record StartupApp(string Name, string Command, string Scope, bool Enabled, bool CanChange, string Approved, string? StoreKey);

    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
    const string StoreTasks = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static Task<List<StartupApp>> StartupAsync() => Task.Run(() =>
    {
        var list = new List<StartupApp>();
        void FromRun(RegistryKey hive, string key, string approved, string scope, bool canChange)
        {
            using var k = hive.OpenSubKey(key);
            if (k is null) return;
            foreach (var name in k.GetValueNames().Where(n => n.Length > 0))
                list.Add(new(name, k.GetValue(name)?.ToString() ?? "", scope, Enabled(hive, approved, name), canChange && !IsBeacon(name), approved, null));
        }
        FromRun(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run", "YOU", true);
        FromRun(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run", "ALL USERS", false);
        FromRun(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32", "ALL USERS", false);

        foreach (var (folder, hive, scope, canChange) in new[]
                 {
                     (Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, "YOU", true),
                     (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine, "ALL USERS", false),
                 })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var f in Directory.EnumerateFiles(folder).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            {
                var name = System.IO.Path.GetFileName(f);
                list.Add(new(System.IO.Path.GetFileNameWithoutExtension(f), f, scope, Enabled(hive, "StartupFolder", name), canChange, "StartupFolder", name));
            }
        }

        // Store apps (Teams, Phone Link...) keep their own switch: State 2 or 4 = on, 1 = off.
        using var store = Registry.CurrentUser.OpenSubKey(StoreTasks);
        if (store is not null)
            foreach (var app in store.GetSubKeyNames())
            {
                using var appKey = store.OpenSubKey(app);
                if (appKey is null) continue;
                foreach (var task in appKey.GetSubKeyNames())
                {
                    using var t = appKey.OpenSubKey(task);
                    if (t?.GetValue("State") is not int state) continue;
                    var nice = System.Text.RegularExpressions.Regex.Replace(app, "_[a-z0-9]{13}$", "");
                    list.Add(new(nice, "Store app (" + task + ")", "STORE APP", state is 2 or 4, true, "StoreTask", $@"{StoreTasks}\{app}\{task}"));
                }
            }
        return list.OrderByDescending(a => a.Enabled).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    });

    static bool IsBeacon(string name) => string.Equals(name, "Beacon", StringComparison.OrdinalIgnoreCase);

    /// <summary>Task Manager's own flag: the first byte odd means turned off.</summary>
    static bool Enabled(RegistryKey hive, string approved, string name)
    {
        using var k = hive.OpenSubKey($@"{ApprovedKey}\{approved}");
        return k?.GetValue(name) is not byte[] { Length: > 0 } flag || flag[0] % 2 == 0;
    }

    /// <summary>Turns a startup app on or off for this account, the way Task Manager does. Applies at the next sign-in.</summary>
    public static void SetStartup(StartupApp app, bool enable)
    {
        if (!app.CanChange) throw new InvalidOperationException("Only an administrator can change this one.");
        if (app.Approved == "StoreTask" && app.StoreKey is { } key)
        {
            using var t = Registry.CurrentUser.OpenSubKey(key, writable: true);
            t?.SetValue("State", enable ? 2 : 1, RegistryValueKind.DWord);
            return;
        }
        using var approved = Registry.CurrentUser.CreateSubKey($@"{ApprovedKey}\{app.Approved}");
        var flag = new byte[12];
        flag[0] = (byte)(enable ? 2 : 3);
        approved.SetValue(app.StoreKey ?? app.Name, flag, RegistryValueKind.Binary);
    }

    // ------------------------------------------------------------------ power mode

    /// <summary>Windows' power mode (the Settings > Power slider), which sets how fast the CPU may run.</summary>
    public static readonly (string Name, Guid Id, string About)[] PowerModes =
    [
        ("EFFICIENCY", new("961cc777-2547-4f9d-8174-7d86181b8a7a"), "Cooler and quieter, longest battery."),
        ("BALANCED", Guid.Empty, "Windows' default balance of speed and battery."),
        ("BEST PERFORMANCE", new("ded574b5-45a0-4f42-8737-46345c09c238"), "Lets the CPU run at full speed for longer: faster, warmer, more battery."),
    ];

    /// <summary>The current power mode, or null where Windows doesn't offer the slider (some desktops).</summary>
    public static Guid? PowerMode()
    {
        try { return PowerGetEffectiveOverlayScheme(out var id) == 0 ? id : null; }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { return null; }
    }

    /// <summary>
    /// Sets the power mode. Windows' function for it is undocumented, and on some PCs (ARM64)
    /// calling it can end the calling program outright, which no error handling can catch. So it
    /// runs in a short-lived copy of Beacon ("--power-mode"), and the mode is read back to check.
    /// The two ways of passing the mode are tried until one works, which is then remembered.
    /// </summary>
    public static async Task<bool> SetPowerModeAsync(Guid id)
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return false;
        // By reference first: it works on ARM64 (where by value fails) and is the same call on x64.
        foreach (var style in _powerStyle is { } known ? [known] : new[] { "ref", "value" })
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, $"--power-mode {id} {style}") { UseShellExecute = false, CreateNoWindow = true });
                if (p is null) continue;
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await p.WaitForExitAsync(limit.Token).ConfigureAwait(true);
            }
            catch (Exception e) when (e is Win32Exception or OperationCanceledException or InvalidOperationException) { continue; }
            if (PowerMode() == id) { _powerStyle = style; return true; }
        }
        return false;
    }

    static string? _powerStyle;

    /// <summary>The helper side ("Beacon.exe --power-mode &lt;id&gt; value|ref"): the risky call itself.</summary>
    public static bool SetPowerModeHere(Guid id, bool byRef)
    {
        try { return (byRef ? PowerSetActiveOverlaySchemeRef(ref id) : PowerSetActiveOverlayScheme(id)) == 0; }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { return false; }
    }

    // ------------------------------------------------------------------ disk

    public static (double FreeGb, double TotalGb) SystemDrive()
    {
        try
        {
            var d = new DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return (d.AvailableFreeSpace / 1073741824d, d.TotalSize / 1073741824d);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return (0, 0); }
    }

    // ------------------------------------------------------------------ native

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ShQueryRbInfo
    {
        public int Size;
        public long Bytes, Items;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool K32EmptyWorkingSet(IntPtr process);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string? root, ref ShQueryRbInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);
    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid id);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid id);
    [DllImport("powrprof.dll", EntryPoint = "PowerSetActiveOverlayScheme")] static extern uint PowerSetActiveOverlaySchemeRef(ref Guid id);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
}

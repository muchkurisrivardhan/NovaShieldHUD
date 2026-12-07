using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace Beacon.Core;

/// <summary>What the admin helper answered.</summary>
public sealed record AdminReply(bool Ok, string Message, long Mb = 0, long Bytes = 0);

/// <summary>
/// PC Care's admin mode. Beacon itself never runs as administrator; when the user turns admin
/// mode on, Windows asks once (UAC) and a small elevated copy of Beacon starts as a helper. For
/// the rest of the session it does the few jobs that need admin rights, so there are no more
/// prompts: the strong RAM boost (standby cache), all-users startup apps, and the deep clean.
///
/// Safety: the helper takes only a fixed list of jobs (no commands or paths from outside), only
/// over a pipe that only this user can open, only from Beacon's own program file, and it quits
/// as soon as Beacon closes or the pipe drops. Risky Windows calls run in the helper, so if one
/// ever fails hard, only the helper ends and Beacon carries on.
/// </summary>
public static class PcCareAdmin
{
    // ------------------------------------------------------------------ Beacon's side

    static Process? _helper;
    static NamedPipeClientStream? _pipe;
    static StreamReader? _reader;
    static StreamWriter? _writer;
    static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Raised when admin mode turns on or off (the helper started, stopped or was lost).</summary>
    public static event Action? Changed;

    public static bool IsOn
    {
        get
        {
            try { return _pipe is { IsConnected: true } && _helper is { HasExited: false }; }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return false; }
        }
    }

    /// <summary>Starts the helper (one UAC prompt). Returns null when admin mode is on, else why not.</summary>
    public static Task<string?> StartAsync() => StartAsync(elevate: true);

    /// <summary>Without elevation only for testing the helper's protocol: admin jobs then fail politely.</summary>
    internal static async Task<string?> StartAsync(bool elevate)
    {
        if (IsOn) return null;
        Stop(quiet: true);
        var name = "NovaShield.PcCare." + Guid.NewGuid().ToString("N");
        var exe = Environment.ProcessPath;
        if (exe is null) return "Couldn't find Beacon's program file.";
        try
        {
            _helper = Process.Start(new ProcessStartInfo(exe, $"--pccare-admin {Environment.ProcessId} {name}")
            {
                UseShellExecute = true, Verb = elevate ? "runas" : "", WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "Admin mode wasn't turned on: the Windows prompt was declined."; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return "Couldn't start admin mode: " + e.Message; }
        if (_helper is null) return "Couldn't start admin mode.";

        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        try { await pipe.ConnectAsync(20000).ConfigureAwait(true); }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            pipe.Dispose();
            Stop(quiet: true);
            return "The admin helper didn't answer. Try again.";
        }
        _pipe = pipe;
        _reader = new StreamReader(pipe);
        _writer = new StreamWriter(pipe) { AutoFlush = true };
        var ping = await SendAsync("ping", TimeSpan.FromSeconds(10)).ConfigureAwait(true);
        if (!ping.Ok) { Stop(quiet: true); return "The admin helper didn't answer: " + ping.Message; }
        Changed?.Invoke();
        return null;
    }

    /// <summary>Ends admin mode: the helper quits when its pipe closes.</summary>
    public static void Stop(bool quiet = false)
    {
        var was = _pipe is not null;
        try { _writer?.Dispose(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        try { _pipe?.Dispose(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        try { _helper?.Dispose(); } catch (InvalidOperationException) { }
        _pipe = null; _reader = null; _writer = null; _helper = null;
        if (was && !quiet) Changed?.Invoke();
    }

    /// <summary>One job for the helper. Never throws: a lost helper becomes a failed reply and admin mode turns off.</summary>
    public static async Task<AdminReply> SendAsync(string op, TimeSpan timeout, Dictionary<string, string>? args = null)
    {
        if (_writer is not { } writer || _reader is not { } reader) return new(false, "Admin mode is off.");
        await Gate.WaitAsync().ConfigureAwait(true);
        AdminReply reply;
        var lost = false;
        try
        {
            var request = new Dictionary<string, string>(args ?? []) { ["op"] = op };
            await writer.WriteLineAsync(JsonSerializer.Serialize(request)).ConfigureAwait(true);
            var read = reader.ReadLineAsync();
            if (await Task.WhenAny(read, Task.Delay(timeout)).ConfigureAwait(true) != read)
            {
                lost = true;
                reply = new(false, "The admin helper took too long and was stopped.");
            }
            else if (await read.ConfigureAwait(true) is not { } line)
            {
                lost = true;
                reply = new(false, "The admin helper stopped.");
            }
            else
                reply = JsonSerializer.Deserialize<AdminReply>(line) ?? new(false, "The admin helper gave no answer.");
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or JsonException or InvalidOperationException)
        {
            lost = true;
            reply = new(false, "The admin helper stopped.");
        }
        finally
        {
            Gate.Release();
        }
        if (lost) Stop();
        return reply;
    }

    // ------------------------------------------------------------------ the helper (elevated)

    /// <summary>Runs as "Beacon.exe --pccare-admin &lt;beacon pid&gt; &lt;pipe&gt;", elevated. Returns the exit code.</summary>
    public static int RunHelper(string[] args)
    {
        if (args.Length < 3 || !int.TryParse(args[1], out var parentId) || !args[2].StartsWith("NovaShield.PcCare.", StringComparison.Ordinal)) return 2;
        Process parent;
        try { parent = Process.GetProcessById(parentId); }
        catch (ArgumentException) { return 3; }

        // Only this user may open the pipe; one client.
        var me = WindowsIdentity.GetCurrent().User!;
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        using var server = NamedPipeServerStreamAcl.Create(args[2], PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, security);

        // Quit if Beacon goes away, whatever we're doing.
        _ = Task.Run(() => { try { parent.WaitForExit(); } catch (Exception) { } Environment.Exit(0); });

        var connect = server.WaitForConnectionAsync();
        if (!connect.Wait(TimeSpan.FromSeconds(30))) return 4;

        // Only Beacon's own program file may talk to us.
        if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out var clientId) || !SameProgram(clientId)) return 5;

        using var reader = new StreamReader(server);
        using var writer = new StreamWriter(server) { AutoFlush = true };
        while (true)
        {
            string? line;
            try { line = reader.ReadLine(); }
            catch (IOException) { return 0; }
            if (line is null) return 0;   // Beacon closed the pipe: admin mode off
            AdminReply reply;
            try { reply = Handle(JsonSerializer.Deserialize<Dictionary<string, string>>(line) ?? []); }
            catch (Exception e) when (e is not OutOfMemoryException) { reply = new(false, e.Message); }
            try { writer.WriteLine(JsonSerializer.Serialize(reply)); }
            catch (IOException) { return 0; }
        }
    }

    static bool SameProgram(uint pid)
    {
        try
        {
            using var client = Process.GetProcessById((int)pid);
            return string.Equals(client.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or Win32Exception or InvalidOperationException) { return false; }
    }

    static AdminReply Handle(Dictionary<string, string> req) => req.GetValueOrDefault("op") switch
    {
        "ping" => new(true, "ready"),
        "purge" => Purge(),
        "startup" => Startup(req.GetValueOrDefault("approved") ?? "", req.GetValueOrDefault("name") ?? "", req.GetValueOrDefault("enable") == "1"),
        "caches" => WindowsCaches(),
        "dism" => Dism(),
        _ => new(false, "Unknown job."),
    };

    /// <summary>The strong boost: trim every working set (all users), write out modified pages, empty the standby cache.</summary>
    static AdminReply Purge()
    {
        var before = PcCare.ReadMemory().AvailableMb;
        RtlAdjustPrivilege(13, true, false, out _);   // SeProfileSingleProcessPrivilege
        var status = 0;
        foreach (var command in new[] { 2, 3, 4 })   // EmptyWorkingSets, FlushModifiedList, PurgeStandbyList
        {
            var c = command;
            var s = NtSetSystemInformation(80, ref c, sizeof(int));
            if (command == 4) status = s;
        }
        Thread.Sleep(500);
        var freed = Math.Max(0, PcCare.ReadMemory().AvailableMb - before);
        return status == 0
            ? new(true, "Emptied the standby cache.", Mb: freed)
            : new(false, $"Windows didn't empty the standby cache (0x{status:X8}).", Mb: freed);
    }

    /// <summary>Switches an all-users startup app, only one that really exists, the way Task Manager does.</summary>
    static AdminReply Startup(string approved, string name, bool enable)
    {
        var exists = approved switch
        {
            "Run" => Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")?.GetValueNames().Contains(name) == true,
            "Run32" => Registry.LocalMachine.OpenSubKey(@"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")?.GetValueNames().Contains(name) == true,
            "StartupFolder" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Path.GetFileName(name))),
            _ => false,
        };
        if (!exists) return new(false, "That startup app isn't there any more.");
        using var key = Registry.LocalMachine.CreateSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\{approved}");
        var flag = new byte[12];
        flag[0] = (byte)(enable ? 2 : 3);
        key.SetValue(approved == "StartupFolder" ? Path.GetFileName(name) : name, flag, RegistryValueKind.Binary);
        return new(true, "Changed.");
    }

    /// <summary>Windows' own caches: Windows temp (older than a day), old update downloads, system error reports.</summary>
    static AdminReply WindowsCaches()
    {
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        var before = drive.AvailableFreeSpace;
        var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        DeleteOld(Path.Combine(windir, "Temp"), TimeSpan.FromDays(1));
        DeleteOld(Path.Combine(data, @"Microsoft\Windows\WER\ReportArchive"), TimeSpan.Zero);
        DeleteOld(Path.Combine(data, @"Microsoft\Windows\WER\ReportQueue"), TimeSpan.Zero);
        // Update downloads: the update services must be stopped while their cache is cleared.
        // A fixed script, passed encoded (no quoting to get wrong, no file to swap).
        const string script = """
            Stop-Service wuauserv, bits -Force -ErrorAction SilentlyContinue
            Remove-Item "$env:windir\SoftwareDistribution\Download\*" -Recurse -Force -ErrorAction SilentlyContinue
            Start-Service wuauserv, bits -ErrorAction SilentlyContinue
            try { Delete-DeliveryOptimizationCache -Force -ErrorAction Stop } catch {}
            """;
        RunHidden("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)), TimeSpan.FromMinutes(5));
        drive = new DriveInfo(drive.Name);
        return new(true, "Cleaned Windows temp, old update downloads and system error reports.", Bytes: Math.Max(0, drive.AvailableFreeSpace - before));
    }

    static AdminReply Dism()
    {
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        var before = drive.AvailableFreeSpace;
        var code = RunHidden("Dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /Quiet", TimeSpan.FromMinutes(40));
        drive = new DriveInfo(drive.Name);
        return code == 0
            ? new(true, "Cleaned old Windows component files.", Bytes: Math.Max(0, drive.AvailableFreeSpace - before))
            : new(false, $"DISM ended with code {code}.");
    }

    static void DeleteOld(string root, TimeSpan minAge)
    {
        if (!Directory.Exists(root)) return;
        var cutoff = DateTime.UtcNow - minAge;
        var walk = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", walk))
            try { if (minAge == TimeSpan.Zero || f.LastWriteTimeUtc < cutoff) f.Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static int RunHidden(string exe, string arguments, TimeSpan limit)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true });
        if (p is null) return -1;
        if (!p.WaitForExit(limit)) { try { p.Kill(true); } catch (Exception) { } return -2; }
        return p.ExitCode;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint clientProcessId);

    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int infoClass, ref int command, int length);
    [DllImport("ntdll.dll")] static extern int RtlAdjustPrivilege(int privilege, bool enable, bool currentThread, out bool wasEnabled);
}

using System.Diagnostics;
using System.IO;
using Beacon.Interop;

namespace Beacon.Core;

/// <summary>Executes user-defined commands. Shared by the typed list, hotkeys and the AI.</summary>
public static class CustomCommandRunner
{
    /// <summary>
    /// PowerShell snippets are user code and can hang. This bounds how long the launcher
    /// will wait before reporting back, so a runaway script cannot wedge the UI thread's
    /// continuation forever.
    /// </summary>
    private static readonly TimeSpan ScriptTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NovaScriptTimeout = TimeSpan.FromSeconds(90);

    public static async Task<string> RunAsync(
        CustomCommand command,
        string query,
        IntPtr targetWindow,
        FolderOpenMode folderMode,
        string? customManager,
        Action<string> notify,
        CancellationToken ct = default)
    {
        // Nova's scripts read their input from the environment; only a URL template is filled in (escaped).
        var target = command.MadeByNova && command.Kind == CustomCommandKind.PowerShell
            ? command.Target
            : Substitute(command.Target, query);
        var arguments = Substitute(command.Arguments, query);

        try
        {
            switch (command.Kind)
            {
                case CustomCommandKind.WebSearch:
                    Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                    return $"Opened {command.Name}.";

                case CustomCommandKind.OpenPath:
                    return OpenPath(target, folderMode, customManager, notify, command.Name);

                case CustomCommandKind.Launch:
                    return await LaunchAsync(command, target, arguments).ConfigureAwait(false);

                case CustomCommandKind.PowerShell:
                    return await RunPowerShellAsync(command, target, query, ct).ConfigureAwait(false);

                default:
                    return $"Don't know how to run {command.Name}.";
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return $"{command.Name} failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Run-box semantics, one line per thing to start. A single line is an ordinary launcher;
    /// several make a workspace - "start work" opening the editor, the project folder and the
    /// usual tabs in one go. Each line is independent: one typo must not stop the rest.
    /// </summary>
    private static async Task<string> LaunchAsync(CustomCommand command, string target, string arguments)
    {
        var lines = target.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.StartsWith('#'))   // "# comments" let a long workspace explain itself
            .ToList();

        if (lines.Count == 1)
        {
            ShellRun.Start(lines[0], arguments, command.WorkingDirectory);
            return $"Ran {command.Name}.";
        }

        var failures = new List<string>();

        foreach (var line in lines)
        {
            try
            {
                ShellRun.Start(line, workingDirectory: command.WorkingDirectory);
            }
            catch (Exception ex)
            {
                failures.Add(ex.Message);
            }

            // Starting a dozen programs in the same instant makes them fight for focus and
            // for the disk; a short stagger lets each window land in order.
            await Task.Delay(250).ConfigureAwait(false);
        }

        return failures.Count == 0
            ? $"Opened {command.Name}: {lines.Count} items."
            : $"{command.Name}: {lines.Count - failures.Count} of {lines.Count} opened. {failures[0]}";
    }

    private static string OpenPath(
        string path,
        FolderOpenMode folderMode,
        string? customManager,
        Action<string> notify,
        string name)
    {
        var expanded = Environment.ExpandEnvironmentVariables(path);

        if (Directory.Exists(expanded))
        {
            ExplorerHelper.OpenFolder(expanded, folderMode, customManager, notify);
            return $"Opened folder {expanded}.";
        }

        Process.Start(new ProcessStartInfo { FileName = expanded, UseShellExecute = true });
        return $"Opened {name}.";
    }

    private static async Task<string> RunPowerShellAsync(
        CustomCommand command, string script, string query, CancellationToken ct)
    {
        // Nova's scripts wait for what they started (a VPN connecting), so they get longer.
        var limit = command.MadeByNova ? NovaScriptTimeout : ScriptTimeout;

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = string.IsNullOrWhiteSpace(command.WorkingDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : Environment.ExpandEnvironmentVariables(command.WorkingDirectory),
        };

        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(script);
        if (command.MadeByNova) psi.Environment[CustomCommand.InputVariable] = query;

        // Output is gathered as it comes and the wait is on the process itself, not on the pipes:
        // an app the script starts (NordVPN, a browser) inherits them and can hold them open for
        // hours after the script is done.
        var output = new System.Text.StringBuilder();
        var errors = new System.Text.StringBuilder();
        var outDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is null) outDone.TrySetResult(); else lock (output) output.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is null) errDone.TrySetResult(); else lock (errors) errors.AppendLine(e.Data); };
        process.Exited += (_, _) => exited.TrySetResult();
        if (!process.Start()) return "Could not start PowerShell.";
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limit);

        try
        {
            await exited.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped or out of time: the script goes too, never left running in the background.
            TryKill(process);
            if (ct.IsCancellationRequested) throw;
            return $"{command.Name} timed out after {limit.TotalSeconds:N0}s.";
        }

        // The last lines are usually a moment behind the exit; don't wait on a pipe an app still holds.
        await Task.WhenAny(Task.WhenAll(outDone.Task, errDone.Task), Task.Delay(TimeSpan.FromSeconds(1))).ConfigureAwait(false);
        string stdout, stderr;
        lock (output) stdout = output.ToString().Trim();
        lock (errors) stderr = errors.ToString().Trim();

        if (process.ExitCode != 0)
        {
            var detail = stderr.Length > 0 ? stderr : stdout;
            return $"{command.Name} exited with {process.ExitCode}. {Shorten(detail)}".Trim();
        }

        return stdout.Length > 0 ? Shorten(stdout) : $"{command.Name} finished.";
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Already gone.
        }
    }

    /// <summary>The result line is read inside a narrow search bar, so keep it to one.</summary>
    private static string Shorten(string text, int max = 240)
    {
        var flattened = text.ReplaceLineEndings(" ").Trim();
        return flattened.Length <= max ? flattened : flattened[..(max - 1)] + "…";
    }

    public static string Substitute(string template, string query) =>
        string.IsNullOrEmpty(template)
            ? template
            : template.Replace(
                CustomCommand.QueryToken,
                // A web template needs the term escaped; anything else wants it literal.
                template.Contains("://", StringComparison.Ordinal) ? Uri.EscapeDataString(query) : query,
                StringComparison.OrdinalIgnoreCase);
}

using Beacon.Assistant;
using Beacon.Interop;

namespace Beacon.Drive;

/// <summary>
/// BETA. The Beacon Drive loop for one command: snapshot the window (UI Automation), ask the
/// brain for one action, check it (Sentinel-style), run it, snapshot again. At most
/// <see cref="MaxSteps"/> steps; cancelling the token (Stop button, Esc-Esc) halts between and
/// inside steps. Every action goes into Sentinel's activity log as "Beacon Drive".
/// </summary>
public sealed class DriveRunner(DriveBrain brain)
{
    public const int MaxSteps = 10;
    const string Actor = "Beacon Drive";

    /// <summary>Runs the command against <paramref name="window"/>. Returns the last thing to tell the user.</summary>
    public async Task<string> RunAsync(string command, IntPtr window,
        Action<string> log, Func<string, string, Task<bool>> confirm, CancellationToken ct)
    {
        if (brain.Label is null) return DriveBrain.SetupMessage;
        if (window == IntPtr.Zero || !NativeMethods.IsWindow(window))
            return "The window to drive is gone. Click into the app you want, then start Beacon Drive again.";

        var history = new List<string>();
        log($"Window: \"{ForegroundTracker.GetTitle(window)}\" · brain: {brain.Label}");

        for (var step = 1; step <= MaxSteps; step++)
        {
            ct.ThrowIfCancellationRequested();
            if (!NativeMethods.IsWindow(window)) return "The window closed.";

            log($"Step {step}: reading the window...");
            var snap = await Task.Run(() => UiaSnapshot.Take(window, ct), ct).ConfigureAwait(false);
            if (snap.Nodes.Count == 0)
                return "This window shows nothing UI Automation can read (some games and custom-drawn apps don't). Stopped.";

            DriveAction action;
            try { action = await brain.NextAsync(command, history, snap, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { return "The AI request failed: " + e.Message; }

            ct.ThrowIfCancellationRequested();
            if (action.Say.Length > 0) log($"Step {step}: {action.Say}");

            if (action.Kind == "done") return "Done. " + action.Say;
            if (action.Kind == "fail") return "Stopped: " + (action.Say.Length > 0 ? action.Say : "the AI couldn't do it here.");

            var what = action.Describe(snap);
            var why = DriveRisk.Check(action, snap, command);
            if (why is not null)
            {
                log($"Step {step}: waiting for you: {what} ({why})");
                var yes = await confirm(what, why).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                AuditLog.Shared.Add(new AuditEntry(DateTime.Now, Actor, action.Kind, what, Sentinel.Label(Risk.Destructive),
                    yes ? "Approved by you" : "Declined by you", why));
                if (!yes) return $"You said no to: {what}. Stopped.";
            }

            // Some apps don't return from Invoke until a dialog it opened is closed; don't hang on them.
            string outcome;
            try
            {
                outcome = await Task.Run(() => DriveActions.Execute(action, snap, window), ct)
                    .WaitAsync(TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                outcome = "Sent; the app is still busy with it (maybe a dialog opened).";
            }
            if (why is null)
                AuditLog.Shared.Add(new AuditEntry(DateTime.Now, Actor, action.Kind, what, Sentinel.Label(Risk.Local), "Ran", ""));
            log($"Step {step}: {what} → {outcome}");
            history.Add($"{step}. {what} → {outcome}");

            // Let the app react before the next snapshot.
            await Task.Delay(400, ct).ConfigureAwait(false);
        }

        return $"Stopped after {MaxSteps} steps (the beta's limit). Run it again to continue.";
    }
}

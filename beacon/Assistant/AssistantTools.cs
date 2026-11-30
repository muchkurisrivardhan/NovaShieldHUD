using System.Windows.Threading;
using Beacon.Core;
using Beacon.Nl;

namespace Beacon.Assistant;

/// <summary>
/// The assistant's hands: Beacon's own plain-English command parser and runner for anything
/// on the PC, and the inbox for email. Anything that can't be undone (shutting down, closing
/// apps...) is put to the user as an approval card first, whatever the model decided.
/// </summary>
public sealed class AssistantTools(
    NlParser parser, NlRunner runner, EmailInbox inbox, Dispatcher ui,
    Func<IntPtr> target, Func<string, Task<bool>> approve, Action<string> notify) : IAssistantTools
{
    public Task<string> DoAsync(string instruction, bool approved, CancellationToken ct) =>
        ui.InvokeAsync(() => RunInstructionAsync(instruction, approved)).Task.Unwrap();

    /// <summary>
    /// Also the fast path: a plain command the parser fully understands skips the model.
    /// <paramref name="approved"/>: the user already said yes (through Sentinel), so a
    /// destructive plan isn't asked about twice. Without it, destructive plans still ask here,
    /// as a second line of defence.
    /// </summary>
    public async Task<string> RunInstructionAsync(string instruction, bool approved = false)
    {
        var plan = parser.Parse(instruction);
        if (plan is null || plan.Kind != NlKind.Actions || plan.Steps.Count == 0)
            return $"Couldn't work out how to \"{instruction}\" on this PC. Beacon can open apps and sites, search, " +
                   "change volume and brightness, set timers, manage windows and open settings.";

        if (plan.IsDestructive && !approved && !await approve(plan.Summary))
            return $"The user said no, so I didn't {plan.Summary}.";

        var context = new ActionContext
        {
            TargetWindow = target(),
            Arguments = new Dictionary<string, string>(),
            Dismiss = () => { },
            Notify = notify,
        };
        var results = await runner.RunAsync(plan, context);
        return $"Did: {plan.Summary}. " + string.Join(" ", results.Where(r => !string.IsNullOrWhiteSpace(r)));
    }

    public Task<string> CheckInboxAsync(CancellationToken ct) => inbox.CheckAsync(ct);
    public Task<string> ReadEmailAsync(int number, CancellationToken ct) => inbox.ReadAsync(number, ct);
    public Task<string> OpenEmailAsync(int number, CancellationToken ct) => ui.InvokeAsync(() => inbox.OpenAsync(number)).Task.Unwrap();
    public Task<string> ReplyEmailAsync(int number, string text, CancellationToken ct) => ui.InvokeAsync(() => inbox.ReplyAsync(number, text)).Task.Unwrap();

    /// <summary>Set by Nova's window: where saved commands live, so Nova can make and run its own.</summary>
    public Settings? Settings { get; set; }

    /// <summary>
    /// Set by Nova's window: shows a script Nova wants to save, in full, and returns the user's
    /// answer. The string is why it will ask before every run (null when it won't). Without it,
    /// nothing is ever saved.
    /// </summary>
    public Func<CustomCommand, string?, CancellationToken, Task<bool>>? Review { get; set; }

    /// <summary>Raised on the UI thread after Nova saves a command, so an open Settings window can catch up.</summary>
    public static event Action? CommandsChanged;

    public string CommandCatalog() => Settings is { } s ? ScriptSmith.Catalog(s.CustomCommands) : "";

    public Task<string> FindAppAsync(string name, CancellationToken ct) => Task.Run(() => ScriptSmith.FindApp(name), ct);

    public async Task<string> MakeCommandAsync(string name, string description, string keywords, string kind, string body,
        string input, CancellationToken ct)
    {
        if (Settings is not { } settings || Review is not { } review) return "Making commands isn't available here.";
        var (command, error) = ScriptSmith.Make(name, description, keywords, kind, body, input, settings.CustomCommands);
        if (command is null) return "Not saved: " + error;

        var risky = command.Kind == CustomCommandKind.PowerShell ? ScriptSmith.Risky(command.Target) : null;
        // The card goes when the turn does (Stop, or the user says something new): that's a no.
        if (!await ui.InvokeAsync(() => review(command, risky, ct)).Task.Unwrap().ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            return $"The user didn't want \"{command.Name}\" saved, so it wasn't. Don't try to do this another way.";
        }
        ct.ThrowIfCancellationRequested();

        await ui.InvokeAsync(() =>
        {
            // A new list, swapped in whole: an agent reading the old one off the UI thread is never
            // caught mid-change, and an open Settings window sees the change (CommandsChanged).
            settings.CustomCommands = [.. settings.CustomCommands.Where(c => c.Id != command.Id), command];
            settings.Save();
            CommandsChanged?.Invoke();
        });
        return $"Saved \"{command.Name}\"" + (risky is null ? "." : $"; it will ask before each run because {risky}.") +
               (command.TakesQuery ? " Now run it with run_command and its input." : " Now run it with run_command.");
    }

    public async Task<string> RunCommandAsync(string name, string input, bool approved, CancellationToken ct)
    {
        if (Settings is not { } settings) return "Saved commands aren't available here.";
        var command = Find(settings, name);
        if (command is null)
            return $"There's no saved command called \"{name}\". Make one with make_command, or check the list in your instructions.";
        if (command.RequiresConfirmation && !approved && !await ui.InvokeAsync(() => approve($"run \"{command.Name}\"")).Task.Unwrap().ConfigureAwait(false))
            return $"The user said no, so I didn't run \"{command.Name}\".";
        if (command.TakesQuery && string.IsNullOrWhiteSpace(input))
            return $"Couldn't run \"{command.Name}\": it needs an input ({(command.Input.Length > 0 ? command.Input : "text")}).";

        var result = await ui.InvokeAsync(() => CustomCommandRunner.RunAsync(command, input.Trim(), target(),
            settings.FolderOpenModeValue, settings.CustomFileManager, notify, ct)).Task.Unwrap().ConfigureAwait(false);
        var with = input.Trim().Length > 0 ? $" with \"{input.Trim()}\"" : "";
        // A script that failed says so up front, so a plan stops (or asks) instead of carrying on.
        var failed = result.StartsWith(command.Name + " exited with", StringComparison.Ordinal) ||
                     result.StartsWith(command.Name + " timed out", StringComparison.Ordinal) ||
                     result.StartsWith(command.Name + " failed", StringComparison.Ordinal) ||
                     result.StartsWith("Could not start", StringComparison.Ordinal);
        return failed ? $"Couldn't do \"{command.Name}\"{with}: {result}" : $"Ran \"{command.Name}\"{with}: {result}";
    }

    /// <summary>A saved command by name: exact first, then the closest one containing it.</summary>
    public static CustomCommand? Find(Settings settings, string name) => Find(settings.CustomCommands, name);

    /// <summary>
    /// A saved command by name: exact first, then the only one containing it. Two or more partial
    /// matches find nothing, so a vague name never runs the wrong command.
    /// </summary>
    public static CustomCommand? Find(IReadOnlyList<CustomCommand> commands, string name)
    {
        name = name.Trim().Trim('"');
        var exact = commands.FirstOrDefault(c => c.ExposeToAi && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        if (exact is not null || name.Length < 4) return exact;
        var partial = commands.Where(c => c.ExposeToAi && c.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return partial.Count == 1 ? partial[0] : null;
    }

    /// <summary>Set by Nova's window: shows a video it found as a card (opened only if the user clicks Watch).</summary>
    public Action<VideoAnswer>? ShowVideo { get; set; }

    public async Task<string> LookUpAsync(string kind, string what, CancellationToken ct)
    {
        var answer = await LiveAnswers.AskAsync(kind, what, ct).ConfigureAwait(false);
        if (answer.Video is { } video && ShowVideo is { } show) _ = ui.BeginInvoke(() => show(video));
        return answer.Detail;
    }
}

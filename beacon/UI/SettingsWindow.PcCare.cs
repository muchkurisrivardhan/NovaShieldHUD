using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Beacon.Core;

namespace Beacon.UI;

/// <summary>
/// The PC Care page: a health score with one-click optimize, junk files by kind, memory boost
/// and power mode, startup apps, background apps, and a deep clean. Admin mode (one Windows
/// prompt) unlocks the strong boost, all-users startup apps and the deep clean for the session.
///
/// These are actions, done when pressed (not on Save), and every removal is shown first. Every
/// action runs through <see cref="Act"/>, so a failure becomes a message on the page, never a
/// closed Settings window; the risky Windows calls run in helper processes (see PcCareAdmin).
/// </summary>
public partial class SettingsWindow
{
    private List<PcCare.JunkFound> _junk = [];
    private readonly HashSet<string> _junkPicked = [];
    private List<PcCare.StartupApp> _startupApps = [];
    private List<PcCare.AppUse> _apps = [];
    private bool _pcScanned, _pcBusy, _appsAll, _startupShowOff, _deepWin = true, _deepRam = true, _deepDism, _adminHooked;
    private string _pcMessage = "", _junkMessage = "", _ramMessage = "", _startupMessage = "", _appsMessage = "", _deepMessage = "", _adminMessage = "";
    private string? _confirmClose;

    /// <summary>Opening the page: the first time, scan (it only reads).</summary>
    private void ShowPcCare()
    {
        if (!_adminHooked)
        {
            _adminHooked = true;
            Action changed = () => Dispatcher.BeginInvoke(BuildPcCare);
            PcCareAdmin.Changed += changed;
            Closed += (_, _) => PcCareAdmin.Changed -= changed;
        }
        if (!_pcScanned && !_pcBusy) Act(ScanPcAsync);
        BuildPcCare();
    }

    /// <summary>
    /// Runs a PC Care action so that nothing it does can close Settings: any failure is logged
    /// and shown on the page, and the page is redrawn either way.
    /// </summary>
    private async void Act(Func<Task> work)
    {
        try { await work(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _pcBusy = false;
            _pcMessage = "That didn't finish: " + e.Message;
        }
        try { BuildPcCare(); }
        catch (Exception e) when (e is not OutOfMemoryException) { _pcMessage = "Couldn't redraw: " + e.Message; }
    }

    /// <summary>The same guard for an action that is done at once.</summary>
    private void Act(Action work) => Act(() => { work(); return Task.CompletedTask; });

    private async Task ScanPcAsync()
    {
        _pcBusy = true;
        _pcMessage = "Scanning this PC…";
        BuildPcCare();
        try
        {
            _junk = await PcCare.ScanAsync();
            if (!_pcScanned)
                foreach (var j in _junk.Where(j => j.Spot.OnByDefault)) _junkPicked.Add(j.Spot.Key);
            _startupApps = await PcCare.StartupAsync();
            _apps = await PcCare.AppsAsync(!_appsAll);
            _pcScanned = true;
            _pcMessage = $"Scanned at {DateTime.Now:t}.";
        }
        finally { _pcBusy = false; }
    }

    private void BuildPcCare()
    {
        if (PcCareBody is null) return;
        PcCareBody.Children.Clear();
        PcCareBody.Children.Add(PcHero());
        PcCareBody.Children.Add(Section("JUNK FILES", "Pick what to clean. Files an app has open are skipped, never forced.", _pcScanned ? Gb(_junk.Sum(j => j.Bytes)) + " FOUND" : ""));
        PcCareBody.Children.Add(JunkCard());
        PcCareBody.Children.Add(Section("MEMORY & SPEED", "Free memory now, and choose how fast Windows may run the CPU.", ""));
        PcCareBody.Children.Add(SpeedCard());
        PcCareBody.Children.Add(Section("STARTUP APPS", "Apps that start when you sign in. Fewer means a faster start; changes apply at your next sign-in.",
            _pcScanned ? $"{_startupApps.Count(a => a.Enabled)} OF {_startupApps.Count} ON" : ""));
        PcCareBody.Children.Add(StartupCard());
        PcCareBody.Children.Add(Section(_appsAll ? "ALL APPS BY MEMORY" : "BACKGROUND APPS",
            (_appsAll ? "Every app you're running" : "Apps running without a window (tray icons and helpers)") + ", by memory. Save your work before closing one.",
            _pcScanned ? Gb(_apps.Sum(a => a.RamMb) * 1024L * 1024) + " IN USE" : ""));
        PcCareBody.Children.Add(AppsCard());
        PcCareBody.Children.Add(Section("DEEP CLEAN", "Jobs only an administrator can do. Uses admin mode: Windows asks once.", "ADMIN"));
        PcCareBody.Children.Add(DeepCard());
    }

    // ------------------------------------------------------------------ hero

    private int HealthScore()
    {
        var mem = PcCare.ReadMemory();
        var (free, total) = PcCare.SystemDrive();
        double s = 100;
        s -= Math.Max(0, mem.LoadPercent - 60) * 0.8;                               // memory under pressure
        var freePct = total > 0 ? free / total * 100 : 100;
        if (freePct < 20) s -= (20 - freePct) * 1.5;                                // disk nearly full
        s -= Math.Min(20, PickedJunk() / 1073741824d * 5);                          // junk waiting
        s -= Math.Min(15, Math.Max(0, _startupApps.Count(a => a.Enabled) - 6) * 2); // slow sign-in
        return (int)Math.Clamp(Math.Round(s), 0, 100);
    }

    private long PickedJunk() => _junk.Where(j => _junkPicked.Contains(j.Spot.Key)).Sum(j => j.Bytes);

    private FrameworkElement PcHero()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var score = _pcScanned ? HealthScore() : -1;
        var (word, key) = score switch { < 0 => ("SCANNING", "TextTertiary"), >= 85 => ("GREAT", "Success"), >= 65 => ("GOOD", "Accent"), _ => ("NEEDS CARE", "Danger") };
        var left = new StackPanel { Margin = new Thickness(0, 0, 30, 0), VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Mono("HEALTH", 10.5, "TextTertiary"));
        var number = new StackPanel { Orientation = Orientation.Horizontal };
        var big = Head(score < 0 ? "--" : score.ToString(), 56);
        big.SetResourceReference(TextBlock.ForegroundProperty, key);
        number.Children.Add(big);
        var of = Mono("/100", 13, "TextTertiary");
        of.VerticalAlignment = VerticalAlignment.Bottom;
        of.Margin = new Thickness(4, 0, 0, 12);
        number.Children.Add(of);
        left.Children.Add(number);
        var badge = Badge(word, key);
        badge.Margin = new Thickness(0);
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        left.Children.Add(badge);
        grid.Children.Add(left);

        var mem = PcCare.ReadMemory();
        var (free, total) = PcCare.SystemDrive();
        var mode = PcCare.PowerMode();
        var stats = new UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Center };
        stats.Children.Add(Stat("MEMORY", $"{mem.LoadPercent}% IN USE", $"{mem.InUseMb / 1024d:N1} of {mem.TotalMb / 1024d:N1} GB", mem.LoadPercent >= 85));
        stats.Children.Add(Stat("DISK " + (System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'), $"{free:N0} GB FREE", $"of {total:N0} GB", total > 0 && free / total < 0.15));
        stats.Children.Add(Stat("JUNK FOUND", _pcScanned ? Gb(_junk.Sum(j => j.Bytes)) : "…", _pcScanned ? $"{_junk.Sum(j => j.Files):N0} files" : "scanning", false));
        stats.Children.Add(Stat("STARTUP APPS", _pcScanned ? $"{_startupApps.Count(a => a.Enabled)} ON" : "…", _pcScanned ? $"of {_startupApps.Count}" : "", _startupApps.Count(a => a.Enabled) > 10));
        stats.Children.Add(Stat(_appsAll ? "ALL APPS" : "BACKGROUND", _pcScanned ? Gb(_apps.Sum(a => a.RamMb) * 1024L * 1024) : "…", _pcScanned ? $"{_apps.Count} apps" : "", false));
        stats.Children.Add(Stat("POWER MODE", mode is { } m ? PcCare.PowerModes.FirstOrDefault(p => p.Id == m).Name ?? "CUSTOM" : "BY PLAN", "", false));
        Grid.SetColumn(stats, 1);
        grid.Children.Add(stats);

        var actions = new StackPanel { Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MinWidth = 210 };
        var optimize = GlyphBtn("\uE945", PcCare.Boosting ? "WORKING…" : "ONE-CLICK OPTIMIZE", () => Act(OptimizeAsync), primary: true);
        optimize.IsEnabled = _pcScanned && !_pcBusy && !PcCare.Boosting;
        optimize.HorizontalAlignment = HorizontalAlignment.Stretch;
        actions.Children.Add(optimize);
        var rescan = GlyphBtn("\uE72C", "SCAN AGAIN", () => Act(ScanPcAsync));
        rescan.IsEnabled = !_pcBusy;
        rescan.HorizontalAlignment = HorizontalAlignment.Stretch;
        actions.Children.Add(rescan);
        var note = Txt(_pcMessage, 11.5, "TextTertiary");
        note.MaxWidth = 230;
        actions.Children.Add(note);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        var stack = new StackPanel();
        stack.Children.Add(grid);
        stack.Children.Add(Divider());
        stack.Children.Add(AdminRow());
        return Card(stack);
    }

    /// <summary>Admin mode: off by default; one Windows prompt turns it on for this session.</summary>
    private FrameworkElement AdminRow()
    {
        var on = PcCareAdmin.IsOn;
        var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel();
        var head = new WrapPanel();
        head.Children.Add(Head("ADMIN MODE", 14));
        head.Children.Add(Badge(on ? "ON FOR THIS SESSION" : "OFF", on ? "Success" : "TextTertiary"));
        text.Children.Add(head);
        var about = Txt(_adminMessage.Length > 0 ? _adminMessage
            : on ? "Strong boost, all-users startup apps and deep clean need no more prompts. Ends when Beacon closes."
                 : "Windows asks once, then PC Care can empty the standby cache (strong boost), switch all-users startup apps and deep clean, without asking again.",
            12, _adminMessage.Length > 0 ? "TextSecondary" : "TextTertiary");
        about.Margin = new Thickness(0, 3, 16, 0);
        text.Children.Add(about);
        row.Children.Add(text);
        var button = on
            ? GlyphBtn("\uE711", "TURN OFF", () => { PcCareAdmin.Stop(); _adminMessage = "Admin mode is off."; })
            : GlyphBtn("\uE7EF", "TURN ON ADMIN MODE", () => Act(TurnOnAdminAsync), primary: true);
        button.IsEnabled = !_pcBusy;
        button.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(button, 1);
        row.Children.Add(button);
        return row;
    }

    /// <summary>Turns admin mode on (one Windows prompt). False if it didn't happen.</summary>
    private async Task<bool> EnsureAdminAsync()
    {
        if (PcCareAdmin.IsOn) return true;
        _adminMessage = "Waiting for the Windows administrator prompt…";
        BuildPcCare();
        var error = await PcCareAdmin.StartAsync();
        _adminMessage = error ?? "";
        return error is null;
    }

    private async Task TurnOnAdminAsync()
    {
        if (await EnsureAdminAsync() && _pcScanned) _startupApps = await PcCare.StartupAsync();
    }

    private FrameworkElement Stat(string label, string value, string sub, bool warn)
    {
        var s = new StackPanel { Margin = new Thickness(0, 6, 18, 6) };
        s.Children.Add(Mono(label, 10.5, "TextTertiary"));
        var v = Head(value, 17);
        if (warn) v.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        v.Margin = new Thickness(0, 2, 0, 0);
        s.Children.Add(v);
        if (sub.Length > 0) s.Children.Add(Txt(sub, 11.5, "TextSecondary"));
        return s;
    }

    private async Task OptimizeAsync()
    {
        _pcBusy = true;
        _pcMessage = "Optimizing…";
        BuildPcCare();
        string result;
        try
        {
            var cleaned = await PcCare.CleanAsync(_junkPicked.ToList());
            var ram = await PcCare.BoostAsync() ?? 0;
            result = $"Freed {Gb(cleaned.Freed)} of junk and {ram / 1024d:N1} GB of memory." + (cleaned.Skipped > 0 ? $" {cleaned.Skipped:N0} files in use were left." : "");
            _junkMessage = "";
        }
        finally { _pcBusy = false; }
        await ScanPcAsync();
        _pcMessage = result;   // the rescan would replace it with "Scanned at…"
    }

    // ------------------------------------------------------------------ junk

    private FrameworkElement JunkCard()
    {
        var body = new StackPanel();
        if (!_pcScanned)
        {
            body.Children.Add(Mono(_pcBusy ? "SCANNING…" : "NOT SCANNED YET", 11, "TextTertiary"));
            return Card(body);
        }
        for (var i = 0; i < _junk.Count; i++)
        {
            if (i > 0) body.Children.Add(Divider());
            var j = _junk[i];
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { Margin = new Thickness(0, 4, 16, 4) };
            var name = new WrapPanel();
            name.Children.Add(Head(j.Spot.Name.ToUpperInvariant(), 14));
            if (j.Spot.Key == PcCare.RecycleKey) name.Children.Add(Badge("CAN'T UNDO", "Danger"));
            text.Children.Add(name);
            var about = Txt(j.Spot.About, 12, "TextSecondary");
            about.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(about);
            row.Children.Add(text);
            var size = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            var gb = Mono(Gb(j.Bytes), 13, j.Bytes > 0 ? "TextPrimary" : "TextTertiary");
            gb.HorizontalAlignment = HorizontalAlignment.Right;
            size.Children.Add(gb);
            var files = Mono($"{j.Files:N0} {(j.Spot.Key == PcCare.RecycleKey ? "ITEMS" : "FILES")}", 10, "TextTertiary");
            files.HorizontalAlignment = HorizontalAlignment.Right;
            size.Children.Add(files);
            Grid.SetColumn(size, 1);
            row.Children.Add(size);
            var key = j.Spot.Key;
            var pick = Switch(_junkPicked.Contains(key), on => Act(() => { if (on) _junkPicked.Add(key); else _junkPicked.Remove(key); }));
            pick.IsEnabled = !_pcBusy;
            Grid.SetColumn(pick, 2);
            row.Children.Add(pick);
            body.Children.Add(row);
        }
        body.Children.Add(Divider());
        var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
        var total = Mono($"SELECTED  {Gb(PickedJunk())}", 12, "Accent");
        total.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(total);
        var clean = GlyphBtn("\uE74D", _pcBusy ? "WORKING…" : "CLEAN SELECTED", () => Act(CleanJunkAsync), primary: true);
        clean.IsEnabled = !_pcBusy && _junkPicked.Count > 0;
        DockPanel.SetDock(clean, Dock.Right);
        foot.Children.Add(clean);
        body.Children.Add(foot);
        if (_junkMessage.Length > 0) body.Children.Add(Txt(_junkMessage, 12, "Success"));
        return Card(body);
    }

    private async Task CleanJunkAsync()
    {
        _pcBusy = true;
        _junkMessage = "Cleaning…";
        BuildPcCare();
        string result;
        try
        {
            var r = await PcCare.CleanAsync(_junkPicked.ToList());
            result = $"Freed {Gb(r.Freed)} ({r.Removed:N0} files)." + (r.Skipped > 0 ? $" {r.Skipped:N0} files were in use and were left." : "");
        }
        finally { _pcBusy = false; }
        await ScanPcAsync();
        _junkMessage = result;
    }

    // ------------------------------------------------------------------ memory & speed

    private FrameworkElement SpeedCard()
    {
        var body = new StackPanel();
        var mem = PcCare.ReadMemory();

        var head = new DockPanel { LastChildFill = false };
        head.Children.Add(Head("MEMORY", 14));
        var boosting = PcCare.Boosting;
        var boost = GlyphBtn("\uE945", boosting ? "BOOSTING…" : PcCareAdmin.IsOn ? "STRONG BOOST" : "BOOST RAM", () => Act(BoostRamAsync), primary: true);
        boost.IsEnabled = !_pcBusy && !boosting;
        DockPanel.SetDock(boost, Dock.Right);
        head.Children.Add(boost);
        body.Children.Add(head);

        var meter = new UniformGrid { Rows = 2, Columns = 40, Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
        var filled = (int)Math.Round(mem.LoadPercent / 100.0 * 40);
        for (var i = 0; i < 80; i++)
        {
            var dot = new Border { Width = 7, Height = 7, Margin = new Thickness(1.5) };
            dot.SetResourceReference(Border.BackgroundProperty, i % 40 < filled ? (mem.LoadPercent >= 85 ? "Danger" : "Accent") : "FieldBorder");
            meter.Children.Add(dot);
        }
        body.Children.Add(meter);
        body.Children.Add(Mono($"{mem.InUseMb / 1024d:N1} GB IN USE   ·   {mem.AvailableMb / 1024d:N1} GB FREE   ·   {mem.TotalMb / 1024d:N1} GB TOTAL   ·   {mem.LoadPercent}%", 11, "TextSecondary"));
        var why = Txt(PcCareAdmin.IsOn
            ? "Strong boost hands back memory apps haven't touched lately and empties Windows' standby cache. Apps take back what they need as they go."
            : "Boost hands back memory that background apps haven't touched lately (never the app you're in), so a big app or game can start faster. Turn on admin mode above for the strong boost.", 12, "TextTertiary");
        why.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(why);
        if (_ramMessage.Length > 0) body.Children.Add(Txt(_ramMessage, 12, "Success"));

        body.Children.Add(Divider());
        body.Children.Add(Head("POWER MODE", 14));
        var current = PcCare.PowerMode();
        if (current is null)
        {
            body.Children.Add(Txt("This PC has no power mode slider: Windows sets speed by power plan instead.", 12, "TextSecondary"));
        }
        else
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) };
            foreach (var (name, id, _) in PcCare.PowerModes)
            {
                var chip = new Button { Content = name, Style = (Style)FindResource("ChipButton"), Tag = id == current ? "on" : null, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0) };
                chip.IsEnabled = !_pcBusy;
                chip.Click += (_, _) => Act(async () =>
                {
                    _pcBusy = true;
                    _ramMessage = "Setting the power mode…";
                    BuildPcCare();
                    try { _ramMessage = await PcCare.SetPowerModeAsync(id) ? $"Power mode set to {name.ToLowerInvariant()}." : "Windows didn't accept that power mode on this PC."; }
                    finally { _pcBusy = false; }
                });
                chips.Children.Add(chip);
            }
            body.Children.Add(chips);
            var about = PcCare.PowerModes.FirstOrDefault(p => p.Id == current).About ?? "";
            body.Children.Add(Txt(about + " The same as Settings > System > Power.", 12, "TextTertiary"));
        }
        return Card(body);
    }

    private async Task BoostRamAsync()
    {
        _ramMessage = "Boosting…";
        BuildPcCare();
        var mb = await PcCare.BoostAsync();
        _ramMessage = mb switch
        {
            null => "A boost is already running.",
            > 0 => $"Freed {mb / 1024d:N1} GB of memory.",
            _ => "Memory was already in good shape.",
        };
    }

    // ------------------------------------------------------------------ startup apps

    private FrameworkElement StartupCard()
    {
        var body = new StackPanel();
        if (!_pcScanned) { body.Children.Add(Mono(_pcBusy ? "SCANNING…" : "NOT SCANNED YET", 11, "TextTertiary")); return Card(body); }
        if (_startupApps.Count == 0) body.Children.Add(Txt("Nothing starts with Windows. Nice.", 12.5, "TextSecondary"));
        var admin = PcCareAdmin.IsOn;
        var off = _startupApps.Count(a => !a.Enabled);
        var shown = _startupShowOff ? _startupApps : _startupApps.Where(a => a.Enabled).ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            if (i > 0) body.Children.Add(Divider());
            var app = shown[i];
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { Margin = new Thickness(0, 2, 16, 2) };
            var name = new WrapPanel();
            name.Children.Add(Head(app.Name, 14));
            name.Children.Add(Badge(app.Scope, app.Scope == "YOU" ? "TextSecondary" : "TextTertiary"));
            text.Children.Add(name);
            var cmd = Mono(app.Command, 10.5, "TextTertiary");
            cmd.TextTrimming = TextTrimming.CharacterEllipsis;
            cmd.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(cmd);
            row.Children.Add(text);

            var isBeacon = string.Equals(app.Name, "Beacon", StringComparison.OrdinalIgnoreCase);
            var allUsers = app.Scope == "ALL USERS";
            FrameworkElement right;
            if (isBeacon)
                right = Mono("SET ON GENERAL", 10.5, "TextTertiary");
            else if (app.CanChange)
                right = Switch(app.Enabled, on => Act(() => ToggleStartup(app, on)));
            else if (allUsers && admin)
                right = Switch(app.Enabled, on => Act(() => ToggleStartupAdminAsync(app, on)));
            else
                right = Mono((app.Enabled ? "ON" : "OFF") + "  ·  NEEDS ADMIN MODE", 10.5, app.Enabled ? "TextSecondary" : "TextTertiary");
            right.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(right, 1);
            row.Children.Add(right);
            body.Children.Add(row);
        }
        body.Children.Add(Divider());
        var foot = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        if (off > 0)
            foot.Children.Add(Btn(_startupShowOff ? "HIDE THE ONES TURNED OFF" : $"SHOW {off} TURNED OFF", () => Act(() => { _startupShowOff = !_startupShowOff; })));
        foot.Children.Add(GlyphBtn("\uE7EF", "OPEN TASK MANAGER", () => Act(() =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskmgr.exe", "/0 /startup") { UseShellExecute = true }))));
        body.Children.Add(foot);
        body.Children.Add(Txt(_startupMessage.Length > 0 ? _startupMessage
            : admin ? "Admin mode is on: all-users apps can be switched too." : "All-users apps need admin mode (above) or Task Manager.",
            12, _startupMessage.Length > 0 ? "Success" : "TextTertiary"));
        return Card(body);
    }

    private void ToggleStartup(PcCare.StartupApp app, bool on)
    {
        try
        {
            PcCare.SetStartup(app, on);
            Replace(app, app with { Enabled = on });
            _startupMessage = $"{app.Name} will {(on ? "" : "not ")}start at your next sign-in.";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { _startupMessage = "Couldn't change it: " + e.Message; }
    }

    private async Task ToggleStartupAdminAsync(PcCare.StartupApp app, bool on)
    {
        var reply = await PcCareAdmin.SendAsync("startup", TimeSpan.FromSeconds(15), new()
        {
            ["approved"] = app.Approved, ["name"] = app.StoreKey ?? app.Name, ["enable"] = on ? "1" : "0",
        });
        if (reply.Ok)
        {
            Replace(app, app with { Enabled = on });
            _startupMessage = $"{app.Name} will {(on ? "" : "not ")}start at the next sign-in, for everyone.";
        }
        else _startupMessage = "Couldn't change it: " + reply.Message;
    }

    private void Replace(PcCare.StartupApp old, PcCare.StartupApp now)
    {
        var i = _startupApps.IndexOf(old);
        if (i >= 0) _startupApps[i] = now;
    }

    // ------------------------------------------------------------------ background apps

    private FrameworkElement AppsCard()
    {
        var body = new StackPanel();
        var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (all, label) in new[] { (false, "BACKGROUND ONLY"), (true, "ALL APPS") })
        {
            var chip = new Button { Content = label, Style = (Style)FindResource("ChipButton"), Tag = _appsAll == all ? "on" : null, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
            chip.Click += (_, _) => Act(async () => { _appsAll = all; _confirmClose = null; _apps = await PcCare.AppsAsync(!_appsAll); });
            top.Children.Add(chip);
        }
        body.Children.Add(top);
        if (!_pcScanned) { body.Children.Add(Mono(_pcBusy ? "SCANNING…" : "NOT SCANNED YET", 11, "TextTertiary")); return Card(body); }

        var shown = _apps.Take(12).ToList();
        if (shown.Count == 0) body.Children.Add(Txt("Nothing running in the background. Nice.", 12.5, "TextSecondary"));
        for (var i = 0; i < shown.Count; i++)
        {
            if (i > 0) body.Children.Add(Divider());
            var app = shown[i];
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { Margin = new Thickness(0, 2, 16, 2) };
            var name = new WrapPanel();
            name.Children.Add(Head(app.Name, 14));
            if (app.Count > 1) { var n = Mono($"  ×{app.Count}", 11, "TextTertiary"); n.VerticalAlignment = VerticalAlignment.Center; name.Children.Add(n); }
            text.Children.Add(name);
            var path = Mono(app.Path, 10.5, "TextTertiary");
            path.TextTrimming = TextTrimming.CharacterEllipsis;
            path.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(path);
            row.Children.Add(text);
            var use = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var ram = Mono($"{app.RamMb:N0} MB", 13, app.RamMb >= 500 ? "Accent" : "TextPrimary");
            ram.HorizontalAlignment = HorizontalAlignment.Right;
            use.Children.Add(ram);
            var cpu = Mono($"CPU {app.CpuSeconds:N0} S", 10, "TextTertiary");
            cpu.HorizontalAlignment = HorizontalAlignment.Right;
            use.Children.Add(cpu);
            Grid.SetColumn(use, 1);
            row.Children.Add(use);
            // Two clicks: the first asks, the second closes.
            var sure = _confirmClose == app.Name;
            var close = Btn(sure ? "SURE? CLOSE" : "CLOSE", () => Act(() =>
            {
                if (!sure) { _confirmClose = app.Name; return; }
                var ended = PcCare.Close(app.Name);
                _confirmClose = null;
                _appsMessage = ended > 0 ? $"Closed {app.Name} (about {app.RamMb:N0} MB)." : $"{app.Name} couldn't be closed (it may need admin).";
                _apps.Remove(app);
            }), primary: sure);
            close.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(close, 2);
            row.Children.Add(close);
            body.Children.Add(row);
        }
        if (_apps.Count > shown.Count)
        {
            body.Children.Add(Divider());
            body.Children.Add(Txt($"+ {_apps.Count - shown.Count} smaller apps.", 12, "TextTertiary"));
        }
        if (_appsMessage.Length > 0) { body.Children.Add(Divider()); body.Children.Add(Txt(_appsMessage, 12, "Success")); }
        return Card(body);
    }

    // ------------------------------------------------------------------ deep clean

    private FrameworkElement DeepCard()
    {
        var body = new StackPanel();
        body.Children.Add(DeepOption("WINDOWS CACHES", "Windows' own temp folder (files older than a day), old Windows Update downloads, system error reports.", _deepWin, on => _deepWin = on));
        body.Children.Add(Divider());
        body.Children.Add(DeepOption("RAM STANDBY CACHE", "Empties the memory Windows keeps as a cache, the strongest memory boost.", _deepRam, on => _deepRam = on));
        body.Children.Add(Divider());
        body.Children.Add(DeepOption("OLD COMPONENT FILES", "DISM's cleanup of superseded Windows files. Slow: 5–15 minutes.", _deepDism, on => _deepDism = on));
        body.Children.Add(Divider());
        var foot = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var run = GlyphBtn("\uE7EF", _pcBusy ? "WORKING…" : "RUN DEEP CLEAN", () => Act(DeepCleanAsync), primary: true);
        run.IsEnabled = !_pcBusy && (_deepWin || _deepRam || _deepDism);
        foot.Children.Add(run);
        body.Children.Add(foot);
        body.Children.Add(Txt(_deepMessage.Length > 0 ? _deepMessage
            : PcCareAdmin.IsOn ? "Admin mode is on: runs straight away." : "Turns on admin mode first: Windows asks once; nothing runs if you say no.",
            12, _deepMessage.Length > 0 ? "TextSecondary" : "TextTertiary"));
        return Card(body);
    }

    private FrameworkElement DeepOption(string name, string about, bool on, Action<bool> set)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Margin = new Thickness(0, 2, 16, 2) };
        text.Children.Add(Head(name, 14));
        var a = Txt(about, 12, "TextSecondary");
        a.Margin = new Thickness(0, 3, 0, 0);
        text.Children.Add(a);
        row.Children.Add(text);
        var sw = Switch(on, v => Act(() => set(v)));
        sw.IsEnabled = !_pcBusy;
        Grid.SetColumn(sw, 1);
        row.Children.Add(sw);
        return row;
    }

    private async Task DeepCleanAsync()
    {
        if (!await EnsureAdminAsync()) { _deepMessage = _adminMessage; return; }
        _pcBusy = true;
        var said = new List<string>();
        long bytes = 0, mb = 0;
        try
        {
            if (_deepWin)
            {
                _deepMessage = "Cleaning Windows caches…"; BuildPcCare();
                var r = await PcCareAdmin.SendAsync("caches", TimeSpan.FromMinutes(6));
                said.Add(r.Message); bytes += r.Bytes;
            }
            if (_deepRam)
            {
                _deepMessage = "Emptying the standby cache…"; BuildPcCare();
                var r = await PcCareAdmin.SendAsync("purge", TimeSpan.FromSeconds(30));
                said.Add(r.Message); mb += r.Mb;
            }
            if (_deepDism)
            {
                _deepMessage = "Cleaning old component files (DISM, 5–15 minutes)…"; BuildPcCare();
                var r = await PcCareAdmin.SendAsync("dism", TimeSpan.FromMinutes(45));
                said.Add(r.Message); bytes += r.Bytes;
            }
        }
        finally { _pcBusy = false; }
        _deepMessage = string.Join(" ", said) + $" Freed {Gb(bytes)} on the disk" + (mb > 0 ? $" and {mb / 1024d:N1} GB of memory." : ".");
    }

    // ------------------------------------------------------------------ blocks

    /// <summary>The HUD on/off switch, standing alone at the end of a row.</summary>
    private CheckBox Switch(bool on, Action<bool> changed)
    {
        var box = new CheckBox { Style = (Style)FindResource("HudSwitch"), IsChecked = on, Content = "", VerticalAlignment = VerticalAlignment.Center };
        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    private Button GlyphBtn(string glyph, string text, Action click, bool primary = false)
    {
        var b = Btn(text, click, primary);
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var g = new TextBlock { Text = glyph, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) };
        g.SetResourceReference(TextBlock.FontFamilyProperty, "GlyphFont");
        content.Children.Add(g);
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        b.Content = content;
        return b;
    }

    private static string Gb(long bytes) => bytes >= 1073741824 ? $"{bytes / 1073741824d:N1} GB" : $"{bytes / 1048576d:N0} MB";
}

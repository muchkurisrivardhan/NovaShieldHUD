using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Beacon.Assistant;
using Beacon.LocalAi;

namespace Beacon.UI;

/// <summary>
/// The Brain page: which AI answers Nova. A hero card shows what answers now (with Kai), how
/// hard it thinks and a real test; three tabs pick a model, manage the free models on this PC,
/// and connect the accounts behind the rest.
///
/// Only routes Beacon really has are offered: the Claude, ChatGPT and Muse subscriptions
/// (through their own apps), OpenRouter, a Claude API key, and the local models. Everything is
/// drawn with the window's style resources, so it follows the launcher style live.
/// </summary>
public partial class SettingsWindow
{
    /// <summary>One brain Nova can use: a model, the route to it, and what to say about it.</summary>
    private sealed record BrainOption(
        string Kind, string Model, string Name, string Maker, string Tagline,
        string Speed, string Cost, int Rank = 0, string Badge = "", bool TopPick = false);

    /// <summary>
    /// The Top 10, through OpenRouter: the best-known models from each maker, ours to order.
    /// Each is checked against OpenRouter's live list; one that's gone isn't offered.
    /// </summary>
    private static readonly (string Id, string Name, string Maker, string Tagline, string Speed)[] TopTen =
    [
        ("anthropic/claude-sonnet-5.5", "Claude Sonnet 5.5", "Anthropic", "All-round cloud pick for clear writing, coding and reliable tool use.", "FAST"),
        ("openai/gpt-6.2-sol", "GPT-6.2 Sol", "OpenAI", "Fast, crisp reasoning and well-structured answers.", "FAST"),
        ("google/gemini-3.1-pro-preview", "Gemini 3.1 Pro", "Google", "Long documents, research synthesis and multimodal reasoning.", "BALANCED"),
        ("anthropic/claude-opus-5.5", "Claude Opus 5.5", "Anthropic", "The deepest reasoning for architecture and careful editing.", "DEEP"),
        ("x-ai/grok-4.7", "Grok 4.7", "xAI", "Direct answers, technical troubleshooting and fast logic.", "FAST"),
        ("deepseek/deepseek-v4-pro", "DeepSeek V4 Pro", "DeepSeek", "Accurate coding and maths at a low token cost.", "BALANCED"),
        ("google/gemini-3.8-flash", "Gemini 3.8 Flash", "Google", "Near-instant everyday replies and quick summaries.", "VERY FAST"),
        ("moonshotai/kimi-k3", "Kimi K3", "Moonshot", "Reading large files and long-context questions.", "BALANCED"),
        ("qwen/qwen4-max", "Qwen4 Max", "Alibaba", "Many languages, structured data and coding.", "BALANCED"),
        ("mistralai/mistral-large-4-0", "Mistral Large 4", "Mistral", "A clean European flagship for business text and code.", "BALANCED"),
    ];

    private static readonly (string Key, string Label, string Note)[] Efforts =
    [
        ("low", "QUICK", "Fastest replies; right for simple questions and commands."),
        ("medium", "BALANCED", "A good mix of speed and careful thinking."),
        ("high", "DEEP", "Thinks longer for harder problems; a little slower."),
        ("max", "MAX", "The most careful answers; the slowest, and uses the most of your plan."),
    ];

    // What's chosen (saved on Save) and what the accounts can do right now.
    private BrainOption _brainChoice = new("local", "", "", "", "", "", "");
    private string _brainEffort = "low";
    private List<CloudBrains.Choice> _openRouterModels = [];
    private readonly Dictionary<CliBrains.Cli, (bool Ready, string Status)> _cliState = new()
    {
        [CliBrains.Cli.ClaudeCode] = (false, "Checking…"),
        [CliBrains.Cli.Codex] = (false, "Checking…"),
    };
    private (bool Ready, string Status) _museState = (false, "Checking…");
    private string _openRouterMessage = "", _apiKeyMessage = "";

    // Pick-a-model filters. Opens on what's ready, like most people want.
    private string _brainFilter = "ready", _brainSpeed = "all";
    private TextBox? _brainSearch;
    private StackPanel? _brainList;
    private TextBlock? _brainShowing;
    private readonly List<(Button Chip, string Key)> _brainFilterChips = [];
    private readonly List<(Button Chip, string Key)> _brainSpeedChips = [];

    // Tabs.
    private readonly List<(TextBlock Label, TextBlock Count, Rectangle Bar, TextBlock Glyph)> _brainTabParts = [];
    private int _brainTab;

    private PasswordBox? _apiKeyBox;
    private CancellationTokenSource? _openRouterCts, _brainTestCts;

    // ------------------------------------------------------------------ setup

    private void InitBrainPage()
    {
        PromptRingGoBrain.Click += (_, _) => ShowPage(PageBrain);
        BrainTest.Click += async (_, _) => await TestBrainAsync();
        BrainSwitch.Click += (_, _) =>
        {
            ShowBrainTab(0);
            _brainFilter = "ready";
            RenderModelList();
            BrainTabs.BringIntoView();
        };

        for (var i = 0; i < Efforts.Length; i++)
        {
            var (key, label, _) = Efforts[i];
            var chip = new Button { Content = label, Style = (Style)FindResource("ChipButton"), Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(14, 5, 14, 5) };
            chip.Click += (_, _) => { _brainEffort = key; ShowEffort(); };
            BrainEffortBar.Children.Add(chip);
        }

        string[] tabs = ["PICK A MODEL", "ON THIS PC", "ACCOUNTS & KEYS"];
        string[] glyphs = ["", "", ""];
        for (var i = 0; i < tabs.Length; i++)
        {
            var index = i;
            var glyph = new TextBlock { Text = glyphs[i], FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "GlyphFont");
            var label = Head(tabs[i], 14);
            var count = Mono("", 11, "TextTertiary");
            count.Margin = new Thickness(9, 2, 0, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 11) };
            row.Children.Add(glyph);
            row.Children.Add(label);
            row.Children.Add(count);
            var bar = new Rectangle { Height = 2, VerticalAlignment = VerticalAlignment.Bottom };
            var tab = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 30, 0) };
            tab.Children.Add(row);
            tab.Children.Add(bar);
            tab.MouseLeftButtonUp += (_, _) => ShowBrainTab(index);
            BrainTabs.Children.Add(tab);
            _brainTabParts.Add((label, count, bar, glyph));
        }

        BuildModelsTab();
        Closed += (_, _) => { _openRouterCts?.Cancel(); _brainTestCts?.Cancel(); _localDownloadCts?.Cancel(); };
    }

    private void LoadBrainPage()
    {
        _brainEffort = CloudBrains.EffortLevels.Contains(_settings.BrainEffort) ? _settings.BrainEffort : "low";
        BrainAvatar.FollowSettings(_settings);
        _brainChoice = CurrentBrain();
        ShowEffort();
        ShowBrainTab(0);
        RefreshBrain();
        _ = LoadOpenRouterModelsAsync();
        _ = CheckCliAsync(CliBrains.Cli.ClaudeCode);
        _ = CheckCliAsync(CliBrains.Cli.Codex);
        _ = CheckMuseAsync();
    }

    private void SaveBrainPage()
    {
        var c = _brainChoice;
        _settings.Brain = c.Kind;
        if (c.Kind == "claude") _settings.BrainClaudeModel = c.Model;
        if (c.Kind == "claudecode") _settings.BrainClaudeCodeModel = c.Model;
        if (c.Kind == "muse") _settings.BrainMuseModel = c.Model;
        if (c.Kind == "openrouter") _settings.BrainOpenRouterModel = c.Model;
        if (c.Kind == "local" && c.Model.Length > 0) _settings.LocalModel = c.Model;
        _settings.BrainEffort = _brainEffort;
    }

    /// <summary>Everything that shows state, after any change.</summary>
    private void RefreshBrain()
    {
        UpdateBrainHero();
        UpdateBrainTabCounts();
        RenderModelList();
        BuildLocalTab();
        BuildAccountsTab();
    }

    // ------------------------------------------------------------------ the catalogue

    /// <summary>Every option, grouped in the order the list shows them.</summary>
    private List<BrainOption> AllBrainOptions()
    {
        var list = new List<BrainOption>
        {
            new("claudecode", "opus", "Claude Opus", "Anthropic", "The most capable Claude, for writing, research and coding.", "DEEP", "YOUR PLAN"),
            new("claudecode", "sonnet", "Claude Sonnet", "Anthropic", "Fast everyday writing, research and coding.", "FAST", "YOUR PLAN", Badge: "TOP PICK", TopPick: true),
            new("claudecode", "haiku", "Claude Haiku", "Anthropic", "Instant replies and quick edits on your Claude plan.", "VERY FAST", "YOUR PLAN"),
            new("codex", "", "ChatGPT", "OpenAI", "Your ChatGPT plan's model, through OpenAI's Codex app.", "BALANCED", "YOUR PLAN"),
            new("muse", "muse-spark-1.3", "Muse Spark 1.3", "Meta", "The fast all-rounder for daily questions.", "FAST", "YOUR PLAN"),
            new("muse", "muse-ember-1.0", "Muse Ember 1.0", "Meta", "The lightest, to make your Muse allowance last.", "VERY FAST", "YOUR PLAN"),
            new("muse", "muse-wonder-1.0", "Muse Wonder 1.0", "Meta", "The most capable Muse, for deeper multi-step reasoning.", "DEEP", "YOUR PLAN"),
        };

        foreach (var m in LocalModels.All)
        {
            var light = m.Id.Contains("1.5b", StringComparison.OrdinalIgnoreCase);
            list.Add(new("local", m.Id, CleanName(m.Label), "On this PC",
                light ? "Light offline tasks on low-memory PCs; too small for Nova's tools." : "Private offline assistant: real conversations, tool use and strong prompts.",
                light ? "VERY FAST" : "BALANCED", "FREE", Badge: light ? "LIGHT" : "RECOMMENDED", TopPick: !light));
        }

        var live = _openRouterModels.Select(m => m.Id).ToHashSet();
        for (var i = 0; i < TopTen.Length; i++)
        {
            var t = TopTen[i];
            if (live.Count > 0 && !live.Contains(t.Id)) continue;   // gone from OpenRouter
            list.Add(new("openrouter", t.Id, t.Name, t.Maker, t.Tagline, t.Speed, "PAY PER USE", Rank: i + 1,
                Badge: i < 2 ? "TOP PICK" : "", TopPick: i < 2));
        }
        var topIds = TopTen.Select(t => t.Id).ToHashSet();
        foreach (var m in _openRouterModels.Where(m => !topIds.Contains(m.Id)))
        {
            var free = m.Note.Contains("free, no cost", StringComparison.Ordinal);
            list.Add(new("openrouter", m.Id, CleanName(m.Label), Maker(m.Id),
                free ? "A free model on OpenRouter: costs nothing to use." : "Paid per use from your OpenRouter balance.",
                SpeedOf(m.Id), free ? "FREE" : "PAY PER USE", Badge: free ? "FREE" : ""));
        }

        foreach (var m in CloudBrains.ClaudeModels)
        {
            var speed = m.Id.Contains("haiku") ? "VERY FAST" : m.Id.Contains("opus") ? "DEEP" : "BALANCED";
            var price = m.Note.Contains(':') ? m.Note[(m.Note.IndexOf(':') + 1)..].Trim().TrimEnd('.') : m.Note;
            list.Add(new("claude", m.Id, m.Label, "Anthropic", m.Note.Split(':')[0] + ".", speed, price.ToUpperInvariant()));
        }
        return list;
    }

    private static string CleanName(string label) => Regex.Replace(label, @"\s*\((recommended|light|your [^)]*)\)\s*$", "", RegexOptions.IgnoreCase).Trim();

    private static string Maker(string id)
    {
        var maker = id.Split('/')[0].Replace('-', ' ');
        return maker.Length == 0 ? "OpenRouter" : char.ToUpperInvariant(maker[0]) + maker[1..];
    }

    private static string SpeedOf(string id)
    {
        static bool Has(string s, params string[] words) => words.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (Has(id, "flash", "mini", "haiku", "lite", "nano", "small", "air", "turbo", "fast")) return "FAST";
        if (Has(id, "opus", "-pro", "max", "large", "ultra", "reasoner", "r1", "o3", "o4")) return "DEEP";
        return "BALANCED";
    }

    /// <summary>What the saved settings say answers now.</summary>
    private BrainOption CurrentBrain()
    {
        var kind = _settings.Brain;
        var model = kind switch
        {
            "claude" => _settings.BrainClaudeModel,
            "claudecode" => _settings.BrainClaudeCodeModel,
            "muse" => _settings.BrainMuseModel,
            "openrouter" => _settings.BrainOpenRouterModel,
            "codex" => "",
            _ => LocalModels.ForAssistant(_settings.LocalModel)?.Id ?? _settings.LocalModel,
        };
        if (kind is not ("claude" or "claudecode" or "muse" or "openrouter" or "codex")) kind = "local";
        return AllBrainOptions().FirstOrDefault(o => o.Kind == kind && (o.Model == model || kind == "codex"))
               ?? new BrainOption(kind, model, model == "openrouter/free" ? "OpenRouter free router" : model, kind == "openrouter" ? "OpenRouter" : "",
                   kind == "openrouter" ? "Picks a free model for each question." : "", "BALANCED", kind == "openrouter" ? "FREE" : "");
    }

    private bool IsChosen(BrainOption o) => o.Kind == _brainChoice.Kind && (o.Model == _brainChoice.Model || o.Kind == "codex");

    private bool IsSaved(BrainOption o) { var saved = CurrentBrain(); return o.Kind == saved.Kind && (o.Model == saved.Model || o.Kind == "codex"); }

    /// <summary>Whether the route to this model is set up right now.</summary>
    private bool Ready(BrainOption o) => o.Kind switch
    {
        "claudecode" => _cliState[CliBrains.Cli.ClaudeCode].Ready,
        "codex" => _cliState[CliBrains.Cli.Codex].Ready,
        "muse" => _museState.Ready,
        "claude" => _settings.ApiKey is { Length: > 0 },
        "openrouter" => _settings.OpenRouterKey is { Length: > 0 },
        "local" => LocalModels.IsDownloaded(LocalModels.Find(o.Model)),
        _ => false,
    };

    private static string Route(BrainOption o, bool ready) => (o.Kind, ready) switch
    {
        ("claudecode", true) => "VIA YOUR CLAUDE SUBSCRIPTION",
        ("claudecode", false) => "SIGN IN TO CLAUDE CODE FIRST",
        ("codex", true) => "VIA YOUR CHATGPT PLAN",
        ("codex", false) => "SIGN IN TO CODEX FIRST",
        ("muse", true) => "VIA YOUR MUSE SUBSCRIPTION",
        ("muse", false) => "SIGN IN TO MUSE CODE FIRST",
        ("openrouter", true) => "VIA OPENROUTER",
        ("openrouter", false) => "CONNECT OPENROUTER FIRST",
        ("claude", true) => "VIA YOUR API KEY",
        ("claude", false) => "ADD AN API KEY FIRST",
        ("local", true) => "ON THIS PC · OFFLINE",
        _ => "DOWNLOAD IT FIRST",
    };

    private void SelectBrain(BrainOption o)
    {
        _brainChoice = o;
        BrainTestResult.Visibility = Visibility.Collapsed;
        RefreshBrain();
    }

    // ------------------------------------------------------------------ hero

    private void UpdateBrainHero()
    {
        var o = _brainChoice;
        var ready = Ready(o);
        var saved = IsSaved(o);
        BrainCurrent.Text = o.Name.Length > 0 ? o.Name : "No brain yet";
        BrainVia.Text = "·  " + Route(o, ready);
        BrainMeta.Text = string.Join("  ·  ", new[] { o.Maker, o.Speed, o.Cost }.Where(s => s.Length > 0)).ToUpperInvariant();
        BrainNote.Text = o.Tagline + (ready ? "" : "  Not set up yet: see " + (o.Kind == "local" ? "On this PC." : "Accounts & keys."));

        BrainLiveLabel.Text = saved ? "ANSWERING NOW" : "SELECTED  ·  ANSWERS AFTER YOU SAVE";
        var key = !ready ? "TextTertiary" : saved ? "Success" : "Accent";
        BrainLiveLabel.SetResourceReference(TextBlock.ForegroundProperty, key);
        BrainLiveDot.SetResourceReference(Shape.FillProperty, key);
    }

    private void ShowEffort()
    {
        for (var i = 0; i < Efforts.Length; i++)
            ((Button)BrainEffortBar.Children[i]).Tag = Efforts[i].Key == _brainEffort ? "on" : null;
        var note = Efforts.First(e => e.Key == _brainEffort).Note;
        BrainEffortNote.Text = _brainChoice.Kind == "local" ? note + " (The model on this PC has one speed.)" : note;
    }

    /// <summary>Asks the selected brain a tiny question, for real, and says how it went.</summary>
    private async Task TestBrainAsync()
    {
        _brainTestCts?.Cancel();
        var cts = _brainTestCts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var o = _brainChoice;
        BrainTestResult.Visibility = Visibility.Visible;
        BrainTestResult.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        BrainTestResult.Text = $"Asking {o.Name}…";
        BrainTest.IsEnabled = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        IReadOnlyList<(string Role, string Content)> ask =
            [("system", "Reply with {\"say\": \"ok\", \"tool\": null, \"args\": {}}"), ("user", "test")];
        try
        {
            string reply;
            switch (o.Kind)
            {
                case "local":
                    var model = LocalModels.Find(o.Model);
                    BrainTestResult.Text = LocalModels.IsDownloaded(model)
                        ? $"Ready: {CleanName(model.Label)} is on this PC ({model.SizeLabel}) and runs offline."
                        : "Not downloaded yet: get it on the On this PC tab.";
                    Tint(LocalModels.IsDownloaded(model));
                    return;
                case "claude":
                    if (_settings.ApiKey is not { Length: > 0 } key) { Fail("Add your Claude API key on Accounts & keys first."); return; }
                    reply = await CloudBrains.ClaudeAsync(key, o.Model, "low", ask, cts.Token);
                    break;
                case "openrouter":
                    if (_settings.OpenRouterKey is not { Length: > 0 } orKey) { Fail("Connect OpenRouter on Accounts & keys first."); return; }
                    reply = await CloudBrains.OpenRouterAsync(orKey, o.Model, "low", ask, cts.Token);
                    break;
                case "claudecode":
                    reply = await CliBrains.ChatAsync(CliBrains.Cli.ClaudeCode, o.Model, "low", ask, cts.Token);
                    break;
                case "codex":
                    reply = await CliBrains.ChatAsync(CliBrains.Cli.Codex, null, "low", ask, cts.Token);
                    break;
                case "muse":
                    reply = await MuseBrain.ChatAsync(o.Model, "low", ask, cts.Token);
                    break;
                default:
                    Fail("Nothing to test.");
                    return;
            }
            var ok = reply.Contains("ok", StringComparison.OrdinalIgnoreCase);
            BrainTestResult.Text = ok
                ? $"Works: {o.Name} answered in {clock.Elapsed.TotalSeconds:N1} s."
                : $"{o.Name} answered in {clock.Elapsed.TotalSeconds:N1} s, but oddly: {Trim(reply)}";
            Tint(ok);
        }
        catch (OperationCanceledException) when (!IsLoaded || cts.IsCancellationRequested)
        {
            Fail("No answer within 90 seconds.");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Fail("Didn't work: " + Trim(e.Message));
        }
        finally
        {
            BrainTest.IsEnabled = true;
        }

        void Fail(string text) { BrainTestResult.Text = text; Tint(false); }
        void Tint(bool good) => BrainTestResult.SetResourceReference(TextBlock.ForegroundProperty, good ? "Success" : "Danger");
        static string Trim(string s) => s.Length > 160 ? s[..160] + "…" : s;
    }

    // ------------------------------------------------------------------ tabs

    private void ShowBrainTab(int index)
    {
        _brainTab = index;
        BrainModelsTab.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        BrainLocalTab.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        BrainAccountsTab.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < _brainTabParts.Count; i++)
        {
            var (label, _, bar, glyph) = _brainTabParts[i];
            var on = i == index;
            label.SetResourceReference(TextBlock.ForegroundProperty, on ? "TextPrimary" : "TextSecondary");
            glyph.SetResourceReference(TextBlock.ForegroundProperty, on ? "Accent" : "TextTertiary");
            if (on) bar.SetResourceReference(Shape.FillProperty, "Accent");
            else bar.Fill = Brushes.Transparent;
        }
    }

    private void UpdateBrainTabCounts()
    {
        if (_brainTabParts.Count < 3) return;
        var all = AllBrainOptions();
        _brainTabParts[0].Count.Text = $"{all.Count(Ready)} READY";
        _brainTabParts[1].Count.Text = $"{LocalModels.All.Count(LocalModels.IsDownloaded)} DOWNLOADED";
        _brainTabParts[2].Count.Text = $"{ConnectedCount()} CONNECTED";
        foreach (var (chip, key) in _brainFilterChips)
            chip.Content = key switch
            {
                "ready" => $"READY TO USE  {all.Count(Ready)}",
                "all" => $"ALL MODELS  {all.Count}",
                "top" => "TOP PICKS",
                _ => "FREE & PRIVATE",
            };
    }

    private int ConnectedCount() =>
        (_cliState[CliBrains.Cli.ClaudeCode].Ready ? 1 : 0) + (_cliState[CliBrains.Cli.Codex].Ready ? 1 : 0) + (_museState.Ready ? 1 : 0)
        + (_settings.OpenRouterKey is { Length: > 0 } ? 1 : 0) + (_settings.ApiKey is { Length: > 0 } ? 1 : 0);

    // ------------------------------------------------------------------ pick a model

    /// <summary>The filter bar (built once, so the search box keeps its focus) and the list under it.</summary>
    private void BuildModelsTab()
    {
        var segments = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var key in new[] { "ready", "top", "free", "all" })
        {
            var chip = new Button { Style = (Style)FindResource("ChipButton"), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 6) };
            chip.Click += (_, _) => { _brainFilter = key; RenderModelList(); };
            _brainFilterChips.Add((chip, key));
            segments.Children.Add(chip);
        }
        BrainModelsTab.Children.Add(segments);

        // Search, with a glyph and a placeholder.
        _brainSearch = new TextBox { Padding = new Thickness(34, 8, 10, 8), FontSize = 13 };
        _brainSearch.TextChanged += (_, _) => RenderModelList();
        var glyph = new TextBlock { Text = "", FontSize = 13, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "GlyphFont");
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiary");
        var hint = Txt("Search models or makers…", 13, "TextTertiary");
        hint.Margin = new Thickness(36, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        _brainSearch.TextChanged += (_, _) => hint.Visibility = _brainSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var search = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        search.Children.Add(_brainSearch);
        search.Children.Add(glyph);
        search.Children.Add(hint);
        BrainModelsTab.Children.Add(search);

        var speeds = new DockPanel { Margin = new Thickness(0, 0, 0, 16), LastChildFill = false };
        var show = Mono("SHOW ME", 10.5, "TextTertiary");
        show.VerticalAlignment = VerticalAlignment.Center;
        show.Margin = new Thickness(0, 0, 10, 0);
        speeds.Children.Add(show);
        foreach (var (key, label) in new[] { ("all", "ALL SPEEDS & PRICES"), ("free", "FREE ($0)"), ("fast", "FASTEST"), ("smart", "SMARTEST") })
        {
            var chip = new Button { Content = label, Style = (Style)FindResource("ChipButton"), Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(12, 4, 12, 4) };
            chip.Click += (_, _) => { _brainSpeed = key; RenderModelList(); };
            _brainSpeedChips.Add((chip, key));
            speeds.Children.Add(chip);
        }
        _brainShowing = Mono("", 11, "TextTertiary");
        _brainShowing.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_brainShowing, Dock.Right);
        speeds.Children.Add(_brainShowing);
        BrainModelsTab.Children.Add(speeds);

        _brainList = new StackPanel();
        BrainModelsTab.Children.Add(_brainList);
    }

    private void RenderModelList()
    {
        if (_brainList is null) return;
        foreach (var (chip, key) in _brainFilterChips) chip.Tag = key == _brainFilter ? "on" : null;
        foreach (var (chip, key) in _brainSpeedChips) chip.Tag = key == _brainSpeed ? "on" : null;

        var query = _brainSearch?.Text.Trim() ?? "";
        bool Pass(BrainOption o) =>
            _brainFilter switch
            {
                "ready" => Ready(o),
                "top" => o.TopPick || o.Rank is >= 1 and <= 3,
                "free" => o.Cost == "FREE",
                _ => true,
            }
            && _brainSpeed switch
            {
                "free" => o.Cost == "FREE",
                "fast" => o.Speed is "FAST" or "VERY FAST",
                "smart" => o.Speed == "DEEP" || o.TopPick,
                _ => true,
            }
            && (query.Length == 0 || $"{o.Name} {o.Maker} {o.Kind} {o.Tagline}".Contains(query, StringComparison.OrdinalIgnoreCase));

        var shown = AllBrainOptions().Where(Pass).ToList();
        _brainList.Children.Clear();

        // OpenRouter has hundreds: the Top 10 and a dozen more, unless searching (then 40).
        var moreCap = query.Length > 0 ? 40 : 22;
        var groups = new (string Title, string Caption, Func<BrainOption, bool> Is)[]
        {
            ("YOUR AI SUBSCRIPTIONS", "Included in plans you already pay for. Nothing extra to pay.", o => o.Kind is "claudecode" or "codex" or "muse"),
            ("ON THIS PC  ·  FREE & PRIVATE", "Runs offline on your computer: nothing you type leaves this PC.", o => o.Kind == "local"),
            ("TOP CLOUD AI  ·  OPENROUTER", "Claude, GPT, Gemini and free models through one OpenRouter connection.", o => o.Kind == "openrouter"),
            ("CLAUDE BY API KEY", "Billed per use to your own Anthropic account.", o => o.Kind == "claude"),
        };
        var count = 0;
        foreach (var (title, caption, isIn) in groups)
        {
            var rows = shown.Where(isIn).ToList();
            if (rows.Count == 0) continue;
            var hidden = rows.Count > moreCap ? rows.Count - moreCap : 0;
            if (hidden > 0) rows = rows.Take(moreCap).ToList();
            count += rows.Count;

            _brainList.Children.Add(Section(title, caption, $"{rows.Count + hidden} OPTIONS"));
            var body = new StackPanel();
            for (var i = 0; i < rows.Count; i++)
            {
                if (i > 0) body.Children.Add(Divider());
                body.Children.Add(ModelRow(rows[i]));
            }
            if (hidden > 0)
            {
                body.Children.Add(Divider());
                var more = Txt($"+ {hidden} more from OpenRouter: search to find one.", 12, "TextTertiary");
                more.Margin = new Thickness(8, 2, 0, 2);
                body.Children.Add(more);
            }
            _brainList.Children.Add(Card(body));
        }

        if (count == 0)
        {
            var empty = new StackPanel();
            empty.Children.Add(Head(_brainFilter == "ready" ? "NOTHING SET UP YET" : "NO MODELS MATCH", 15));
            var tip = Txt(_brainFilter == "ready"
                ? "Download a free model on the On this PC tab, or sign in on Accounts & keys. Then pick it here."
                : "Try All models, another speed, or clear the search.", 12.5, "TextSecondary");
            tip.Margin = new Thickness(0, 4, 0, 0);
            empty.Children.Add(tip);
            _brainList.Children.Add(Card(empty));
        }
        if (_brainShowing is not null) _brainShowing.Text = $"SHOWING {count} MODELS";
    }

    /// <summary>One model: name and badges, what it's for, maker · speed · cost · route, and its action.</summary>
    private UIElement ModelRow(BrainOption o)
    {
        var ready = Ready(o);
        var active = IsChosen(o);

        var grid = new Grid { Background = Brushes.Transparent, Margin = new Thickness(-10, 0, -10, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bar = new Rectangle { Margin = new Thickness(0, 8, 0, 8) };
        if (active) bar.SetResourceReference(Shape.FillProperty, "Accent");
        grid.Children.Add(bar);

        var text = new StackPanel { Margin = new Thickness(12, 8, 16, 8) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        if (o.Rank > 0)
        {
            var rank = Mono($"#{o.Rank}", 11, "TextTertiary");
            rank.Margin = new Thickness(0, 2, 8, 0);
            line.Children.Add(rank);
        }
        line.Children.Add(Head(o.Name, 15));
        if (o.Badge.Length > 0) line.Children.Add(Badge(o.Badge, o.Badge == "FREE" ? "Success" : "Accent"));
        text.Children.Add(line);
        var tagline = Txt(o.Tagline, 12.5, "TextSecondary");
        tagline.Margin = new Thickness(0, 3, 0, 4);
        text.Children.Add(tagline);
        var meta = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 10.5 };
        meta.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        meta.Inlines.Add(Run(string.Join("  ·  ", new[] { o.Maker, o.Speed, o.Cost }.Where(s => s.Length > 0)).ToUpperInvariant() + "  ·  ", "TextTertiary"));
        meta.Inlines.Add(Run((ready ? "● " : "○ ") + Route(o, ready), ready ? "Success" : "TextSecondary"));
        text.Children.Add(meta);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        FrameworkElement action;
        if (active)
        {
            var on = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            var check = new TextBlock { Text = "", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            check.SetResourceReference(TextBlock.FontFamilyProperty, "GlyphFont");
            check.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            on.Children.Add(check);
            on.Children.Add(Mono("ACTIVE", 12, "Accent"));
            action = on;
        }
        else if (ready)
            action = Btn("USE MODEL", () => SelectBrain(o));
        else
            action = Btn(o.Kind == "local" ? "GET IT" : "SET UP", () => ShowBrainTab(o.Kind == "local" ? 1 : 2));
        action.VerticalAlignment = VerticalAlignment.Center;
        action.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(action, 2);
        grid.Children.Add(action);

        grid.MouseEnter += (_, _) => grid.SetResourceReference(Panel.BackgroundProperty, "FieldBg");
        grid.MouseLeave += (_, _) => grid.Background = Brushes.Transparent;
        if (ready && !active) grid.MouseLeftButtonUp += (_, e) => { if (e.ClickCount == 2) SelectBrain(o); };
        return grid;
    }

    // ------------------------------------------------------------------ accounts & keys

    private void BuildAccountsTab()
    {
        BrainAccountsTab.Children.Clear();

        BrainAccountsTab.Children.Add(Section("YOUR AI SUBSCRIPTIONS", "Sign in on the company's own page, inside its own app. NovaShield never sees your password.", ""));
        var subs = new StackPanel();
        (string, string) signedIn = ("CONNECTED", "NOT SIGNED IN");
        var claude = _cliState[CliBrains.Cli.ClaudeCode];
        subs.Children.Add(AccountRow("Anthropic", "CLAUDE SUBSCRIPTION", "through the Claude Code app", claude, signedIn,
            "Nova talks through Claude Code on this PC, signed in with your own Claude account. Use counts against your plan's monthly Agent SDK credit, not your normal chat limits.",
            SubscriptionButtons(claude, () => SignInCli(CliBrains.Cli.ClaudeCode), () => _ = CheckCliAsync(CliBrains.Cli.ClaudeCode),
                "GET CLAUDE CODE", () => OpenUrl("https://code.claude.com/docs/en/setup"))));
        subs.Children.Add(Divider());
        var codex = _cliState[CliBrains.Cli.Codex];
        subs.Children.Add(AccountRow("OpenAI", "CHATGPT PLAN", "through the Codex app", codex, signedIn,
            "Nova talks through OpenAI's Codex app on this PC, signed in with your own ChatGPT account. Uses your plan's Codex limits.",
            SubscriptionButtons(codex, () => SignInCli(CliBrains.Cli.Codex), () => _ = CheckCliAsync(CliBrains.Cli.Codex),
                "GET CODEX", () => OpenUrl("https://developers.openai.com/codex/cli"))));
        subs.Children.Add(Divider());
        subs.Children.Add(AccountRow("Meta", "MUSE SUBSCRIPTION", "through the Muse Code app", _museState, signedIn,
            "Nova talks through Meta's Muse Code app on this PC, signed in with your own Meta account. On the $5 Everyday plan, expect roughly 10–50 prompts every 5 hours.",
            SubscriptionButtons(_museState, () => SignInMuse(), () => _ = CheckMuseAsync(), "GET MUSE CODE", () => OpenUrl(MuseBrain.InstallUrl))));
        BrainAccountsTab.Children.Add(Card(subs));

        BrainAccountsTab.Children.Add(Section("PAY-AS-YOU-GO", "No monthly plan: pay only for what you use, or use the free models.", ""));
        var payg = new StackPanel();

        var orConnected = _settings.OpenRouterKey is { Length: > 0 };
        payg.Children.Add(AccountRow("OpenRouter", "ONE ACCOUNT, MANY MODELS", "connect once with OAuth",
            (orConnected, _openRouterMessage.Length > 0 ? _openRouterMessage : orConnected ? "Connected. Free models cost nothing; others are paid from your OpenRouter balance." : "Not connected."),
            ("CONNECTED", "NOT CONNECTED"),
            "One click: your browser opens OpenRouter, you sign in and press Authorize, and Nova is connected. Unlocks the Top 10 and the free cloud models.",
            orConnected
                ? new (string, Action)[] { ("DISCONNECT", () => DisconnectOpenRouter()) }
                : new (string, Action)[] { ("CONNECT", () => _ = ConnectOpenRouterAsync()) }));
        payg.Children.Add(Divider());

        // Claude by API key: the key box is kept across redraws so typing isn't lost.
        var hasKey = _settings.ApiKey is { Length: > 0 };
        var keyRow = AccountRow("Anthropic", "CLAUDE API KEY", "billed per use",
            (hasKey, _apiKeyMessage.Length > 0 ? _apiKeyMessage : hasKey ? "A key is saved, encrypted for your Windows account." : "No key yet."),
            ("KEY SAVED", "NO KEY"),
            "Your own Anthropic API key, billed per use (Claude Haiku 5.5 from $0.10 per million tokens). Get one at platform.claude.com. The same key powers the ? mode on the Plain English page.");
        _apiKeyBox ??= new PasswordBox { Width = 320, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (_apiKeyBox.Parent is Panel old) old.Children.Remove(_apiKeyBox);
        var keyLine = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        keyLine.Children.Add(_apiKeyBox);
        keyLine.Children.Add(Btn("SAVE KEY", SaveApiKey, primary: true));
        if (hasKey)
        {
            keyLine.Children.Add(Btn("TEST", () => _ = TestApiKeyAsync()));
            keyLine.Children.Add(Btn("REMOVE", RemoveApiKey));
        }
        ((StackPanel)keyRow).Children.Add(keyLine);
        var masked = Txt("Masked as you type and never shown again; stored encrypted, never in a URL or a log.", 11.5, "TextTertiary");
        masked.Margin = new Thickness(0, 6, 0, 0);
        ((StackPanel)keyRow).Children.Add(masked);
        payg.Children.Add(keyRow);
        BrainAccountsTab.Children.Add(Card(payg));
    }

    /// <summary>A company / product heading, its status, what it is, and its buttons.</summary>
    private FrameworkElement AccountRow(string company, string product, string how, (bool Ready, string Status) state, (string On, string Off) words,
        string about, params (string Label, Action Click)[] buttons)
    {
        var row = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        var head = new WrapPanel();
        var co = Mono(company.ToUpperInvariant() + "  /  ", 11, "TextTertiary");
        co.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(co);
        head.Children.Add(Head(product, 15));
        var status = StatusChip(state, Missing(state.Status) ? (words.On, "NOT INSTALLED") : words);
        status.Margin = new Thickness(12, 0, 0, 0);
        head.Children.Add(status);
        row.Children.Add(head);
        var sub = Mono(how.ToUpperInvariant(), 10.5, "TextTertiary");
        sub.Margin = new Thickness(0, 2, 0, 6);
        row.Children.Add(sub);
        row.Children.Add(Txt(about, 12.5, "TextSecondary"));
        var line = Txt(state.Status, 12, state.Ready ? "Success" : "TextSecondary");
        line.Margin = new Thickness(0, 6, 0, 0);
        row.Children.Add(line);
        if (buttons.Length > 0)
        {
            var bar = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            for (var i = 0; i < buttons.Length; i++) bar.Children.Add(Btn(buttons[i].Label, buttons[i].Click, primary: i == 0 && !state.Ready));
            row.Children.Add(bar);
        }
        return row;
    }

    /// <summary>Whether a status says the app behind a subscription isn't installed.</summary>
    private static bool Missing(string status) =>
        status.Contains("isn't installed", StringComparison.OrdinalIgnoreCase) || status.Contains("not installed", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The buttons for a subscription row, most useful first: connected rows lead with Check,
    /// a missing app with Get, otherwise Sign in.
    /// </summary>
    private static (string Label, Action Click)[] SubscriptionButtons((bool Ready, string Status) state, Action signIn, Action check, string get, Action getIt)
    {
        if (state.Ready) return [("CHECK", check), ("SIGN IN AGAIN", signIn)];
        if (Missing(state.Status)) return [(get, getIt), ("CHECK", check)];
        return [("SIGN IN", signIn), ("CHECK", check), (get, getIt)];
    }

    private FrameworkElement StatusChip((bool Ready, string Status) state, (string On, string Off) words)
    {
        var checking = state.Status.StartsWith("Checking", StringComparison.Ordinal);
        var key = state.Ready ? "Success" : "TextTertiary";
        var chip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        dot.SetResourceReference(Shape.FillProperty, key);
        chip.Children.Add(dot);
        chip.Children.Add(Mono(checking ? "CHECKING…" : state.Ready ? words.On : words.Off, 10.5, key));
        return chip;
    }

    private static void OpenUrl(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    private void SignInCli(CliBrains.Cli cli)
    {
        var name = cli == CliBrains.Cli.ClaudeCode ? "Claude Code" : "Codex";
        _cliState[cli] = (_cliState[cli].Ready, CliBrains.StartSignIn(cli)
            ? "A window opened: follow it, and press Authorize on the page your browser shows. Then press Check."
            : name + " isn't installed yet: press Get, install it, then Sign in.");
        BuildAccountsTab();
    }

    private async Task CheckCliAsync(CliBrains.Cli cli)
    {
        _cliState[cli] = (_cliState[cli].Ready, "Checking…");
        BuildAccountsTab();
        try { _cliState[cli] = await CliBrains.StatusAsync(cli, CancellationToken.None); }
        catch (Exception e) when (e is not OutOfMemoryException) { _cliState[cli] = (false, "Couldn't check: " + e.Message); }
        RefreshBrain();
    }

    private void SignInMuse()
    {
        _museState = (_museState.Ready, MuseBrain.StartSignIn()
            ? "A window opened: it shows Meta's link and a short code. Open the link, approve it, then press Check."
            : "Muse Code isn't installed yet: press Get, install it, then Sign in.");
        BuildAccountsTab();
    }

    private async Task CheckMuseAsync()
    {
        _museState = (_museState.Ready, "Checking…");
        BuildAccountsTab();
        try { _museState = await MuseBrain.StatusAsync(CancellationToken.None); }
        catch (Exception e) when (e is not OutOfMemoryException) { _museState = (false, "Couldn't check: " + e.Message); }
        RefreshBrain();
    }

    private async Task ConnectOpenRouterAsync()
    {
        _openRouterCts?.Cancel();
        var cts = _openRouterCts = new CancellationTokenSource();
        _openRouterMessage = "Waiting for you to press Authorize in the browser…";
        BuildAccountsTab();
        try
        {
            var key = await CloudBrains.ConnectOpenRouterAsync(cts.Token);
            _settings.SetOpenRouterKey(key);
            _settings.Save();
            _openRouterMessage = "";
            await LoadOpenRouterModelsAsync();
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException or HttpRequestException
                                       or InvalidDataException or System.Net.HttpListenerException or System.Net.Sockets.SocketException)
        {
            _openRouterMessage = e.Message;
        }
        RefreshBrain();
    }

    private void DisconnectOpenRouter()
    {
        _settings.SetOpenRouterKey(null);
        _settings.Save();
        _openRouterMessage = "Disconnected. To revoke the key too, delete it at openrouter.ai/settings/keys.";
        RefreshBrain();
    }

    private void SaveApiKey()
    {
        if (_apiKeyBox is not { Password.Length: > 0 } box) { _apiKeyMessage = "Paste a key first."; BuildAccountsTab(); return; }
        _settings.SetApiKey(box.Password);
        _settings.Save();
        box.Clear();
        _apiKeyMessage = "Saved, encrypted for your Windows account.";
        RefreshBrain();
    }

    private void RemoveApiKey()
    {
        _settings.SetApiKey(null);
        _settings.Save();
        _apiKeyMessage = "Key removed from this PC.";
        RefreshBrain();
    }

    private async Task TestApiKeyAsync()
    {
        if (_settings.ApiKey is not { Length: > 0 } key) return;
        _apiKeyMessage = "Testing…";
        BuildAccountsTab();
        try
        {
            var reply = await CloudBrains.ClaudeAsync(key, "claude-haiku-5-5", "low",
                [("system", "Reply with {\"say\": \"ok\", \"tool\": null, \"args\": {}}"), ("user", "test")], CancellationToken.None);
            _apiKeyMessage = reply.Contains("ok", StringComparison.OrdinalIgnoreCase) ? "Works: Claude answered." : "Claude answered, oddly: " + reply;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _apiKeyMessage = "Didn't work: " + e.Message;
        }
        BuildAccountsTab();
    }

    private async Task LoadOpenRouterModelsAsync()
    {
        try { _openRouterModels = await CloudBrains.OpenRouterModelsAsync(CancellationToken.None); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return; }
        if (_brainChoice.Kind == "openrouter" && AllBrainOptions().FirstOrDefault(o => o.Kind == "openrouter" && o.Model == _brainChoice.Model) is { } named)
            _brainChoice = named;   // now with its real name and note
        RefreshBrain();
    }

    // ------------------------------------------------------------------ building blocks (style-following)

    private TextBlock Txt(string text, double size = 12.5, string brush = "TextPrimary", string? font = null, FontWeight? weight = null, bool wrap = true)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        if (font is not null) t.SetResourceReference(TextBlock.FontFamilyProperty, font);
        if (weight is { } w) t.FontWeight = w;
        return t;
    }

    private TextBlock Head(string text, double size = 15) => Txt(text, size, "TextPrimary", "HeadFont", FontWeights.SemiBold, wrap: false);

    private TextBlock Mono(string text, double size = 10.5, string brush = "TextTertiary") => Txt(text, size, brush, "MonoFont", wrap: false);

    private static Run Run(string text, string brush)
    {
        var run = new Run(text);
        run.SetResourceReference(TextElement.ForegroundProperty, brush);
        return run;
    }

    private Border Badge(string text, string brush)
    {
        var badge = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        badge.SetResourceReference(Border.BorderBrushProperty, brush);
        badge.Child = Mono(text, 9.5, brush);
        return badge;
    }

    private Button Btn(string text, Action click, bool primary = false)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource(primary ? "PrimaryButton" : "HudButton"),
            Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 6), MinWidth = 0,
        };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>
    /// A settings card made in code. The content goes in before the style: the style's HudChrome
    /// wraps whatever content the card has, so content added after it would be claimed twice.
    /// </summary>
    private Border Card(UIElement child)
    {
        var card = new Border { Child = child };
        card.Style = (Style)FindResource("Card");
        return card;
    }

    private Rectangle Divider()
    {
        var line = new Rectangle { Height = 1, Margin = new Thickness(0, 6, 0, 6) };
        line.SetResourceReference(Shape.FillProperty, "Divider");
        return line;
    }

    /// <summary>A section heading above a card: title, a line about it, and a count on the right.</summary>
    private FrameworkElement Section(string title, string caption, string count)
    {
        var panel = new StackPanel { Margin = new Thickness(2, 6, 2, 10) };
        var top = new DockPanel { LastChildFill = false };
        top.Children.Add(Head(title, 15));
        if (count.Length > 0)
        {
            var c = Mono(count, 10.5, "TextTertiary");
            c.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(c, Dock.Right);
            top.Children.Add(c);
        }
        panel.Children.Add(top);
        var line = Txt(caption, 12.5, "TextSecondary");
        line.Margin = new Thickness(0, 3, 0, 0);
        panel.Children.Add(line);
        return panel;
    }
}

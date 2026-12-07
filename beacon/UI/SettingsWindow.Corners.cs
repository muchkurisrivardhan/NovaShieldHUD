using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Beacon.Interop;

namespace Beacon.UI;

/// <summary>
/// The four corner panels around the deck, as on the Command Center: what matters most without
/// opening a page.
///
///   SYSTEM OVERVIEW  live CPU, memory and storage meters, and uptime.
///   QUICK TOGGLES    switches that mirror checkboxes on the pages (two-way bound, so there is
///                    one setting, not two; like everything here they apply on Save).
///   LOOK             the launcher style and accent in one click, previewed live.
///   STATUS           the brain answering, the launcher and talk keys, the version; a row opens
///                    its page.
///
/// Rebuilt whenever the style changes (ApplyLook), so they always wear it.
/// </summary>
public partial class SettingsWindow
{
    private readonly SystemStats _stats = new();
    private readonly List<(Border[] Dots, TextBlock Value, Func<int> Read)> _meters = [];
    private TextBlock? _uptime;
    private StackPanel? _statusRows;
    private DispatcherTimer? _meterTimer;

    private void BuildCorners()
    {
        if (CornerSystem is null || RunAtStartup is null) return;

        _meters.Clear();
        CornerSystem.Child = HudPanel("SYSTEM OVERVIEW", "SYS_01", SystemBody());
        CornerQuick.Child = HudPanel("QUICK TOGGLES", "QA_02", QuickBody());
        CornerLook.Child = HudPanel("LOOK", "STYLE_03", LookBody());
        CornerStatus.Child = HudPanel("STATUS", "SYS_LOG", StatusBody());

        // Turned a little towards the middle, like the panels on the Command Center.
        Lean(CornerSystem, 1.4);
        Lean(CornerLook, -1.0);
        Lean(CornerQuick, -1.4);
        Lean(CornerStatus, 1.0);

        RefreshStatus();
        UpdateMeters();
        if (_meterTimer is null)
        {
            _meterTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _meterTimer.Tick += (_, _) => { if (DeckView.Visibility == Visibility.Visible) UpdateMeters(); };
            _meterTimer.Start();
            Closed += (_, _) => _meterTimer.Stop();
        }
        FitCorners();
    }

    private static void Lean(FrameworkElement panel, double degrees)
    {
        panel.RenderTransformOrigin = new Point(0.5, 0.5);
        panel.RenderTransform = new SkewTransform(0, degrees);
    }

    /// <summary>The corners need room; a narrow or short window shows just the deck.</summary>
    private void FitCorners()
    {
        if (CornerSystem is null) return;
        var room = ActualWidth >= 1060 && ActualHeight >= 660;
        var show = room ? Visibility.Visible : Visibility.Collapsed;
        CornerSystem.Visibility = CornerQuick.Visibility = CornerLook.Visibility = CornerStatus.Visibility = show;
    }

    // ------------------------------------------------------------------ panel frame

    private FrameworkElement HudPanel(string title, string code, UIElement body)
    {
        var l = _look;
        var root = new Grid();

        var fill = new LinearGradientBrush(Color.FromArgb(0xE6, l.Surface.R, l.Surface.G, l.Surface.B),
            Color.FromArgb(0xE6, l.Page.R, l.Page.G, l.Page.B), 90);
        fill.Freeze();
        root.Children.Add(l.Chamfer
            ? new ChamferPlate
            {
                Fill = fill, Stroke = l.Brush(l.Border), StrokeThickness = 1,
                CutTopLeft = 12, CutBottomRight = 12,
                CutTopRight = l.Style == "tactical" ? 0 : 6, CutBottomLeft = l.Style == "tactical" ? 0 : 6,
            }
            : new Border { Background = fill, BorderBrush = l.Brush(l.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(l.Radius + 8) });

        var stack = new StackPanel { Margin = new Thickness(16, 11, 16, 13) };
        var head = new TextBlock { FontFamily = l.Font, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = l.Brush(l.Text), TextWrapping = TextWrapping.NoWrap };
        head.Inlines.Add(new Run(title + "  "));
        head.Inlines.Add(new Run("// " + code) { Foreground = l.Brush(l.Accent), FontSize = 10.5, FontFamily = l.Tag, FontWeight = FontWeights.Normal });
        stack.Children.Add(head);
        stack.Children.Add(new Rectangle { Height = 1, Fill = l.Brush(l.Border, 0xB0), Margin = new Thickness(0, 7, 0, 9) });
        stack.Children.Add(body);
        root.Children.Add(stack);

        if (l.Chamfer)
            root.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,0 L10,0 L10,10"), Stroke = l.Brush(l.Accent, 0xB0), StrokeThickness = 1.4,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 5, 0), IsHitTestVisible = false,
            });
        return root;
    }

    private TextBlock Small(string text, Brush? brush = null) => new()
    {
        Text = text, FontFamily = _look.Tag, FontSize = 10.5, TextWrapping = TextWrapping.NoWrap,
        Foreground = brush ?? _look.Brush(_look.Muted), VerticalAlignment = VerticalAlignment.Center,
    };

    // ------------------------------------------------------------------ system overview

    private UIElement SystemBody()
    {
        var stack = new StackPanel();
        stack.Children.Add(Meter("CPU", () => _stats.CpuPercent()));
        stack.Children.Add(Meter("MEMORY", () => _stats.MemoryPercent()));
        stack.Children.Add(Meter("STORAGE", StoragePercent));
        _uptime = Small("");
        _uptime.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(_uptime);

        // PC Care at hand: free memory in one click, or open the full scan and clean.
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var boost = GlyphBtn("", "BOOST", () => _ = QuickBoostAsync(), primary: true);
        boost.Padding = new Thickness(12, 4, 12, 4);
        boost.FontSize = 12;
        actions.Children.Add(boost);
        var care = GlyphBtn("", "SCAN & CLEAN", () => ShowPage(PagePcCare));
        care.Padding = new Thickness(12, 4, 12, 4);
        care.FontSize = 12;
        actions.Children.Add(care);
        stack.Children.Add(actions);
        _boostLine = Small(_boostNote);
        _boostLine.Visibility = _boostNote.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        stack.Children.Add(_boostLine);
        return stack;
    }

    private TextBlock? _boostLine;
    private string _boostNote = "";

    /// <summary>The corner's Boost: trims app memory and says how much came free.</summary>
    private async Task QuickBoostAsync()
    {
        if (Core.PcCare.Boosting) return;   // a second click while it runs does nothing
        try
        {
            SetBoostNote("BOOSTING…");
            var mb = await Core.PcCare.BoostAsync();
            SetBoostNote(mb switch
            {
                null => "A BOOST IS ALREADY RUNNING",
                > 0 => $"FREED {mb.Value / 1024d:N1} GB OF MEMORY" + (Core.PcCareAdmin.IsOn ? " (STRONG)" : ""),
                _ => "MEMORY ALREADY IN GOOD SHAPE",
            });
            UpdateMeters();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            SetBoostNote("BOOST DIDN'T FINISH");
        }
        await Task.Delay(TimeSpan.FromSeconds(8));
        SetBoostNote("");
    }

    private void SetBoostNote(string text)
    {
        _boostNote = text;
        if (_boostLine is null) return;
        _boostLine.Text = text;
        _boostLine.SetResourceReference(TextBlock.ForegroundProperty, "Success");
        _boostLine.Margin = new Thickness(0, 6, 0, 0);
        _boostLine.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A label, two rows of dots filling with the value, and the value.</summary>
    private UIElement Meter(string label, Func<int> read)
    {
        var l = _look;
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });

        row.Children.Add(new TextBlock { Text = label, FontFamily = l.Font, FontSize = 13.5, Foreground = l.Brush(l.Text), VerticalAlignment = VerticalAlignment.Center });

        var dots = new UniformGrid { Rows = 2, Columns = 15, VerticalAlignment = VerticalAlignment.Center };
        var cells = new Border[30];
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = new Border { Width = 5, Height = 5, Margin = new Thickness(1), CornerRadius = new CornerRadius(l.Chamfer ? 0 : 2.5) };
            dots.Children.Add(cells[i]);
        }
        Grid.SetColumn(dots, 1);
        row.Children.Add(dots);

        var value = new TextBlock
        {
            FontFamily = l.Tag, FontSize = 12, Foreground = l.Brush(l.Accent),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(value, 2);
        row.Children.Add(value);

        _meters.Add((cells, value, read));
        return row;
    }

    private void UpdateMeters()
    {
        var on = _look.Brush(_look.Accent);
        var off = _look.Brush(_look.Border, 0x80);
        foreach (var (dots, value, read) in _meters)
        {
            var v = Math.Clamp(read(), 0, 100);
            // Filled column by column, as the dots are drawn in two rows.
            var filled = (int)Math.Round(v / 100.0 * (dots.Length / 2));
            for (var i = 0; i < dots.Length; i++)
                dots[i].Background = i % (dots.Length / 2) < filled ? on : off;
            value.Text = $"/ {v}%";
        }
        if (_uptime is not null)
        {
            var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
            _uptime.Text = $"UPTIME  //  {(int)up.TotalHours}H {up.Minutes:00}M   ·   {Environment.MachineName.ToUpperInvariant()}";
        }
    }

    private static int StoragePercent()
    {
        try
        {
            var drive = new DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return drive.TotalSize <= 0 ? 0 : (int)Math.Round(100.0 * (drive.TotalSize - drive.TotalFreeSpace) / drive.TotalSize);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return 0; }
    }

    // ------------------------------------------------------------------ quick toggles

    private UIElement QuickBody()
    {
        var stack = new StackPanel();
        stack.Children.Add(Mirror("Start Beacon when I sign in", RunAtStartup));
        stack.Children.Add(Mirror("Start Dotline with Beacon", LaunchDotline));
        stack.Children.Add(Mirror("Nova's watchers (tells you things)", WatchersOn));
        stack.Children.Add(Mirror("Let AI agents use Beacon (MCP)", McpOn));
        var note = Small("APPLIES ON SAVE  ·  MORE IN EACH PAGE");
        note.Margin = new Thickness(0, 6, 0, 0);
        note.Opacity = 0.8;
        stack.Children.Add(note);
        return stack;
    }

    /// <summary>A switch bound both ways to a checkbox on a page: one setting, two places to flip it.</summary>
    private CheckBox Mirror(string text, CheckBox source)
    {
        var box = new CheckBox { Content = text, Style = (Style)FindResource("HudSwitch") };
        box.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = source, Mode = BindingMode.TwoWay });
        return box;
    }

    // ------------------------------------------------------------------ look

    private static readonly (string Tag, string Label)[] Styles =
    [
        ("tactical", "TACTICAL"), ("hud", "HUD"), ("cyberpunk", "CYBER"), ("crt", "CRT"), ("mono", "MONO"), ("classic", "CLASSIC"),
    ];

    private UIElement LookBody()
    {
        var l = _look;
        var current = (ThemePicker.SelectedItem as ComboBoxItem)?.Tag as string ?? _settings.OverlayStyle;
        var stack = new StackPanel();

        var styles = new WrapPanel();
        foreach (var (tag, label) in Styles)
        {
            var chip = new Button
            {
                Content = label, Style = (Style)FindResource("ChipButton"), Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 6), FontSize = 11.5,
                Tag = string.Equals(tag, current, StringComparison.OrdinalIgnoreCase) ? "on" : null,
            };
            chip.Click += (_, _) =>
            {
                var item = ThemePicker.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag as string == tag);
                if (item is not null) ThemePicker.SelectedItem = item;   // previews live
            };
            styles.Children.Add(chip);
        }
        stack.Children.Add(styles);

        // Accent swatches: the first is the style's own colour.
        var accent = AccentColor.Text.Trim();
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var hex in AccentPresetColors)
        {
            var own = hex == AccentPresetColors[0];
            var colour = own
                ? StyleLook.For(current, null).Accent
                : (Color)ColorConverter.ConvertFromString(hex);
            var picked = string.Equals(hex, accent, StringComparison.OrdinalIgnoreCase);
            var swatch = new Border
            {
                Width = 20, Height = 20, Margin = new Thickness(0, 0, 7, 0), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(colour),
                BorderBrush = picked ? l.Brush(l.Text) : l.Brush(l.Border), BorderThickness = new Thickness(picked ? 2 : 1),
                CornerRadius = new CornerRadius(l.Chamfer ? 0 : 10),
                ToolTip = own ? "The style's own colour" : hex,
            };
            swatch.MouseLeftButtonUp += (_, _) => AccentColor.Text = hex;   // previews live
            swatches.Children.Add(swatch);
        }
        stack.Children.Add(swatches);
        return stack;
    }

    // ------------------------------------------------------------------ status

    private UIElement StatusBody()
    {
        _statusRows = new StackPanel();
        return _statusRows;
    }

    private void RefreshStatus()
    {
        if (_statusRows is null) return;
        _statusRows.Children.Clear();

        var brain = string.IsNullOrWhiteSpace(BrainCurrent.Text) ? "Not set" : BrainCurrent.Text;
        var launcher = HotkeyManager.Describe(LauncherHotkey.Modifiers, LauncherHotkey.VirtualKey);
        var talk = (PushToTalkKey.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Off";
        var version = typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "?";

        StatusRow("BRAIN", brain, PageBrain, 0);
        StatusRow("LAUNCHER", launcher, PageGeneral, 1);
        StatusRow("TALK KEY", talk, PageAvatar, 2);
        StatusRow("VERSION", "v" + version + "  ·  UPDATES", PageGeneral, 3);
    }

    /// <summary>One line of the status log; a click opens the page it comes from.</summary>
    private void StatusRow(string label, string value, UIElement page, int index)
    {
        var l = _look;
        var row = new Grid
        {
            Background = index % 2 == 1 ? l.Brush(l.SurfaceAlt, 0x70) : Brushes.Transparent,
            Cursor = Cursors.Hand, Margin = new Thickness(-6, 0, -6, 0),
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var name = new TextBlock { FontFamily = l.Font, FontSize = 13, Foreground = l.Brush(l.Text), Margin = new Thickness(6, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center };
        name.Inlines.Add(new Run(label + " "));
        name.Inlines.Add(new Run("//") { Foreground = l.Brush(l.Accent) });
        row.Children.Add(name);

        var text = Small(value.ToUpperInvariant());
        text.HorizontalAlignment = HorizontalAlignment.Right;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Margin = new Thickness(0, 0, 6, 0);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        row.MouseEnter += (_, _) => name.Foreground = l.Brush(l.Accent);
        row.MouseLeave += (_, _) => name.Foreground = l.Brush(l.Text);
        row.MouseLeftButtonUp += (_, _) => ShowPage(page);
        row.ToolTip = "Open " + label.ToLowerInvariant() + " settings";
        _statusRows!.Children.Add(row);
    }
}

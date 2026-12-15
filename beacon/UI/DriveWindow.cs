using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Beacon.Core;
using Beacon.Drive;
using Beacon.Interop;

namespace Beacon.UI;

/// <summary>
/// BETA. The Beacon Drive panel: type a command for the window that was in front, watch each step
/// in the log, answer the safety question before anything destructive, and stop at any time
/// (Stop button, or Esc twice). Sits in the bottom-right corner, above other windows.
/// Text input only in this beta; no voice.
/// </summary>
public sealed class DriveWindow : Window
{
    readonly Color _accent, _page, _surface, _border, _text, _secondary;
    readonly IntPtr _target;
    readonly DriveRunner _runner;
    readonly DriveBrain _brain;
    readonly TextBox _input;
    readonly Border _run, _stop;
    readonly StackPanel _log;
    readonly ScrollViewer _logScroll;
    readonly Border _confirm;
    readonly TextBlock _confirmText;
    CancellationTokenSource? _cts;
    TaskCompletionSource<bool>? _pending;
    DriveStopHook? _hook;

    public DriveWindow(Settings settings, IntPtr target)
    {
        _target = target;
        _brain = new DriveBrain(settings);
        _runner = new DriveRunner(_brain);

        var p = Suite.PaletteFor(settings);
        Color C(string key, string fallback) => Parse(p.Colors is { } c && c.TryGetValue(key, out var v) ? v : fallback);
        _accent = Parse(p.Accent);
        _page = C("page", "#1C1C1F");
        _surface = C("surface", "#26262A");
        _border = C("border", "#3A3A40");
        _text = C("text", "#F2F2F2");
        _secondary = C("textSecondary", "#A0A0A8");

        Title = "Beacon Drive (Beta)";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = true;
        Topmost = true;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        Width = 460; Height = 420; MinWidth = 360; MinHeight = 300;
        FontFamily = new FontFamily(p.Font + ", Segoe UI");
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 16;
        Top = work.Bottom - Height - 16;

        var grid = new Grid { Margin = new Thickness(16, 12, 16, 14) };
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            grid.RowDefinitions.Add(new RowDefinition { Height = h });

        // Header: title with BETA badge, what it drives, close. Drag to move.
        var header = new Grid { Cursor = Cursors.SizeAll, Background = Brushes.Transparent };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock { Text = "Beacon Drive", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush(_text) });
        titleRow.Children.Add(new Border
        {
            Margin = new Thickness(8, 1, 0, 0), Padding = new Thickness(6, 1, 6, 1), CornerRadius = new CornerRadius(6),
            Background = Brush(WithAlpha(_accent, 0x40)), BorderBrush = Brush(_accent), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "BETA", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brush(_text) },
        });
        titles.Children.Add(titleRow);
        var targetTitle = ForegroundTracker.GetTitle(target);
        titles.Children.Add(new TextBlock
        {
            Text = target == IntPtr.Zero ? "No window to drive: click into an app, then open Beacon Drive."
                : $"Drives: {(string.IsNullOrWhiteSpace(targetTitle) ? ForegroundTracker.GetProcessName(target) ?? "window" : targetTitle)}",
            FontSize = 12, Foreground = Brush(_secondary), Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        header.Children.Add(titles);
        var close = Button("✕", 28);
        close.ToolTip = "Close (stops any run)";
        close.MouseLeftButtonUp += (_, _) => Close();
        close.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } };
        grid.Children.Add(header);

        // Command line + Run.
        var inputRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition());
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _input = new TextBox
        {
            FontSize = 13.5, Padding = new Thickness(8, 6, 8, 6), Foreground = Brush(_text), CaretBrush = Brush(_text),
            Background = Brush(_surface), BorderBrush = Brush(WithAlpha(_border, 0xE0)), BorderThickness = new Thickness(1),
            ToolTip = "Type what to do in that window, e.g. \"turn on dark mode\" or \"type hello in the search box\". Enter runs it.",
        };
        _input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = StartAsync(); } };
        inputRow.Children.Add(_input);
        _run = Button("Run", 0);
        _run.Padding = new Thickness(14, 6, 14, 6);
        _run.Margin = new Thickness(8, 0, 0, 0);
        _run.MouseLeftButtonUp += (_, _) => _ = StartAsync();
        Grid.SetColumn(_run, 1);
        inputRow.Children.Add(_run);
        Grid.SetRow(inputRow, 1);
        grid.Children.Add(inputRow);

        // Safety question (hidden until needed).
        _confirmText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Brush(_text) };
        var yes = Button("Allow once", 0);
        yes.Padding = new Thickness(12, 5, 12, 5);
        yes.MouseLeftButtonUp += (_, _) => Answer(true);
        var no = Button("Don't", 0);
        no.Padding = new Thickness(12, 5, 12, 5);
        no.Margin = new Thickness(8, 0, 0, 0);
        no.MouseLeftButtonUp += (_, _) => Answer(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        var confirmStack = new StackPanel();
        confirmStack.Children.Add(new TextBlock { Text = "Sentinel · check before it acts", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brush(_accent) });
        confirmStack.Children.Add(_confirmText);
        confirmStack.Children.Add(buttons);
        _confirm = new Border
        {
            Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(10, 8, 10, 10),
            CornerRadius = new CornerRadius(8), Background = Brush(WithAlpha(_accent, 0x22)), BorderBrush = Brush(_accent), BorderThickness = new Thickness(1),
            Child = confirmStack,
        };
        Grid.SetRow(_confirm, 2);
        grid.Children.Add(_confirm);

        // Step log.
        _log = new StackPanel();
        _logScroll = new ScrollViewer { Content = _log, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var frame = new Border
        {
            Margin = new Thickness(0, 10, 0, 0), Child = _logScroll, BorderBrush = Brush(WithAlpha(_border, 0xD0)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Background = Brush(WithAlpha(_surface, 0xC0)), Padding = new Thickness(8, 6, 8, 6),
        };
        Grid.SetRow(frame, 3);
        grid.Children.Add(frame);

        // Footer: Stop + hint.
        var footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(new TextBlock
        {
            Text = $"Beta: text only, one window, up to {DriveRunner.MaxSteps} steps. Esc twice stops.",
            FontSize = 11.5, Foreground = Brush(_secondary), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        });
        _stop = Button("■ Stop", 0);
        _stop.Padding = new Thickness(14, 6, 14, 6);
        _stop.Opacity = 0.5;
        _stop.MouseLeftButtonUp += (_, _) => Stop("Stopped by you (Stop button).");
        Grid.SetColumn(_stop, 1);
        footer.Children.Add(_stop);
        Grid.SetRow(footer, 4);
        grid.Children.Add(footer);

        Content = new Border
        {
            Margin = new Thickness(8), CornerRadius = new CornerRadius(12),
            Background = Brush(WithAlpha(_page, 0xF7)), BorderBrush = Brush(WithAlpha(_accent, 0xB0)), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 0, Opacity = 0.5 },
            Child = grid,
        };

        KeyDown += (_, e) => { if (e.Key == Key.Escape && _cts is null) Close(); };
        Closed += (_, _) => Stop(null);
        Loaded += (_, _) => _input.Focus();

        Log(_brain.Label is null
            ? DriveBrain.SetupMessage
            : $"Beta demo. Answers come from {_brain.Label}, with your own key. Only the window's element list (names, types, positions) is sent; no screenshots.");
    }

    async Task StartAsync()
    {
        if (_cts is not null) return;
        var command = _input.Text.Trim();
        if (command.Length == 0) return;
        if (_brain.Label is null) { Log(DriveBrain.SetupMessage); return; }
        if (_target == IntPtr.Zero || !NativeMethods.IsWindow(_target)) { Log("No window to drive. Click into an app, then open Beacon Drive again."); return; }

        var cts = _cts = new CancellationTokenSource();
        _hook = new DriveStopHook(() => Stop("Stopped by you (Esc Esc)."));
        _input.IsEnabled = false;
        _run.Opacity = 0.5;
        _stop.Opacity = 1;
        Log($"▶ {command}");
        if (!_hook.Installed) Log("Esc-Esc isn't available right now; use the Stop button.");

        try
        {
            var result = await _runner.RunAsync(command, _target,
                line => Dispatcher.BeginInvoke(() => Log(line)),
                (what, why) => Dispatcher.Invoke(() => AskAsync(what, why)),
                cts.Token);
            Log(result);
        }
        catch (OperationCanceledException)
        {
            // Stop() already said why.
        }
        catch (Exception e)
        {
            Log("Beacon Drive hit an error and stopped: " + e.Message);
        }
        finally
        {
            // Only the run that owns the controls resets them.
            if (_cts == cts) Finish();
            cts.Dispose();
        }
    }

    Task<bool> AskAsync(string what, string why)
    {
        _pending?.TrySetResult(false);
        _pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _confirmText.Text = $"Next: {what}\nWhy I'm asking: {why}.";
        _confirm.Visibility = Visibility.Visible;
        return _pending.Task;
    }

    void Answer(bool yes)
    {
        _confirm.Visibility = Visibility.Collapsed;
        _pending?.TrySetResult(yes);
        _pending = null;
    }

    /// <summary>Halts the run at once; the loop unwinds and <see cref="Finish"/> resets the panel.</summary>
    void Stop(string? why)
    {
        if (_cts is null || _cts.IsCancellationRequested) return;
        _cts.Cancel();
        Answer(false);
        _hook?.Dispose();
        _hook = null;
        if (why is not null) Log(why);
    }

    void Finish()
    {
        _hook?.Dispose();
        _hook = null;
        _cts = null;
        _confirm.Visibility = Visibility.Collapsed;
        _input.IsEnabled = true;
        _run.Opacity = 1;
        _stop.Opacity = 0.5;
    }

    void Log(string line)
    {
        _log.Children.Add(new TextBlock
        {
            Text = line, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2),
            Foreground = Brush(line.StartsWith('▶') ? _text : _secondary),
        });
        _logScroll.ScrollToEnd();
    }

    Border Button(string text, double size)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand,
            Background = Brush(_surface), BorderBrush = Brush(WithAlpha(_accent, 0x90)), BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = text, FontSize = 12.5, Foreground = Brush(_text), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        if (size > 0) { b.Width = size; b.Height = size; }
        return b;
    }

    static SolidColorBrush Brush(Color c) => new(c);

    static Color Parse(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch (FormatException) { return Color.FromRgb(0x5B, 0x8D, 0xEF); }
    }

    static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}

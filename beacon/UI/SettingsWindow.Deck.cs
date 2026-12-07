using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Beacon.Core;

namespace Beacon.UI;

/// <summary>
/// Settings as a "control deck" in the launcher's Command Center style: every page is a card
/// on a carousel (swipe, scroll, arrow keys), the centre card opens its page full size, and
/// BACK (or Esc) returns to the deck. The whole window wears the launcher style chosen on the
/// Appearance page, and re-dresses live while a style or accent is being picked.
/// </summary>
public partial class SettingsWindow
{
    /// <summary>The pages that are cards (no headings), in deck order, with their group.</summary>
    private readonly List<(NavPage Page, string Group)> _deck = [];
    private readonly List<Border> _ticks = [];
    private readonly List<Button> _chips = [];
    private StyleLook _look = StyleLook.For("tactical", null);
    private int _openIndex = -1;

    private const int WM_MOUSEHWHEEL = 0x020E;

    private void BuildNavigation()
    {
        _pages = PageList();

        var group = "";
        foreach (var page in _pages)
        {
            if (page.IsHeader) { group = page.Title; continue; }
            _deck.Add((page, group));
        }

        foreach (var (page, _) in _deck) page.Panel!.Visibility = Visibility.Collapsed;

        var version = typeof(SettingsWindow).Assembly.GetName().Version;
        VersionTag.Text = $"VER {version?.ToString(3) ?? "?"}  //  SYS_SETTINGS";

        // Group chips: jump to the first card of BEACON, APPS or AI.
        foreach (var name in _deck.Select(d => d.Group).Distinct())
        {
            var chip = new Button { Content = name, Style = (Style)FindResource("ChipButton") };
            var first = _deck.FindIndex(d => d.Group == name);
            chip.Click += (_, _) => { Deck.GoTo(first); Deck.Focus(); };
            _chips.Add(chip);
            GroupChips.Children.Add(chip);
        }

        // The tick ribbon: a window onto the endless loop, the centre card and the cards either
        // side of it, fading towards the ends. A click goes to that card.
        for (var k = 0; k < TickWindow; k++)
        {
            var tick = new Border
            {
                Background = Brushes.Transparent, Padding = new Thickness(2, 7, 2, 7), Cursor = Cursors.Hand,
                Child = new Border { Width = 14, Height = 3 },
            };
            tick.MouseLeftButtonUp += (_, _) => { if (tick.Tag is int i) { Deck.GoTo(i); Deck.Focus(); } };
            _ticks.Add(tick);
            DeckTicks.Children.Add(tick);
        }

        // Page titles as HUD headings.
        foreach (var (page, _) in _deck)
            if (page.Panel is Panel p && p.Children.OfType<TextBlock>().FirstOrDefault(t => ReferenceEquals(t.Style, TryFindResource("PageTitle"))) is { } title)
                title.Text = title.Text.ToUpperInvariant();

        // The four corner panels need room; a narrow or short window shows just the deck.
        SizeChanged += (_, _) => FitCorners();

        ApplyLook(StyleLook.For(_settings));
        Deck.SetItems(_deck.Select(d => new DeckItem(d.Page.Title, d.Group, d.Page.Glyph, BlurbOf(d.Page.Panel!))).ToList(), _look);

        Deck.CenterChanged += OnDeckCenter;
        Deck.Opened += OpenPage;
        DeckPrev.Click += (_, _) => { Deck.Step(-1); Deck.Focus(); };
        DeckNext.Click += (_, _) => { Deck.Step(1); Deck.Focus(); };
        BackButton.Click += (_, _) => BackToDeck();
        PagePrev.Click += (_, _) => OpenPage(Loop(_openIndex - 1));
        PageNext.Click += (_, _) => OpenPage(Loop(_openIndex + 1));

        // The style being picked on the Appearance page, before it is saved.
        ThemePicker.SelectionChanged += (_, _) => PreviewLook();
        AccentColor.TextChanged += (_, _) => PreviewLook();

        PreviewKeyDown += OnDeckKeys;
        SourceInitialized += (_, _) =>
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(SidewaysWheel);
        Loaded += (_, _) => { RefreshStatus(); FitCorners(); Deck.Focus(); };

        Deck.GoTo(0, animate: false);   // General
        OnDeckCenter(0);
    }

    /// <summary>A page's subtitle (its second line), as the card's short description.</summary>
    private string BlurbOf(UIElement panel)
    {
        var subtitle = TryFindResource("PageSubtitle");
        return panel is Panel p
            ? p.Children.OfType<TextBlock>().FirstOrDefault(t => ReferenceEquals(t.Style, subtitle))?.Text ?? ""
            : "";
    }

    // ------------------------------------------------------------------ deck

    private void OnDeckCenter(int index)
    {
        if (index < 0 || index >= _deck.Count) return;
        var (page, group) = _deck[index];
        DeckCounter.Text = $"{index + 1:00} / {_deck.Count:00}   //   {page.Title.ToUpperInvariant()}";

        var half = TickWindow / 2;
        for (var k = 0; k < _ticks.Count; k++)
        {
            var offset = k - half;
            var card = ((index + offset) % _deck.Count + _deck.Count) % _deck.Count;
            var tick = _ticks[k];
            tick.Tag = card;
            tick.ToolTip = _deck[card].Page.Title;
            tick.Opacity = 1 - Math.Abs(offset) * 0.11;
            var bar = (Border)tick.Child;
            bar.Width = offset == 0 ? 30 : 14;
            // Where the loop wraps round (the last card to the first) the tick is a little taller.
            bar.Height = card == 0 && offset != 0 ? 7 : 3;
            bar.Background = offset == 0 ? _look.Brush(_look.Accent)
                : card == 0 ? _look.Brush(_look.Accent, 0x80)
                : _look.Brush(_look.Border, 0xC0);
        }
        foreach (var chip in _chips) chip.Tag = (string)chip.Content == group ? "on" : null;
    }

    /// <summary>A page index wrapped round the loop.</summary>
    private int Loop(int i) => ((i % _deck.Count) + _deck.Count) % _deck.Count;

    /// <summary>How many ticks the ribbon under the deck shows (odd, so one is in the middle).</summary>
    private const int TickWindow = 15;

    /// <summary>Opens a page full size (from the deck, a "go to" link, or Save's checks).</summary>
    private void ShowPage(UIElement panel)
    {
        var index = _deck.FindIndex(d => ReferenceEquals(d.Page.Panel, panel));
        if (index >= 0) OpenPage(index);
    }

    private void OpenPage(int index)
    {
        if (index < 0 || index >= _deck.Count) return;
        var (page, group) = _deck[index];
        _openIndex = index;

        foreach (var (other, _) in _deck) other.Panel!.Visibility = Visibility.Collapsed;
        page.Panel!.Visibility = Visibility.Visible;
        if (ReferenceEquals(page.Panel, PageSearch)) RefreshIndexStatus();
        // Rebuilt on every visit so it reflects shortcuts and custom commands changed
        // elsewhere in this window, before they are saved.
        if (ReferenceEquals(page.Panel, PageLibrary)) RefreshLibrary();
        if (ReferenceEquals(page.Panel, PagePcCare)) ShowPcCare();

        Crumb.Text = $"SETTINGS  //  {page.Title.ToUpperInvariant()}";
        ModuleTag.Text = $"MODULE {index + 1:00} / {_deck.Count:00}   //   {group}";
        // Endless, like the deck: before the first page is the last one.
        PagePrev.Content = "‹   " + _deck[Loop(index - 1)].Page.Title.ToUpperInvariant();
        PageNext.Content = _deck[Loop(index + 1)].Page.Title.ToUpperInvariant() + "   ›";

        // Back on the deck, this card is the one in the middle.
        Deck.GoTo(index, animate: false);

        var fromDeck = PageView.Visibility != Visibility.Visible;
        DeckView.Visibility = Visibility.Collapsed;
        PageView.Visibility = Visibility.Visible;
        BackButton.Visibility = Visibility.Visible;
        PageScroll.ScrollToTop();
        Arrive(PageView, fromDeck ? 18 : 0, fromDeck ? 0.97 : 1);
    }

    private void BackToDeck()
    {
        if (PageView.Visibility != Visibility.Visible) return;
        PageView.Visibility = Visibility.Collapsed;
        DeckView.Visibility = Visibility.Visible;
        BackButton.Visibility = Visibility.Collapsed;
        Crumb.Text = "SETTINGS";
        RefreshStatus();   // a page may have changed the brain, a key...
        Arrive(DeckView, -10, 1.03);
        Deck.Focus();
    }

    /// <summary>Fades a view in, sliding and settling from a little off.</summary>
    private static void Arrive(FrameworkElement view, double fromY, double fromScale)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(260);
        var move = new TranslateTransform(0, fromY);
        var scale = new ScaleTransform(fromScale, fromScale);
        view.RenderTransformOrigin = new Point(0.5, 0.4);
        view.RenderTransform = new TransformGroup { Children = { scale, move } };
        view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, time) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(fromScale, 1, time) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(fromScale, 1, time) { EasingFunction = ease });
    }

    // ------------------------------------------------------------------ input

    private void OnDeckKeys(object sender, KeyEventArgs e)
    {
        var focused = Keyboard.FocusedElement;

        if (DeckView.Visibility == Visibility.Visible)
        {
            switch (e.Key)
            {
                case Key.Left: Deck.Step(-1); e.Handled = true; break;
                case Key.Right: Deck.Step(1); e.Handled = true; break;
                case Key.Home: Deck.GoTo(0); e.Handled = true; break;
                case Key.End: Deck.GoTo(_deck.Count - 1); e.Handled = true; break;
                case Key.Enter or Key.Space when focused is not ButtonBase:
                    Deck.OpenCenter();
                    e.Handled = true;
                    break;
            }
            return;
        }

        // On a page: Esc or Alt+Left goes back, unless a control is using the key itself
        // (an open drop-down, a shortcut box that is recording).
        var back = e.Key == Key.Escape || (e.Key == Key.System && e.SystemKey == Key.Left);
        if (!back) return;
        if (focused is HotkeyBox || focused is ComboBox { IsDropDownOpen: true } || focused is ComboBoxItem) return;
        BackToDeck();
        e.Handled = true;
    }

    /// <summary>A touchpad's two-finger sideways swipe (or a tilt wheel) moves the deck.</summary>
    private IntPtr SidewaysWheel(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOUSEHWHEEL && DeckView.Visibility == Visibility.Visible)
        {
            var delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            Deck.Wheel(delta);
            handled = true;
        }
        return IntPtr.Zero;
    }

    // ------------------------------------------------------------------ look

    private void PreviewLook()
    {
        if (ThemePicker is null || AccentColor is null) return;
        var style = (ThemePicker.SelectedItem as ComboBoxItem)?.Tag as string ?? _settings.OverlayStyle;
        ApplyLook(StyleLook.For(style, AccentColor.Text.Trim(), _settings));
    }

    /// <summary>
    /// Dresses the whole window in a launcher style: the shared brushes every page uses are
    /// swapped (the XAML uses them as DynamicResource, so everything follows), and the deck,
    /// backdrop and ticks are redrawn.
    /// </summary>
    private void ApplyLook(StyleLook look)
    {
        _look = look;
        static Color A(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

        Background = new SolidColorBrush(look.Page);
        SetColour("Accent", look.Accent);
        SetColour("OnAccent", CardDeck.OnColour(look.Accent));
        SetColour("TextPrimary", A(look.Text, 0xF2));
        SetColour("TextSecondary", A(look.Muted, 0xE0));
        SetColour("TextTertiary", A(look.Muted, 0x8C));
        SetColour("FieldBg", A(look.SurfaceAlt, 0x80));
        SetColour("FieldBorder", A(look.Border, 0xD0));
        SetColour("CardBg", A(look.Surface, 0xB8));
        SetColour("Divider", A(look.Border, 0x90));

        Resources["HeadFont"] = look.Font;
        Resources["CardRadius"] = new CornerRadius(look.Chamfer ? 2 : look.Radius + 8);
        Resources["FieldRadius"] = new CornerRadius(look.Chamfer ? 2 : look.Radius + 4);
        Resources["HudCut"] = look.Chamfer ? 8d : 0d;
        Resources["CardCut"] = look.Chamfer ? 14d : 0d;
        Resources["SwitchCut"] = look.Chamfer ? 4d : 0d;

        // Settings cards: the cut plate on the framed looks, the rounded border on the others.
        var cardFill = A(look.Surface, 0xC0);
        var cardStroke = A(look.Border, 0xA0);
        SetColour("CardFillCut", look.Chamfer ? cardFill : Colors.Transparent);
        SetColour("CardStrokeCut", look.Chamfer ? cardStroke : Colors.Transparent);
        SetColour("CardFillRound", look.Chamfer ? Colors.Transparent : cardFill);
        SetColour("CardStrokeRound", look.Chamfer ? Colors.Transparent : cardStroke);

        Backdrop.ApplyLook(look);
        if (Deck.Count > 0) Deck.ApplyLook(look);
        OnDeckCenter(Deck.Target);
        BuildCorners();
    }

    /// <summary>
    /// Replaces a shared brush. The window's XAML refers to these keys as DynamicResource, so
    /// everything using one picks up the new brush (XAML brushes come frozen; they can't be
    /// re-coloured in place).
    /// </summary>
    private void SetColour(string key, Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        Resources[key] = brush;
    }
}

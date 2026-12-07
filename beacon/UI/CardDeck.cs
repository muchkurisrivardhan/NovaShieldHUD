using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Beacon.UI;

/// <summary>One card in the deck: a settings page as the carousel shows it.</summary>
public sealed record DeckItem(string Title, string Group, string Glyph, string Blurb);

/// <summary>
/// The Settings window's "control deck": every settings page as a card on a horizontal
/// carousel. The centre card is the active one (large, outlined in the accent, with an
/// OPEN button); the cards beside it shrink, lean in and fade the further out they are.
///
/// Moved by dragging or swiping (mouse and touch), the mouse wheel, <see cref="Step"/> (keys,
/// arrow buttons, a touchpad's sideways swipe) or a click on a side card. A click on the
/// centre card raises <see cref="Opened"/>.
///
/// Position is a fractional card index, animated, so the cards glide between stops and follow
/// a drag exactly; every card's place is worked out from its distance to it.
/// </summary>
public sealed class CardDeck : Canvas
{
    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(CardDeck),
        new FrameworkPropertyMetadata(0d, (d, _) => ((CardDeck)d).Place()));

    /// <summary>The card at the centre, as a fractional index while moving.</summary>
    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>The centre card was clicked (or opened from the keyboard).</summary>
    public event Action<int>? Opened;

    /// <summary>A different card came to the centre.</summary>
    public event Action<int>? CenterChanged;

    public int Count => _items.Count;

    /// <summary>The card the deck is at or heading to.</summary>
    public int Target => Wrap(_target);

    /// <summary>
    /// The deck is endless: after the last card comes the first again, both ways. Position and
    /// the target keep counting past the ends; a card's index is the count wrapped round.
    /// </summary>
    private int Wrap(int i) => _cards.Count == 0 ? 0 : ((i % _cards.Count) + _cards.Count) % _cards.Count;

    /// <summary>How far card <paramref name="i"/> is from the centre, the short way round.</summary>
    private double Distance(int i, double pos)
    {
        var n = _cards.Count;
        var d = ((i - pos) % n + n) % n;
        return d > n / 2.0 ? d - n : d;
    }

    private sealed class Card
    {
        public required Grid Root;
        public required FrameworkElement Plate;
        public required Border ActiveTag;
        public required FrameworkElement OpenButton;
        public required FrameworkElement ViewButton;
        public required FrameworkElement IconPlate;
        public required TextBlock Glyph;
        public required FrameworkElement Shade;
        public readonly ScaleTransform Scale = new();
        public readonly SkewTransform Skew = new();
        public readonly TranslateTransform Move = new();
    }

    private IReadOnlyList<DeckItem> _items = [];
    private readonly List<Card> _cards = [];
    private StyleLook _look = StyleLook.For("tactical", null);
    private double _cardW = 250, _cardH = 320;
    private int _target, _center = -1;

    // dragging
    private Point _down;
    private double _downPosition;
    private bool _pressed, _dragging;
    private readonly List<(int Time, double X)> _trail = [];
    private int _wheel;

    public CardDeck()
    {
        Background = Brushes.Transparent;   // the whole area takes drags, not just the cards
        ClipToBounds = true;
        SizeChanged += (_, _) => { Resize(); Place(); };
        Cursor = Cursors.Hand;
    }

    // ------------------------------------------------------------------ building

    public void SetItems(IReadOnlyList<DeckItem> items, StyleLook look)
    {
        _items = items;
        _look = look;
        Rebuild();
    }

    /// <summary>Re-dresses every card in a new style (the Appearance page changed).</summary>
    public void ApplyLook(StyleLook look)
    {
        _look = look;
        Rebuild();
    }

    private void Rebuild()
    {
        Children.Clear();
        _cards.Clear();
        for (var i = 0; i < _items.Count; i++)
        {
            var card = BuildCard(i, _items[i]);
            _cards.Add(card);
            Children.Add(card.Root);
        }
        _center = -1;
        Resize();
        Place();
        InvalidateVisual();
    }

    private Card BuildCard(int index, DeckItem item)
    {
        var l = _look;
        var root = new Grid
        {
            Tag = index,
            RenderTransformOrigin = new Point(0.5, 0.5),
            SnapsToDevicePixels = true,
        };

        var plate = Plate(Gradient(l.Surface, l.Page), l.Border, 1, 18);
        root.Children.Add(plate);

        // HUD corner ticks on the framed looks.
        if (l.Chamfer)
        {
            root.Children.Add(Tick(HorizontalAlignment.Right, VerticalAlignment.Top));
            root.Children.Add(Tick(HorizontalAlignment.Left, VerticalAlignment.Bottom));
        }

        var content = new Grid { Margin = new Thickness(18, 16, 18, 18) };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top row: "06 // BEACON" and, on the centre card, [ ACTIVE ].
        var top = new DockPanel { LastChildFill = false };
        var index2 = new TextBlock
        {
            Text = $"{index + 1:00}  //  {item.Group}",
            FontFamily = l.Tag, FontSize = 10.5, Foreground = l.Brush(l.Muted),
            VerticalAlignment = VerticalAlignment.Center,
        };
        top.Children.Add(index2);
        var active = new Border
        {
            BorderBrush = l.Brush(l.Accent, 0xAA), BorderThickness = new Thickness(1),
            Background = l.Brush(l.Accent, 0x18),
            Padding = new Thickness(6, 1, 6, 2),
            Child = new TextBlock { Text = "[ ACTIVE ]", FontFamily = l.Tag, FontSize = 9.5, Foreground = l.Brush(l.Accent) },
        };
        DockPanel.SetDock(active, Dock.Right);
        top.Children.Add(active);
        content.Children.Add(top);

        // Middle: icon plate, title, blurb.
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) };
        var iconPlate = Plate(l.Brush(l.SurfaceAlt, 0xC0), l.Border, 1, 10);
        var glyph = new TextBlock
        {
            Text = item.Glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 28, Foreground = l.Brush(l.Text),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var icon = new Grid { Width = 66, Height = 66, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        icon.Children.Add(iconPlate);
        icon.Children.Add(glyph);
        middle.Children.Add(icon);
        middle.Children.Add(new TextBlock
        {
            Text = item.Title.ToUpperInvariant(),
            FontFamily = l.Font, FontSize = 19, FontWeight = FontWeights.SemiBold,
            Foreground = l.Brush(l.Text), TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center,
        });
        middle.Children.Add(new TextBlock
        {
            Text = item.Blurb,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 12,
            Foreground = l.Brush(l.Muted), TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 50, Margin = new Thickness(0, 6, 0, 0),
        });
        Grid.SetRow(middle, 1);
        content.Children.Add(middle);

        // Bottom: OPEN on the centre card, a quieter VIEW on the others. Both are drawn, not
        // Buttons: the card itself takes the click, so a drag that starts on one still drags.
        var open = Pill("OPEN", l.Brush(l.Accent), null, l.Brush(OnColour(l.Accent)));
        var view = Pill("VIEW", l.Brush(l.SurfaceAlt, 0x90), l.Brush(l.Border), l.Brush(l.Muted));
        var bottom = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        bottom.Children.Add(view);
        bottom.Children.Add(open);
        Grid.SetRow(bottom, 2);
        content.Children.Add(bottom);

        root.Children.Add(content);

        // Cards are solid, so one covers the one behind it cleanly; the further out a card is,
        // the more this page-coloured veil darkens it (instead of see-through cards whose text
        // shows through each other).
        var shade = Plate(l.Brush(l.Page), l.Page, 0, 18);   // same shape as the card
        shade.Opacity = 0;
        shade.IsHitTestVisible = false;
        root.Children.Add(shade);

        var card = new Card { Root = root, Plate = plate, ActiveTag = active, OpenButton = open, ViewButton = view, IconPlate = iconPlate, Glyph = glyph, Shade = shade };
        root.RenderTransform = new TransformGroup { Children = { card.Scale, card.Skew, card.Move } };
        return card;
    }

    private FrameworkElement Plate(Brush fill, Color stroke, double thickness, double cut)
    {
        if (_look.Chamfer)
        {
            var tactical = _look.Style == "tactical";
            return new ChamferPlate
            {
                Fill = fill, Stroke = _look.Brush(stroke), StrokeThickness = thickness,
                CutTopLeft = cut, CutBottomRight = cut,
                CutTopRight = tactical ? 0 : cut / 2, CutBottomLeft = tactical ? 0 : cut / 2,
            };
        }
        return new Border
        {
            Background = fill, BorderBrush = _look.Brush(stroke), BorderThickness = new Thickness(thickness),
            CornerRadius = new CornerRadius(_look.Radius + 8),
        };
    }

    private static void Restroke(FrameworkElement plate, Brush stroke, double thickness)
    {
        switch (plate)
        {
            case ChamferPlate c: c.Stroke = stroke; c.StrokeThickness = thickness; break;
            case Border b: b.BorderBrush = stroke; b.BorderThickness = new Thickness(thickness); break;
        }
    }

    private Path Tick(HorizontalAlignment h, VerticalAlignment v)
    {
        // A small L in the corner the plate doesn't cut.
        var data = (h, v) switch
        {
            (HorizontalAlignment.Right, VerticalAlignment.Top) => "M0,0 L12,0 L12,12",
            _ => "M0,0 L0,12 L12,12",
        };
        return new Path
        {
            Data = Geometry.Parse(data), Stroke = _look.Brush(_look.Accent, 0x99), StrokeThickness = 1.5,
            HorizontalAlignment = h, VerticalAlignment = v, Margin = new Thickness(7),
            IsHitTestVisible = false,
        };
    }

    private FrameworkElement Pill(string text, Brush fill, Brush? stroke, Brush foreground)
    {
        var grid = new Grid { MinWidth = 112 };
        grid.Children.Add(_look.Chamfer
            ? new ChamferPlate { Fill = fill, Stroke = stroke, StrokeThickness = 1, CutTopLeft = 7, CutBottomRight = 7 }
            : new Border { Background = fill, BorderBrush = stroke, BorderThickness = new Thickness(stroke is null ? 0 : 1), CornerRadius = new CornerRadius(_look.Radius + 4) });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 7, 16, 8) };
        row.Children.Add(new TextBlock { Text = text, FontFamily = _look.Font, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = foreground, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11,
            Foreground = foreground, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        grid.Children.Add(row);
        return grid;
    }

    private static LinearGradientBrush Gradient(Color top, Color bottom)
    {
        var g = new LinearGradientBrush(top, StyleLook.Mix(top, bottom, 0.55), 90);
        g.Freeze();
        return g;
    }

    /// <summary>Black or white, whichever reads on the given colour.</summary>
    public static Color OnColour(Color c) =>
        0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B > 150 ? Color.FromRgb(0x10, 0x10, 0x12) : Colors.White;

    // ------------------------------------------------------------------ layout

    private double StepWidth => _cardW * 0.74;

    private void Resize()
    {
        var h = ActualHeight;
        if (h <= 0) return;
        // As tall as the room allows (a big window gets big cards), but never so wide that
        // fewer than about four cards fit across.
        _cardH = Math.Clamp(Math.Min(h - 70, ActualWidth * 0.42), 220, 520);
        _cardW = Math.Round(_cardH * 0.76);
        foreach (var c in _cards)
        {
            c.Root.Width = _cardW;
            c.Root.Height = _cardH;
        }
    }

    /// <summary>Puts every card where its distance from the centre says.</summary>
    private void Place()
    {
        if (_cards.Count == 0 || ActualWidth <= 0) return;
        var pos = Position;
        double cx = ActualWidth / 2, cy = ActualHeight / 2 - 10;

        for (var i = 0; i < _cards.Count; i++)
        {
            var c = _cards[i];
            var d = Distance(i, pos);
            var a = Math.Abs(d);
            if (a > 4.6)
            {
                c.Root.Visibility = Visibility.Collapsed;
                continue;
            }
            c.Root.Visibility = Visibility.Visible;

            var aa = Math.Min(a, 4.6);
            var scale = 1 - 0.14 * Math.Min(aa, 3.2);
            // Closer together the further out, so four cards fit either side.
            var x = Math.Sign(d) * _cardW * (0.9 * aa - 0.085 * aa * aa);
            var y = aa * _cardH * 0.03;

            c.Scale.ScaleX = c.Scale.ScaleY = scale;
            c.Skew.AngleY = Math.Clamp(d, -2.5, 2.5) * -3.2;   // lean in towards the centre
            c.Move.X = cx + x - _cardW / 2;
            c.Move.Y = cy + y - _cardH / 2;
            // Solid cards darkened with distance; only the outermost fade out at the edges.
            c.Shade.Opacity = Math.Clamp(0.24 * aa, 0, 0.82);
            c.Root.Opacity = Math.Clamp(4.6 - aa, 0, 1);
            Panel.SetZIndex(c.Root, 1000 - (int)(aa * 100));
        }

        var center = Wrap((int)Math.Round(pos));
        if (center != _center)
        {
            _center = center;
            for (var i = 0; i < _cards.Count; i++) Dress(_cards[i], i == center);
            CenterChanged?.Invoke(center);
        }
    }

    private void Dress(Card c, bool active)
    {
        var l = _look;
        Restroke(c.Plate, l.Brush(active ? l.Accent : l.Border), active ? 1.6 : 1);
        Restroke(c.IconPlate, l.Brush(active ? l.Accent : l.Border, active ? (byte)0xCC : (byte)0xFF), 1);
        c.Glyph.Foreground = l.Brush(active ? l.Accent : l.Text);
        c.ActiveTag.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        c.OpenButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        c.ViewButton.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        c.Root.Effect = active
            ? new DropShadowEffect { Color = l.Accent, BlurRadius = 34, ShadowDepth = 0, Opacity = 0.38 }
            : null;
    }

    /// <summary>The floor: a soft glow behind the centre card and an arc the cards stand on.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var l = _look;
        double cx = w / 2, cy = h / 2 - 10;

        var glow = new RadialGradientBrush(Color.FromArgb(0x2A, l.Accent.R, l.Accent.G, l.Accent.B), Color.FromArgb(0, l.Accent.R, l.Accent.G, l.Accent.B));
        glow.Freeze();
        dc.DrawEllipse(glow, null, new Point(cx, cy), _cardW * 1.25, _cardH * 0.62);

        // Two arcs under the deck, as in the mockup's floor line.
        var baseY = cy + _cardH / 2 + _cardH * 0.07;   // below the side cards, which sit lower
        for (var k = 0; k < 2; k++)
        {
            var rx = w * (0.47 - k * 0.05);
            var sag = 22 + k * 10;
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(new Point(cx - rx, baseY - sag * 0.2), false, false);
                g.QuadraticBezierTo(new Point(cx, baseY + sag * 1.6), new Point(cx + rx, baseY - sag * 0.2), true, false);
            }
            arc.Freeze();
            var pen = new Pen(l.Brush(l.Accent, k == 0 ? (byte)0x70 : (byte)0x30), k == 0 ? 1.2 : 1);
            dc.DrawGeometry(null, pen, arc);
        }
    }

    // ------------------------------------------------------------------ moving

    /// <summary>Glides to a card, the short way round the loop.</summary>
    public void GoTo(int index, bool animate = true)
    {
        if (_cards.Count == 0) return;
        var n = _cards.Count;
        // The copy of this card nearest to where the deck is now.
        var here = Position;
        var k = Wrap(index) + n * (int)Math.Round((here - Wrap(index)) / n);
        Glide(k, animate);
    }

    /// <summary>Moves by whole cards; past the last card it carries on with the first.</summary>
    public void Step(int delta) => Glide(_target + delta, true);

    private void Glide(int target, bool animate)
    {
        _target = target;
        if (!animate)
        {
            BeginAnimation(PositionProperty, null);
            Position = _target;
            return;
        }
        var anim = new DoubleAnimation(_target, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        BeginAnimation(PositionProperty, anim, HandoffBehavior.SnapshotAndReplace);
    }

    public void OpenCenter()
    {
        if (_cards.Count > 0) Opened?.Invoke(Wrap(_target));
    }

    /// <summary>Holds the deck still where it is (an animation may be running).</summary>
    private void Freeze()
    {
        var now = Position;
        BeginAnimation(PositionProperty, null);
        Position = now;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Wheel(-e.Delta);
        e.Handled = true;
    }

    /// <summary>
    /// Wheel or touchpad movement: one card per notch (120). A touchpad sends small amounts,
    /// so they are added up first. Positive moves right.
    /// </summary>
    public void Wheel(int delta)
    {
        // A change of direction starts the count again.
        if (Math.Sign(delta) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += delta;
        while (Math.Abs(_wheel) >= 120)
        {
            Step(Math.Sign(_wheel));
            _wheel -= Math.Sign(_wheel) * 120;
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        Freeze();
        _down = e.GetPosition(this);
        _downPosition = Position;
        _pressed = true;
        _dragging = false;
        _trail.Clear();
        _trail.Add((e.Timestamp, _down.X));
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed) return;
        var p = e.GetPosition(this);
        var dx = p.X - _down.X;
        if (!_dragging && Math.Abs(dx) > 6) _dragging = true;
        if (!_dragging) return;

        // No ends to stop at: the loop just keeps going.
        Position = _downPosition - dx / StepWidth;
        _trail.Add((e.Timestamp, p.X));
        if (_trail.Count > 6) _trail.RemoveAt(0);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();

        if (_dragging)
        {
            // A flick carries on a little in the same direction.
            double velocity = 0;   // pixels per millisecond
            if (_trail.Count >= 2)
            {
                var (t0, x0) = _trail[0];
                var (t1, x1) = _trail[^1];
                if (t1 > t0) velocity = (x1 - x0) / (t1 - t0);
            }
            var landing = Position - velocity * 140 / StepWidth;
            Glide((int)Math.Round(landing), true);
            e.Handled = true;
            return;
        }

        // A click: on the centre card it opens, on another card it brings that one in.
        if (CardAt(e.GetPosition(this)) is { } index)
        {
            if (index == Wrap((int)Math.Round(Position))) OpenCenter();
            else GoTo(index);
        }
        else
        {
            Glide((int)Math.Round(Position), true);
        }
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_pressed && _dragging) Glide((int)Math.Round(Position), true);
        _pressed = false;
    }

    private int? CardAt(Point p)
    {
        // Top-most first: the card in front wins where cards overlap.
        var hit = VisualTreeHelper.HitTest(this, p)?.VisualHit as DependencyObject;
        while (hit is not null && hit != this)
        {
            if (hit is Grid { Tag: int i } g && g.Parent == this) return i;
            hit = VisualTreeHelper.GetParent(hit);
        }
        return null;
    }
}

/// <summary>
/// The window's backdrop in the launcher style: a faint grid, topographic contour lines like
/// the Command Center's terrain map, corner brackets and (for the HUD looks) scanlines.
/// Drawn, not an image, so it is sharp at any size and takes the style's colours.
/// </summary>
public sealed class HudBackdrop : FrameworkElement
{
    private StyleLook _look = StyleLook.For("tactical", null);

    public void ApplyLook(StyleLook look)
    {
        _look = look;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var l = _look;

        // Depth: a little lighter towards the top.
        var shade = new LinearGradientBrush(
            Color.FromArgb(0x55, l.Surface.R, l.Surface.G, l.Surface.B), Color.FromArgb(0, l.Surface.R, l.Surface.G, l.Surface.B), 90);
        shade.Freeze();
        dc.DrawRectangle(shade, null, new Rect(0, 0, w, h * 0.6));

        // Grid.
        var gridPen = new Pen(l.Brush(l.Text, 0x08), 1);
        gridPen.Freeze();
        for (double x = 48; x < w; x += 48) dc.DrawLine(gridPen, new Point(x + 0.5, 0), new Point(x + 0.5, h));
        for (double y = 48; y < h; y += 48) dc.DrawLine(gridPen, new Point(0, y + 0.5), new Point(w, y + 0.5));

        // Terrain contours: rings of wobbly loops around a few fixed peaks.
        var contour = new Pen(l.Brush(l.Text, 0x0F), 1);
        contour.Freeze();
        var peaks = new (double X, double Y, double R, double Phase)[]
        {
            (0.12, 0.30, 0.20, 0.4), (0.86, 0.22, 0.17, 1.9), (0.72, 0.86, 0.22, 3.1), (0.24, 0.92, 0.14, 5.0),
        };
        foreach (var (px, py, pr, phase) in peaks)
        {
            for (var ring = 1; ring <= 8; ring++)
            {
                var r = Math.Min(w, h) * pr * ring / 6.0;
                var loop = new StreamGeometry();
                using (var g = loop.Open())
                {
                    const int n = 90;
                    for (var k = 0; k <= n; k++)
                    {
                        var t = k * Math.PI * 2 / n;
                        var wob = 1 + 0.16 * Math.Sin(3 * t + phase + ring * 0.35) + 0.07 * Math.Sin(5 * t - phase * 1.7);
                        var pt = new Point(px * w + Math.Cos(t) * r * wob * 1.35, py * h + Math.Sin(t) * r * wob);
                        if (k == 0) g.BeginFigure(pt, false, true);
                        else g.LineTo(pt, true, true);
                    }
                }
                loop.Freeze();
                dc.DrawGeometry(null, contour, loop);
            }
        }

        if (l.Scanlines)
            dc.DrawRectangle(l.ScanlineBrush(), null, new Rect(0, 0, w, h));

        // Corner brackets.
        var bracket = new Pen(l.Brush(l.Accent, 0x80), 1.5);
        bracket.Freeze();
        const double m = 10, len = 26;
        void Corner(double x, double y, double dx, double dy)
        {
            dc.DrawLine(bracket, new Point(x, y), new Point(x + dx * len, y));
            dc.DrawLine(bracket, new Point(x, y), new Point(x, y + dy * len));
        }
        Corner(m, m, 1, 1);
        Corner(w - m, m, -1, 1);
        Corner(m, h - m, 1, -1);
        Corner(w - m, h - m, -1, -1);
    }
}

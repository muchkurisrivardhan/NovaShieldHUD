using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Beacon.UI;

/// <summary>
/// Dresses a settings card (a Border with the "Card" style) in the launcher style without
/// touching the pages: a cut-corner plate behind its content, a short accent marker on the
/// top edge and a corner tick, all following the window's style resources live.
///
/// The Border keeps its own rounded background for Classic and Mono; for the framed looks that
/// background is transparent and the plate shows instead (CardFill/StrokeRound vs ...Cut, set
/// by SettingsWindow.ApplyLook). The plate sits under the Border's padding by a negative margin,
/// so it covers the whole card while the content keeps its place.
/// </summary>
public static class HudChrome
{
    public static readonly DependencyProperty CardProperty = DependencyProperty.RegisterAttached(
        "Card", typeof(bool), typeof(HudChrome), new PropertyMetadata(false, OnCard));

    public static bool GetCard(DependencyObject d) => (bool)d.GetValue(CardProperty);
    public static void SetCard(DependencyObject d, bool value) => d.SetValue(CardProperty, value);

    private const string Marker = "hud-chrome";

    private static void OnCard(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border || e.NewValue is not true) return;        // A style applies while XAML is still filling the card in; wrap once it has its content.
        if (border.IsInitialized) Wrap(border);
        else border.Initialized += (_, _) => Wrap(border);
    }

    private static void Wrap(Border border)
    {
        // Already wrapped, or nothing to wrap yet. (A card made in code must get its content
        // before its style; see SettingsWindow.Card.)
        if (border.Child is null or Grid { Tag: Marker }) return;

        var child = border.Child;
        border.Child = null;
        var p = border.Padding;
        var outside = new Thickness(-p.Left - 1, -p.Top - 1, -p.Right - 1, -p.Bottom - 1);

        var plate = new ChamferPlate { Margin = outside, IsHitTestVisible = false };
        plate.SetResourceReference(ChamferPlate.FillProperty, "CardFillCut");
        plate.SetResourceReference(ChamferPlate.StrokeProperty, "CardStrokeCut");
        plate.SetResourceReference(ChamferPlate.CutTopLeftProperty, "CardCut");
        plate.SetResourceReference(ChamferPlate.CutBottomRightProperty, "CardCut");

        // Accent marker along the top edge, just past the cut corner.
        var mark = new Rectangle
        {
            Width = 34, Height = 2, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(-p.Left + 22, -p.Top - 1, 0, 0),
        };
        mark.SetResourceReference(Shape.FillProperty, "Accent");

        // A small L in the top-right corner, which the plate doesn't cut.
        var tick = new Path
        {
            Data = System.Windows.Media.Geometry.Parse("M0,0 L10,0 L10,10"), StrokeThickness = 1.4,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -p.Top + 5, -p.Right + 5, 0), IsHitTestVisible = false, Opacity = 0.7,
        };
        tick.SetResourceReference(Shape.StrokeProperty, "Accent");

        var grid = new Grid { Tag = Marker };
        grid.Children.Add(plate);
        grid.Children.Add(child);
        grid.Children.Add(mark);
        grid.Children.Add(tick);
        border.Child = grid;
    }
}

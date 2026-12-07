using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Beacon.LocalAi;

namespace Beacon.UI;

/// <summary>
/// The Brain page's "On this PC" tab: the free models that run offline, each with its size,
/// what it needs, its status and its own download (checked against the pinned SHA-256),
/// use and remove buttons, and the technical details folded away underneath.
/// </summary>
public partial class SettingsWindow
{
    private CancellationTokenSource? _localDownloadCts;
    private string? _downloadingId;
    private double _downloadProgress;
    private string _localMessage = "";
    private bool _showLocalDetails;

    private void BuildLocalTab()
    {
        BrainLocalTab.Children.Clear();
        var models = LocalModels.All;
        var ready = models.Count(LocalModels.IsDownloaded);
        var usedGb = models.Where(LocalModels.IsDownloaded).Sum(m => m.SizeBytes) / 1024d / 1024d / 1024d;

        // Banner: why local, and what's on the disk.
        var banner = new Grid();
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lockGlyph = new TextBlock { Text = "", FontSize = 24, Margin = new Thickness(0, 2, 18, 0), VerticalAlignment = VerticalAlignment.Top };
        lockGlyph.SetResourceReference(TextBlock.FontFamilyProperty, "GlyphFont");
        lockGlyph.SetResourceReference(TextBlock.ForegroundProperty, "Success");
        banner.Children.Add(lockGlyph);
        var about = new StackPanel();
        about.Children.Add(Head("FREE & PRIVATE AI ON THIS PC", 16));
        var why = Txt("Download a model once and use it any time, even with Wi-Fi off. Nothing you type ever leaves this PC.", 12.5, "TextSecondary");
        why.Margin = new Thickness(0, 4, 0, 0);
        about.Children.Add(why);
        Grid.SetColumn(about, 1);
        banner.Children.Add(about);
        var disk = new StackPanel { Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var used = Mono($"{usedGb:N1} GB USED", 13, "TextPrimary");
        used.HorizontalAlignment = HorizontalAlignment.Right;
        disk.Children.Add(used);
        var count = Mono($"{ready} OF {models.Length} READY", 11, ready > 0 ? "Success" : "TextTertiary");
        count.HorizontalAlignment = HorizontalAlignment.Right;
        count.Margin = new Thickness(0, 3, 0, 0);
        disk.Children.Add(count);
        Grid.SetColumn(disk, 2);
        banner.Children.Add(disk);
        BrainLocalTab.Children.Add(Card(banner));

        // One row per model.
        var list = new StackPanel();
        for (var i = 0; i < models.Length; i++)
        {
            if (i > 0) list.Children.Add(Divider());
            list.Children.Add(LocalRow(models[i]));
        }
        if (_localMessage.Length > 0)
        {
            list.Children.Add(Divider());
            list.Children.Add(Txt(_localMessage, 12, "TextSecondary"));
        }
        BrainLocalTab.Children.Add(Card(list));

        // Technical details, folded away.
        var details = new StackPanel();
        var toggle = Btn((_showLocalDetails ? "▾  " : "▸  ") + "TECHNICAL, VERIFICATION & LICENCE DETAILS", () => { _showLocalDetails = !_showLocalDetails; BuildLocalTab(); });
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        details.Children.Add(toggle);
        if (_showLocalDetails)
        {
            foreach (var m in models)
            {
                var block = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                block.Children.Add(Head(CleanName(m.Label), 14));
                block.Children.Add(Detail("LICENCE", m.Licence));
                block.Children.Add(Detail("SOURCE", new Uri(m.Url).Host + "  ·  " + m.FileName));
                block.Children.Add(Detail("SHA-256", m.Sha256));
                details.Children.Add(block);
            }
            var how = Txt($"Free, openly licensed models, downloaded once and checked against the SHA-256 above. They run on your CPU through llama.cpp. Stored in {LocalModels.Directory}.", 11.5, "TextTertiary");
            how.Margin = new Thickness(0, 12, 0, 0);
            details.Children.Add(how);
        }
        BrainLocalTab.Children.Add(Card(details));
    }

    private FrameworkElement Detail(string label, string value)
    {
        var line = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var name = Mono(label, 10.5, "TextTertiary");
        name.Width = 80;
        line.Children.Add(name);
        var text = Mono(value, 11, "TextSecondary");
        text.TextWrapping = TextWrapping.Wrap;
        line.Children.Add(text);
        return line;
    }

    /// <summary>A model: name, badge and size; what it's for; status (or progress); actions.</summary>
    private FrameworkElement LocalRow(LocalModel m)
    {
        var downloaded = LocalModels.IsDownloaded(m);
        var downloading = _downloadingId == m.Id;
        var option = AllBrainOptions().First(o => o.Kind == "local" && o.Model == m.Id);
        var active = IsChosen(option);

        var row = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        var head = new WrapPanel();
        head.Children.Add(Head(CleanName(m.Label), 16));
        head.Children.Add(Badge(option.Badge, option.Badge == "RECOMMENDED" ? "Accent" : "TextSecondary"));
        var size = Mono("  ·  " + m.SizeLabel, 11, "TextTertiary");
        size.VerticalAlignment = VerticalAlignment.Center;
        size.Margin = new Thickness(6, 0, 0, 0);
        head.Children.Add(size);
        row.Children.Add(head);
        var note = Txt(m.Note.StartsWith("Recommended. ", StringComparison.Ordinal) ? m.Note[13..] : m.Note, 12.5, "TextSecondary");
        note.Margin = new Thickness(0, 5, 0, 6);
        row.Children.Add(note);

        if (downloading)
        {
            // Progress: a track with an accent fill in the style's corners.
            var track = new Grid { Height = 6, Margin = new Thickness(0, 2, 0, 6), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left, Width = 460 };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, _downloadProgress), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1 - _downloadProgress), GridUnitType.Star) });
            var back = new Rectangle();
            back.SetResourceReference(Shape.FillProperty, "FieldBg");
            Grid.SetColumnSpan(back, 2);
            track.Children.Add(back);
            var fill = new Rectangle();
            fill.SetResourceReference(Shape.FillProperty, "Accent");
            track.Children.Add(fill);
            row.Children.Add(track);
            row.Children.Add(Mono($"DOWNLOADING  {_downloadProgress:P0}  OF  {m.SizeLabel}", 11, "Accent"));
        }
        else
        {
            var status = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(Shape.FillProperty, downloaded ? "Success" : "TextTertiary");
            status.Children.Add(dot);
            status.Children.Add(Mono(downloaded ? "DOWNLOADED AND READY" : "NOT DOWNLOADED YET", 11, downloaded ? "Success" : "TextTertiary"));
            row.Children.Add(status);
        }

        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (downloading)
            actions.Children.Add(Btn("CANCEL", () => _localDownloadCts?.Cancel()));
        else if (downloaded)
        {
            if (active)
            {
                var on = Mono("●  ACTIVE BRAIN", 12, "Accent");
                on.VerticalAlignment = VerticalAlignment.Center;
                on.Margin = new Thickness(0, 0, 16, 6);
                actions.Children.Add(on);
            }
            else actions.Children.Add(Btn("USE MODEL", () => SelectBrain(option), primary: true));
            actions.Children.Add(Btn("REMOVE", () => RemoveLocal(m)));
        }
        else
        {
            var get = Btn($"DOWNLOAD  ({m.SizeLabel})", () => _ = DownloadLocalAsync(m), primary: true);
            get.IsEnabled = _downloadingId is null;   // one at a time
            actions.Children.Add(get);
        }
        row.Children.Add(actions);
        return row;
    }

    private void RemoveLocal(LocalModel model)
    {
        try { LocalModels.Delete(model); _localMessage = $"Removed {CleanName(model.Label)} from this PC."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _localMessage = "Couldn't remove it (in use?). Try again in a few minutes.";
        }
        RefreshBrain();
    }

    private async Task DownloadLocalAsync(LocalModel model)
    {
        if (_downloadingId is not null) return;
        _localDownloadCts = new CancellationTokenSource();
        _downloadingId = model.Id;
        _downloadProgress = 0;
        _localMessage = "";
        BuildLocalTab();

        // Redraw at each whole percent, not at every chunk.
        var shown = -1;
        var progress = new Progress<double>(p =>
        {
            _downloadProgress = p;
            var percent = (int)(p * 100);
            if (percent == shown) return;
            shown = percent;
            BuildLocalTab();
        });
        try
        {
            await LocalModels.DownloadAsync(model, progress, _localDownloadCts.Token);
            _settings.LocalModel = model.Id;   // the one just fetched is the one to use
            _settings.Save();
            _localMessage = $"{CleanName(model.Label)} is downloaded and ready.";
        }
        catch (OperationCanceledException)
        {
            _localMessage = "Download cancelled.";
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _localMessage = "Download failed: " + e.Message;
        }
        finally
        {
            _localDownloadCts = null;
            _downloadingId = null;
            RefreshBrain();
        }
    }
}

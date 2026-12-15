using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace Beacon.Drive;

/// <summary>One element the model can point at by its number.</summary>
public sealed record UiaNode(int Id, AutomationElement Element, string Name, string ControlType, Rect Bounds,
    bool CanInvoke, bool CanSetValue, bool CanToggle, bool CanSelect);

/// <summary>
/// BETA. A compact text picture of the foreground window, read through Windows UI Automation:
/// every visible element's control type, name and on-screen rectangle, numbered so the model can
/// say "click 12". No screenshot is taken; only this text leaves the PC (to the user's own brain).
/// </summary>
public sealed class UiaSnapshot
{
    public const int MaxElements = 250;
    const int MaxDepth = 30;
    static readonly TimeSpan Budget = TimeSpan.FromSeconds(4);

    public IReadOnlyDictionary<int, UiaNode> Nodes { get; }
    public string Text { get; }
    public string WindowTitle { get; }
    public bool Truncated { get; }

    UiaSnapshot(Dictionary<int, UiaNode> nodes, string text, string title, bool truncated)
    {
        Nodes = nodes; Text = text; WindowTitle = title; Truncated = truncated;
    }

    /// <summary>Reads the window's tree. Call off the UI thread: UIA calls can block for a while.</summary>
    public static UiaSnapshot Take(IntPtr hwnd, CancellationToken ct)
    {
        var root = AutomationElement.FromHandle(hwnd);
        var nodes = new Dictionary<int, UiaNode>();
        var sb = new StringBuilder();
        var clock = Stopwatch.StartNew();
        var truncated = false;
        var walker = TreeWalker.ControlViewWalker;
        string title;
        try { title = root.Current.Name ?? ""; } catch (ElementNotAvailableException) { title = ""; }

        void Visit(AutomationElement element, int depth)
        {
            if (ct.IsCancellationRequested) return;
            if (nodes.Count >= MaxElements || clock.Elapsed > Budget || depth > MaxDepth) { truncated = true; return; }

            AutomationElement.AutomationElementInformation info;
            try { info = element.Current; }
            catch (ElementNotAvailableException) { return; }

            var offscreen = info.IsOffscreen;
            var rect = info.BoundingRectangle;
            var show = !offscreen && !rect.IsEmpty && rect.Width > 0 && rect.Height > 0;
            var childDepth = depth;

            if (show)
            {
                var type = info.ControlType?.ProgrammaticName?.Replace("ControlType.", "") ?? "Unknown";
                var name = Clean(info.Name);
                // Unnamed layout containers say nothing useful; their children still get listed.
                var boring = name.Length == 0 && type is "Pane" or "Group" or "Custom" or "Unknown";
                if (!boring)
                {
                    var id = nodes.Count + 1;
                    bool Has(AutomationPattern p) { try { return element.TryGetCurrentPattern(p, out _); } catch { return false; } }
                    var invoke = Has(InvokePattern.Pattern);
                    var value = Has(ValuePattern.Pattern);
                    var toggle = Has(TogglePattern.Pattern);
                    var select = Has(SelectionItemPattern.Pattern);
                    nodes[id] = new UiaNode(id, element, name, type, rect, invoke, value, toggle, select);

                    sb.Append(' ', Math.Min(depth, 12) * 2)
                      .Append('[').Append(id).Append("] ").Append(type);
                    if (name.Length > 0) sb.Append(" \"").Append(name).Append('"');
                    if (value)
                    {
                        try
                        {
                            var v = Clean(((ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern)).Current.Value);
                            if (v.Length > 0) sb.Append(" value=\"").Append(v.Length > 60 ? v[..57] + "..." : v).Append('"');
                        }
                        catch { /* some providers refuse; the name is enough */ }
                    }
                    if (!info.IsEnabled) sb.Append(" disabled");
                    sb.Append(" @").Append((int)rect.X).Append(',').Append((int)rect.Y)
                      .Append(' ').Append((int)rect.Width).Append('x').Append((int)rect.Height);
                    var verbs = new List<string>();
                    if (invoke) verbs.Add("invoke");
                    if (value) verbs.Add("setvalue");
                    if (toggle) verbs.Add("toggle");
                    if (select) verbs.Add("select");
                    if (verbs.Count > 0) sb.Append(" {").Append(string.Join(',', verbs)).Append('}');
                    sb.Append('\n');
                    childDepth = depth + 1;
                }
            }

            // An offscreen element can still hold onscreen children (e.g. scrolled panes), so keep walking.
            AutomationElement? child;
            try { child = walker.GetFirstChild(element); } catch (ElementNotAvailableException) { return; }
            while (child is not null)
            {
                Visit(child, childDepth);
                if (truncated || ct.IsCancellationRequested) return;
                try { child = walker.GetNextSibling(child); } catch (ElementNotAvailableException) { return; }
            }
        }

        Visit(root, 0);
        ct.ThrowIfCancellationRequested();
        if (truncated) sb.Append($"(list cut at {nodes.Count} elements; scroll or narrow the window to see more)\n");
        return new UiaSnapshot(nodes, sb.ToString(), title, truncated);
    }

    static string Clean(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace('\r', ' ').Replace('\n', ' ').Replace('"', '\'').Trim();
        return s.Length > 80 ? s[..77] + "..." : s;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PcTvConsoleBridge.Core.Search;
using static PcTvConsoleBridge.Core.Localization;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// Global fuzzy search over every setting: typing lists matching settings from all pages (titles, labels, hints,
/// dropdown choices — the texts as shown, so it works in any language), forgiving typos. Enter or a click opens the
/// page and lights up the setting; the page list shows how many hits each page has. Ctrl+F jumps to the box, Esc clears.
/// </summary>
internal sealed partial class SettingsWindow
{
    private const int MaxResults = 14;
    private List<SearchEntry>? _searchIndex;
    private string _query = "";
    private string _section = "";
    private readonly DispatcherTimer _highlightTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private TextBlock? _highlighted;
    private Button? _firstResult;

    /// <summary>One searchable text: where it is, and whether it's a hint (ranked lower than labels and titles).</summary>
    private sealed record SearchEntry(string Page, string Section, string Text, bool IsHint);

    private sealed record SearchHit(SearchEntry Entry, int Score);

    private void SetUpSearch()
    {
        SearchBox.TextChanged += (_, _) =>
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            string before = _query;
            _query = SearchBox.Text.Trim();
            if (Searching)
            {
                ShowResults();
            }
            else if (before.Length > 0)
            {
                ShowPage(_current);
            }
        };
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && SearchBox.Text.Length > 0)
            {
                SearchBox.Text = "";
                e.Handled = true;   // the first Escape clears the search, the next closes the window
            }
            else if (e.Key == Key.Enter && Hits().FirstOrDefault() is SearchHit best)
            {
                OpenHit(best.Entry);
                e.Handled = true;
            }
            else if (e.Key == Key.Down && _firstResult is not null)
            {
                _firstResult.Focus();
                e.Handled = true;
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
        };
        _highlightTimer.Tick += (_, _) => ClearHighlight();
        // The index (every page built once, offscreen) is made when the search box gets the focus, once the window is
        // idle: opening Settings stays fast, and the first letter typed doesn't wait for it.
        SearchBox.GotKeyboardFocus += (_, _) =>
        {
            if (_searchIndex is null)
            {
                Dispatcher.BeginInvoke(() => _searchIndex ??= BuildIndex(), DispatcherPriority.ApplicationIdle);
            }
        };
    }

    private bool Searching => _query.Length > 0;

    /// <summary>Best matches first; a hint counts less than a label, and each text once per page.</summary>
    private List<SearchHit> Hits()
    {
        if (!Searching)
        {
            return [];
        }
        _searchIndex ??= BuildIndex();
        var hits = new List<SearchHit>();
        foreach (SearchEntry e in _searchIndex)
        {
            int? score = FuzzySearch.Score(_query, e.Text);
            int? sectionScore = FuzzySearch.Score(_query, e.Section);
            if (score is int s)
            {
                hits.Add(new SearchHit(e, e.IsHint ? s * 6 / 10 : s));
            }
            else if (sectionScore is int ss && !e.IsHint && e.Text != e.Section)
            {
                hits.Add(new SearchHit(e, ss / 5));   // a row inside a matching section, after direct matches
            }
        }
        return [.. hits.OrderByDescending(h => h.Score).DistinctBy(h => (h.Entry.Page, h.Entry.Text))];
    }

    private int HitCount(SettingsPage p) => Searching ? Hits().Count(h => h.Entry.Page == p.Name && h.Score >= 150) : 0;

    /// <summary>The results list, in place of the page.</summary>
    private void ShowResults()
    {
        List<SearchHit> hits = [.. Hits().Where(h => h.Score >= 150).Take(MaxResults)];
        var kit = new UiKit(this);
        var list = new StackPanel();
        list.Children.Add(new TextBlock
        {
            Text = hits.Count == 0 ? Tr("No setting matches “{0}”.", _query) : Tr("Settings matching “{0}”", _query),
            Style = (Style)FindResource("Muted"), Margin = new Thickness(0, 4, 0, 10),
        });
        _firstResult = null;
        foreach (SearchHit h in hits)
        {
            var body = new StackPanel();
            body.Children.Add(new TextBlock
            {
                Text = Shorten(h.Entry.Text), Style = (Style)FindResource(h.Entry.IsHint ? "Muted" : "Body"),
                FontWeight = h.Entry.IsHint ? FontWeights.Normal : FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            });
            bool showSection = h.Entry.Section.Length > 0 && h.Entry.Section != h.Entry.Text &&
                               !string.Equals(h.Entry.Section, Tr(h.Entry.Page), StringComparison.OrdinalIgnoreCase);
            body.Children.Add(kit.Muted(Tr(h.Entry.Page) + (showSection ? "  ›  " + h.Entry.Section : ""),
                11, new Thickness(0, 2, 0, 0)));
            var b = new Button
            {
                Content = body, Style = (Style)FindResource("MenuRow"), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 2),
            };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{h.Entry.Text}, {h.Entry.Page}");
            SearchEntry entry = h.Entry;
            b.Click += (_, _) => OpenHit(entry);
            _firstResult ??= b;
            list.Children.Add(b);
        }
        if (hits.Count == 0)
        {
            list.Children.Add(kit.Muted("Try another word, or fewer letters.", 12));
        }
        ProblemHost.Content = null;
        PageHost.Content = list;
        Scroll.ScrollToTop();
        BuildNav();
    }

    private static string Shorten(string s) => s.Length <= 140 ? s : s[..137].TrimEnd() + "…";

    /// <summary>A page clicked in the list while searching: its best hit.</summary>
    private void OpenPageFromSearch(string page)
    {
        if (Hits().FirstOrDefault(h => h.Entry.Page == page) is SearchHit best)
        {
            OpenHit(best.Entry);
        }
        else
        {
            SearchBox.Text = "";
            ShowPage(page);
        }
    }

    /// <summary>Opens the setting's page and lights up its text for a moment.</summary>
    private void OpenHit(SearchEntry entry)
    {
        SearchBox.Text = "";   // leaves search mode
        ShowPage(entry.Page);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (FindText(PageHost.Content as DependencyObject, entry.Text) is not TextBlock hit)
            {
                return;
            }
            ClearHighlight();
            _highlighted = hit;
            Color accent = ((SolidColorBrush)FindResource("AccentBrush")).Color;
            hit.Background = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
            hit.BringIntoView();
            _highlightTimer.Stop();
            _highlightTimer.Start();
        });
    }

    /// <summary>Builds every page once, offscreen, and keeps the texts it shows with their section.</summary>
    private List<SearchEntry> BuildIndex()
    {
        var index = new List<SearchEntry>();
        foreach (SettingsPage p in _pages)
        {
            try
            {
                UIElement content = p.Create();
                (content as Pages.SettingsPageBase)?.EnsureBuilt();
                _section = "";
                Collect(p.Name, content, index);
            }
#pragma warning disable CA1031 // a page that can't be built offscreen is just not searchable
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }
        return index;
    }

    private void Collect(string page, object node, List<SearchEntry> index)
    {
        switch (node)
        {
            case ToastCard:
                return;   // the notification previews on Appearance
            case TextBlock t when t.Text.Trim().Length > 2:
                string text = Unspace(t.Text.Trim());
                bool heading = t.Style == (Style)FindResource("Heading") || (t.FontSize >= 14 && t.FontWeight == FontWeights.SemiBold);
                if (heading)
                {
                    _section = text;
                }
                bool hint = t.Style == (Style)FindResource("Muted") || ReferenceEquals(t.Foreground, FindResource("MutedTextBrush"));
                index.Add(new SearchEntry(page, _section, text, hint && !heading));
                break;
            case ComboBoxItem { Content: string s } when s.Length > 2:
                index.Add(new SearchEntry(page, _section, s, IsHint: true));
                break;
            case string:
                return;
        }
        if (node is DependencyObject d)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(d))
            {
                Collect(page, child, index);
            }
        }
    }

    /// <summary>A heading spaced with thin spaces (<see cref="Text.Spaced"/>) back to plain words: "Notification size".</summary>
    private static string Unspace(string s)
    {
        if (!s.Contains('\u2009', StringComparison.Ordinal))
        {
            return s;
        }
        string plain = s.Replace("\u2009 \u2009", " ", StringComparison.Ordinal).Replace("\u2009", "", StringComparison.Ordinal).ToLowerInvariant();
        return plain.Length == 0 ? plain : char.ToUpperInvariant(plain[0]) + plain[1..];
    }

    private static TextBlock? FindText(DependencyObject? node, string text)
    {
        if (node is null)
        {
            return null;
        }
        if (node is TextBlock t && Unspace(t.Text.Trim()) == text)
        {
            return t;
        }
        foreach (object child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject d && FindText(d, text) is TextBlock found)
            {
                return found;
            }
        }
        return null;
    }

    private void ClearHighlight()
    {
        _highlightTimer.Stop();
        if (_highlighted is not null)
        {
            _highlighted.Background = null;
            _highlighted = null;
        }
    }
}

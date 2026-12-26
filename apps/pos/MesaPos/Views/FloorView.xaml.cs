// MESA POS — floor plan: table grid + live ticket composer
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MesaPos.Data;
using MenuItem = MesaPos.Data.MenuItem;

namespace MesaPos.Views;

public partial class FloorView : UserControl
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const decimal ServiceCharge = 0.10m;

    private List<MenuCategory> _categories = new();
    private List<MenuItem> _items = new();
    private Dictionary<string, DiningTable> _tables = new();
    private Dictionary<string, List<Order>> _ordersByTable = new();
    private Dictionary<string, int> _ticket = new();   // menu_item_id -> qty
    private readonly Dictionary<string, MenuItem> _ticketItemLookup = new();
    private DiningTable? _selected;

    public event Action? SendRequested;

    public FloorView()
    {
        InitializeComponent();
        SendButton.Click += (_, _) => SendRequested?.Invoke();
    }

    public DiningTable? SelectedTable => _selected;
    public string? NotesText => string.IsNullOrWhiteSpace(NotesBox.Text) ? null : NotesBox.Text.Trim();

    public IReadOnlyList<TicketLine> CurrentTicket =>
        _ticket.Keys
            .Select(id => _ticketItemLookup.TryGetValue(id, out var item)
                ? new TicketLine(id, item!.Name, item.Price, _ticket[id])
                : null)
            .Where(l => l is not null)
            .Cast<TicketLine>()
            .ToList();

    public decimal TicketSubtotal => CurrentTicket.Sum(l => l.LineTotal);

    // ================= data in / refresh =================

    public void SetFloorData(IEnumerable<DiningTable> tables, IEnumerable<Order> liveOrders)
    {
        _tables = tables.ToDictionary(t => t.Id);
        _ordersByTable = liveOrders
            .Where(o => o.TableId is not null)
            .GroupBy(o => o.TableId!)
            .ToDictionary(g => g.Key, g => g.ToList());

        int columns = Math.Max(3, (int)Math.Ceiling(Math.Sqrt(_tables.Count)));
        TableGrid.Columns = columns;
        RebuildTables();
        RebuildMenu();
        RebuildTicketLines();
        UpdateHeader();
        UpdateTotals();
        int free = _tables.Count - _ordersByTable.Count;
        FreeCountText.Text = _tables.Count > 0 ? $"{free} of {_tables.Count} tables free" : "No tables configured";
    }

    public void SetMenu(List<MenuCategory> categories, List<MenuItem> items)
    {
        _categories = categories;
        _items = items;
        RebuildMenu();
    }

    // ================= tables =================

    private void RebuildTables()
    {
        TableGrid.Children.Clear();
        foreach (DiningTable table in _tables.Values.OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            _ordersByTable.TryGetValue(table.Id, out var live);
            TableGrid.Children.Add(BuildTableCard(table, live, table.Id == _selected?.Id));
        }
    }

    private Border BuildTableCard(DiningTable table, List<Order>? liveOrders, bool selected)
    {
        bool inUse = liveOrders is { Count: > 0 };
        decimal total = liveOrders?.Sum(o => o.Total) ?? 0m;
        int items = liveOrders?.Sum(o => o.Items.Sum(i => i.Qty)) ?? 0;

        var name = new TextBlock
        {
            Text = table.Name,
            FontFamily = UiFont,
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("B.Text"),
        };
        var seats = new TextBlock
        {
            Text = $"{table.Seats} seats",
            FontFamily = UiFont,
            FontSize = 12,
            Foreground = Brush("B.Sub"),
            Margin = new Thickness(0, 2, 0, 0),
        };
        var status = new TextBlock
        {
            Text = inUse ? $"{items} items · ${total.ToString("0.00", Inv)}" : "Free",
            FontFamily = UiFont,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = inUse ? Brush("B.Ember") : Brush("B.Ok"),
            Margin = new Thickness(0, 10, 0, 0),
        };

        var card = new Border
        {
            Style = (Style)Application.Current.Resources["Card"],
            Margin = new Thickness(8),
            Width = 170,
            Height = 116,
            Background = inUse ? Brush("B.SurfaceHi") : Brush("B.Surface"),
            BorderBrush = selected ? Brush("B.Ember") : Brush("B.Line"),
            BorderThickness = new Thickness(selected ? 2 : 1),
            Cursor = Cursors.Hand,
        };
        card.Child = new StackPanel { Margin = new Thickness(0) };
        ((StackPanel)card.Child!).Children.Add(name);
        ((StackPanel)card.Child!).Children.Add(seats);
        ((StackPanel)card.Child!).Children.Add(status);

        card.MouseLeftButtonDown += (_, _) => TableClicked?.Invoke(table);
        return card;
    }

    public event Action<DiningTable>? TableClicked;

    // ================= menu =================

    private void RebuildMenu()
    {
        MenuPanel.Children.Clear();
        foreach (MenuCategory cat in _categories)
        {
            var catTitle = new TextBlock
            {
                Text = cat.Name,
                FontFamily = UiFont,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = Brush("B.Sub"),
                Margin = new Thickness(10, 8, 10, 4),
            };
            MenuPanel.Children.Add(catTitle);

            foreach (MenuItem item in _items.Where(i => i.CategoryId == cat.Id))
                MenuPanel.Children.Add(BuildMenuItemRow(item));
        }
    }

    private UIElement BuildMenuItemRow(MenuItem item)
    {
        _ticket.TryGetValue(item.Id, out int qty);
        var row = new Border
        {
            Background = Brushes.Transparent,
            Margin = new Thickness(4, 2, 4, 2),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 4, 8, 4),
            Cursor = Cursors.Hand,
        };

        var name = new TextBlock
        {
            Text = item.Name,
            FontFamily = UiFont,
            FontSize = 14,
            Foreground = item.Available ? Brush("B.Text") : Brush("B.Sub"),
        };
        var price = new TextBlock
        {
            Text = $"${item.Price.ToString("0.00", Inv)}",
            FontFamily = UiFont,
            FontSize = 13,
            Foreground = Brush("B.Sub"),
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 1, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new TextBlock
        {
            Text = qty > 0 ? $"×{qty}" : "+",
            FontFamily = UiFont,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = qty > 0 ? Brush("B.Ember") : Brush("B.Ok"),
            Width = 26,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(name, 0); Grid.SetColumn(price, 1); Grid.SetColumn(badge, 2);
        grid.Children.Add(name); grid.Children.Add(price); grid.Children.Add(badge);
        row.Child = grid;

        row.MouseLeftButtonDown += (_, _) =>
        {
            if (!item.Available)
            {
                // unavailable: shake feedback, no add
                ShakeRow(row);
                return;
            }
            _ticket[item.Id] = _ticket.TryGetValue(item.Id, out int q) ? q + 1 : 1;
            if (!_ticketItemLookup.ContainsKey(item.Id)) _ticketItemLookup[item.Id] = item;
            RefreshItemBadges();
            AddTicketLine(item);
            UpdateTotals();
        };
        row.Tag = item.Id;
        return row;
    }

    private void RefreshItemBadges()
    {
        // Cheap: rebuild menu rows (they carry the live badges).
        RebuildMenu();
    }

    // ================= ticket =================

    private void AddTicketLine(MenuItem item)
    {
        // RebuildTicketLines animates only the newly-appeared line.
        RebuildTicketLines();
        RefreshItemBadges();
        UpdateTotals();
    }

    private Border BuildTicketLine(MenuItem item, int qty)
    {
        var label = new TextBlock
        {
            Text = $"{qty} ×  {item.Name}",
            FontFamily = UiFont,
            FontSize = 14,
            Foreground = Brush("B.Text"),
        };
        var total = new TextBlock
        {
            Text = $"${(item.Price * qty).ToString("0.00", Inv)}",
            FontFamily = UiFont,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("B.Ember"),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var remove = new TextBlock
        {
            Text = "×",
            FontFamily = UiFont,
            FontSize = 14,
            Foreground = Brush("B.Sub"),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 0),
        };

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(label, 0); Grid.SetColumn(total, 1); Grid.SetColumn(remove, 2);
        grid.Children.Add(label); grid.Children.Add(total); grid.Children.Add(remove);

        var border = new Border
        {
            Background = Brushes.Transparent,
            Child = grid,
            Tag = item.Id,
        };

        remove.MouseLeftButtonDown += (_, _) =>
        {
            _ticket.Remove(item.Id);
            RebuildTicketLines();
            RefreshItemBadges();
            UpdateTotals();
        };
        return border;
    }

    private void RebuildTicketLines()
    {
        var existing = TicketLinesPanel.Children
            .Cast<Border>()
            .Select(b => b.Tag as string)
            .ToHashSet(StringComparer.Ordinal);

        TicketLinesPanel.Children.Clear();
        foreach (MenuItem item in _items.OrderBy(i => i.Name, StringComparer.Ordinal))
        {
            if (!_ticket.TryGetValue(item.Id, out int qty)) continue;
            var line = BuildTicketLine(item, qty);
            if (!existing.Contains(item.Id)) AnimateIn(line);
            TicketLinesPanel.Children.Add(line);
        }
        SendButton.IsEnabled = _selected is not null && _ticket.Count > 0;
    }

    public void ClearTicket()
    {
        _ticket.Clear();
        _ticketItemLookup.Clear();
        NotesBox.Text = "";
        RebuildTicketLines();
        RefreshItemBadges();
        UpdateTotals();
    }

    private void UpdateHeader()
    {
        if (_selected is null)
        {
            TableTitle.Text = "Select a table";
            TableSub.Text = "Tap a table on the floor to open its ticket";
            return;
        }
        _ordersByTable.TryGetValue(_selected.Id, out var live);
        TableTitle.Text = _selected.Name;
        TableSub.Text = live is { Count: > 0 }
            ? $"In use · {live.Sum(o => o.Items.Sum(i => i.Qty))} items · ${live.Sum(o => o.Total).ToString("0.00", Inv)}"
            : "Open — start a ticket";
    }

    private void UpdateTotals()
    {
        decimal sub = TicketSubtotal;
        decimal svc = Math.Round(sub * ServiceCharge, 2, MidpointRounding.AwayFromZero);
        SubtotalText.Text = $"${sub.ToString("0.00", Inv)}";
        ServiceText.Text = $"${svc.ToString("0.00", Inv)}";
        TotalText.Text = $"${(sub + svc).ToString("0.00", Inv)}";
    }

    public void UpdateSelection()
    {
        UpdateHeader();
        RebuildTables();
        RebuildTicketLines();
    }

    public void SelectTable(DiningTable table)
    {
        _selected = table;
        UpdateSelection();
    }

    public void SetSendBusy(bool busy)
    {
        SendButton.IsEnabled = !busy && _selected is not null && _ticket.Count > 0;
        SendButton.Content = busy ? "Sending…" : "Send to kitchen";
    }

    public void SetStatusLine(string text, bool isError)
    {
        StatusLineText.Text = text;
        StatusLineText.Foreground = isError ? Brush("B.Err") : Brush("B.Ok");
    }

    // ================= micro-motion helpers =================

    private static void AnimateIn(UIElement el)
    {
        var t = new TranslateTransform { X = 14 };
        el.RenderTransform = t;
        el.Opacity = 0;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300));
        var slide = new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(300))
        {
            EasingFunction = ease,
        };
        el.BeginAnimation(OpacityProperty, fade);
        t.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private static void ShakeRow(UIElement el)
    {
        var t = el.RenderTransform as TranslateTransform ?? new TranslateTransform();
        if (el.RenderTransform is not TranslateTransform) el.RenderTransform = t;

        var shake = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(300),
        };
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(-6, KeyTime.FromPercent(0.25)));
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(6, KeyTime.FromPercent(0.5)));
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1.0)));
        t.BeginAnimation(TranslateTransform.XProperty, shake);
    }

    private static readonly FontFamily UiFont = new("Segoe UI");
    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}

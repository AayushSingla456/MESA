// MESA POS — kitchen queue: pending → preparing → ready, with elapsed clocks
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MesaPos.Data;

namespace MesaPos.Views;

public partial class KitchenView : UserControl
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly HashSet<string> _knownIds = new();
    private readonly Dictionary<string, TextBlock> _elapsedLabels = new();
    private readonly Dictionary<string, DateTime> _createdAtUtc = new();
    private readonly DispatcherTimer _clock;
    private Dictionary<string, DiningTable> _tables = new();

    /// <summary>Raised when a ticket's status should advance. (orderId, nextStatus)</summary>
    public event Action<string, string>? StatusAdvance;

    public KitchenView()
    {
        InitializeComponent();
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => UpdateElapsed();
        _clock.Start();
    }

    // ================= refresh =================

    public void RefreshQueue(IEnumerable<Order> liveOrders, IReadOnlyDictionary<string, DiningTable> tables)
    {
        _tables = new Dictionary<string, DiningTable>(tables, StringComparer.Ordinal);
        List<Order> live = liveOrders.Where(o => o.IsLive).ToList();

        RefreshColumn(PendingPanel, PendingCount, live.Where(o => o.Status == "pending").ToList(),
            nextStatus: "preparing", actionLabel: "Start");
        RefreshColumn(PreparingPanel, PreparingCount, live.Where(o => o.Status == "preparing").ToList(),
            nextStatus: "ready", actionLabel: "Ready");
        RefreshColumn(ReadyPanel, ReadyCount, live.Where(o => o.Status == "ready").ToList(),
            nextStatus: "completed", actionLabel: "Done");

        // drop elapsed labels for orders that left the queue
        var stillLive = live.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        _elapsedLabels.Where(kv => !stillLive.Contains(kv.Key))
            .Select(kv => kv.Key)
            .ToList()
            .ForEach(id => _elapsedLabels.Remove(id));

        int items = live.Sum(o => o.Items.Sum(i => i.Qty));
        QueueSummaryText.Text = live.Count == 0
            ? "Queue is clear"
            : $"{live.Count} tickets · {items} items in flight";
    }

    private void RefreshColumn(StackPanel panel, TextBlock count, List<Order> orders, string nextStatus, string actionLabel)
    {
        count.Text = orders.Count.ToString(Inv);
        panel.Children.Clear();

        foreach (Order order in orders)
        {
            bool isNew = _knownIds.Add(order.Id);
            var shift = new TranslateTransform { X = 26 };
            var card = BuildTicketCard(order, nextStatus, actionLabel);
            if (isNew)
            {
                card.RenderTransform = shift;
                card.Opacity = 0;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(360));
                var slide = new DoubleAnimation(26, 0, TimeSpan.FromMilliseconds(360))
                {
                    EasingFunction = ease,
                };
                fade.Completed += (_, _) => PulseBorder(card);
                card.BeginAnimation(OpacityProperty, fade);
                shift.BeginAnimation(TranslateTransform.XProperty, slide);
            }
            panel.Children.Add(card);

            if (DateTime.TryParse(order.CreatedAt, Inv, DateTimeStyles.RoundtripKind, out var c))
                _createdAtUtc[order.Id] = c;
        }
    }

    /// <summary>One-shot ember glow on freshly-arrived tickets.</summary>
    private static void PulseBorder(Border b)
    {
        var original = (Brush)Application.Current.Resources["B.Line"];
        b.BorderBrush = (Brush)Application.Current.Resources["B.Ember"];
        var fade = new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(700))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
        };
        b.BeginAnimation(OpacityProperty, fade);

        // Restore the border after the pulse. Use a DispatcherTimer, NOT
        // BeginInvoke(Action, priority, timespan) — there is no such overload, so
        // the compiler binds it to BeginInvoke(Delegate, params object[]) and the
        // two trailing values become "arguments to the Action" (0-param) →
        // TargetParameterCountException ~1.5s later.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            b.BorderBrush = original;
        };
        timer.Start();
    }

    // ================= card =================

    private Border BuildTicketCard(Order order, string nextStatus, string actionLabel)
    {
        var idText = new TextBlock
        {
            Text = $"#{order.Id[..8]}",
            FontFamily = UiFont,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("B.Ember"),
        };
        var tableText = new TextBlock
        {
            Text = _tables.TryGetValue(order.TableId ?? "", out var t) ? t.Name : "Walk-in",
            FontFamily = UiFont,
            FontSize = 13,
            Foreground = Brush("B.Sub"),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var headStack = new StackPanel { Orientation = Orientation.Horizontal };
        headStack.Children.Add(idText);
        headStack.Children.Add(tableText);

        var elapsed = new TextBlock
        {
            Text = "0m",
            FontFamily = UiFont,
            FontSize = 13,
            Foreground = Brush("B.Sub"),
        };

        var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(headStack, 0);
        Grid.SetColumn(elapsed, 1);
        head.Children.Add(headStack);
        head.Children.Add(elapsed);
        _elapsedLabels[order.Id] = elapsed;

        var body = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (OrderItem item in order.Items)
        {
            body.Children.Add(new TextBlock
            {
                Text = $"{item.Qty} ×  {item.ItemName}",
                FontFamily = UiFont,
                FontSize = 14,
                Foreground = Brush("B.Text"),
                Margin = new Thickness(0, 2, 0, 2),
            });
        }
        if (order.Notes is not null)
        {
            body.Children.Add(new TextBlock
            {
                Text = $"“{order.Notes}”",
                FontFamily = UiFont,
                FontSize = 13,
                FontStyle = FontStyles.Italic,
                Foreground = Brush("B.Warn"),
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        var action = new Button
        {
            Content = actionLabel,
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 12, 0, 0),
            MinWidth = 110,
        };
        action.Click += (_, _) =>
        {
            action.IsEnabled = false; // card is replaced by the next RefreshQueue
            StatusAdvance?.Invoke(order.Id, nextStatus);
        };

        var content = new StackPanel { Margin = new Thickness(16) };
        content.Children.Add(head);
        content.Children.Add(body);
        content.Children.Add(action);

        return new Border
        {
            Style = (Style)Application.Current.Resources["Card"],
            Margin = new Thickness(0, 0, 0, 10),
            Child = content,
        };
    }

    // ================= elapsed clock =================

    /// <summary>Clears all queue state (used on sign-out).</summary>
    public void Reset()
    {
        _knownIds.Clear();
        _elapsedLabels.Clear();
        _createdAtUtc.Clear();
        RefreshQueue(new List<Order>(), new Dictionary<string, DiningTable>());
    }

    private void UpdateElapsed()
    {
        foreach ((string orderId, TextBlock label) in _elapsedLabels)
        {
            if (!_createdAtUtc.TryGetValue(orderId, out var created)) continue;
            TimeSpan age = DateTime.UtcNow - created;
            if (age < TimeSpan.Zero) continue;
            label.Text = age < TimeSpan.FromMinutes(60)
                ? $"{(int)age.TotalMinutes}m"
                : $"{(int)(age.TotalHours)}h {(age.Minutes):d}m";
        }
    }

    private static readonly FontFamily UiFont = new("Segoe UI");
    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}

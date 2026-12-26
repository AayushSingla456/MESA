// MESA POS — main window: login overlay, shell chrome, floor + kitchen, realtime sync
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MesaPos.Data;
using MesaPos.Realtime;
using MesaPos.Views;

namespace MesaPos;

public partial class MainWindow : Window
{
    private readonly MesaConfig? _config;
    private readonly MesaApi? _api;
    private MesaRealtimeClient? _realtime;
    private readonly DispatcherTimer _safetyPoll;
    private Task? _refreshGate;
    private Location? _location;
    private List<DiningTable> _tables = new();
    private List<Order> _liveOrders = new();
    private static readonly object _realtimeLogLock = new();

    // MESA_DEBUG=1: append a timestamped realtime lifecycle line so a live roundtrip
    // (WS connect -> postgres_changes -> REST re-sync) can be proven from a log,
    // not from a flaky screenshot. Gated, lock-guarded, and crash-safe.
    private void LogRealtime(string msg)
    {
        if (Environment.GetEnvironmentVariable("MESA_DEBUG") != "1") return;
        lock (_realtimeLogLock)
        {
            try
            {
                string line = $"{DateTime.Now:HH:mm:ss.fff}  {msg}{Environment.NewLine}";
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(AppContext.BaseDirectory, "realtime-debug.txt"), line);
            }
            catch { /* diagnostics must never take the app down */ }
        }
    }

    public MainWindow()
    {
        InitializeComponent();

        string? configError = null;
        try
        {
            _config = MesaConfig.Load();
        }
        catch (Exception ex)
        {
            configError = ex.Message;
        }
        _api = _config is not null
            ? new MesaApi(_config.SupabaseUrl, _config.SupabaseKey)
            : null;

        LoginView.EmailBox.Text = "owner@mesa.dev";
        LoginView.SignInButton.Click += OnSignInClicked;
        LoginView.PlayEntrance();
        if (configError is not null)
            LoginView.ShowError(configError);

        FloorTab.Checked += (_, _) => ShowTab(FloorView, KitchenView);
        KitchenTab.Checked += (_, _) => ShowTab(KitchenView, FloorView);
        FloorView.TableClicked += SelectTable;
        FloorView.SendRequested += OnSendTicket;
        KitchenView.StatusAdvance += OnAdvanceStatus;
        LogoutButton.Click += OnLogout;

        // Kiosk mode: MESA_AUTOLOGIN=1 with MESA_EMAIL / MESA_PASSWORD signs in on startup.
        if (Environment.GetEnvironmentVariable("MESA_AUTOLOGIN") == "1")
        {
            string autoEmail = Environment.GetEnvironmentVariable("MESA_EMAIL") ?? "";
            string autoPassword = Environment.GetEnvironmentVariable("MESA_PASSWORD") ?? "";
            if (autoEmail.Length > 0 && autoPassword.Length > 0)
            {
                LoginView.EmailBox.Text = autoEmail;
                LoginView.PasswordBox.Password = autoPassword;
                Loaded += (_, _) => OnSignInClicked(this, new RoutedEventArgs());
            }
        }

        // MESA_DEBUG=1: dump real WPF layout sizes so window/DPI issues are measured, not guessed.
        if (Environment.GetEnvironmentVariable("MESA_DEBUG") == "1")
        {
            var dbg = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            dbg.Tick += (_, _) =>
            {
                dbg.Stop();
                try
                {
                    string text =
                        $"window: {ActualWidth} x {ActualHeight} (dpi={VisualTreeHelper.GetDpi(this).PixelsPerDip:F3})\n" +
                        $"shell: {ShellRoot.ActualWidth} x {ShellRoot.ActualHeight}\n" +
                        $"floorview: {FloorView.ActualWidth} x {FloorView.ActualHeight}\n" +
                        $"tablegrid: {FloorView.TableGrid.ActualWidth} x {FloorView.TableGrid.ActualHeight}\n";
                    var card = FloorView.TicketCard;
                    var c0 = card.TransformToVisual(ShellRoot).Transform(new Point(0, 0));
                    text +=
                        $"card: {card.ActualWidth} x {card.ActualHeight} at ({c0.X:F1},{c0.Y:F1})\n" +
                        $"menuscroller: {FloorView.MenuScroller.ActualWidth} x {FloorView.MenuScroller.ActualHeight}\n" +
                        $"menupanel: {FloorView.MenuPanel.ActualWidth} x {FloorView.MenuPanel.ActualHeight}\n";
                    // MESA_MENU=1: enumerate exactly what WPF put in the menu panel, so we
                    // measure rendered content instead of guessing from a flaky screenshot.
                    if (Environment.GetEnvironmentVariable("MESA_MENU") == "1")
                    {
                        int catCount = 0, itemCount = 0;
                        var sb = new System.Text.StringBuilder();
                        sb.AppendLine($"menupanel children: {FloorView.MenuPanel.Children.Count}");
                        foreach (UIElement child in FloorView.MenuPanel.Children)
                        {
                            if (child is TextBlock tb)
                            {
                                catCount++;
                                sb.AppendLine($"  CATEGORY #{catCount}: \"{tb.Text}\"");
                            }
                            else if (child is Border)
                            {
                                itemCount++;
                            }
                        }
                        sb.AppendLine($"totals: {catCount} categories, {itemCount} item rows");
                        text += sb.ToString();
                    }
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(AppContext.BaseDirectory, "layout-debug.txt"), text);
                }
                catch (Exception ex)
                {
                    CrashLog.Write("layout debug dump failed", ex);
                }
            };
            dbg.Start();
        }

        // safety net: REST poll every 60s even if realtime misses an event
        _safetyPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _safetyPoll.Tick += async (_, _) => await RefreshOrdersAsync();
    }

    // ================= login / session =================

    private async void OnSignInClicked(object sender, RoutedEventArgs e)
    {
        string email = LoginView.EmailBox.Text.Trim();
        string password = LoginView.PasswordBox.Password;
        if (string.IsNullOrWhiteSpace(email) || password.Length == 0)
        {
            LoginView.ShowError("Enter your owner email and password.");
            return;
        }
        if (_api is null)
        {
            LoginView.ShowError("Configuration unavailable — fix config.json and restart.");
            return;
        }

        LoginView.SetBusy(true);
        LoginView.ClearStatus();
        try
        {
            var session = await _api.LoginAsync(email, password);
            await BootstrapAsync(session);
        }
        catch (ApiError ex)
        {
            LoginView.SetBusy(false);
            LoginView.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            CrashLog.Write("OnSignInClicked", ex);
            LoginView.SetBusy(false);
            LoginView.ShowError($"Unexpected error (logged to crash.log): {ex.Message}");
        }
    }

    private async Task BootstrapAsync(LoginResult session)
    {
        if (_api is null || _config is null) return;
        try
        {
            _location = await _api.GetFirstLocationAsync();
            var (cats, items) = await _api.GetMenuAsync(_location.Id);
            _tables = await _api.GetTablesAsync(_location.Id);
            _liveOrders = await _api.GetLiveOrdersAsync(_location.Id);

            LocationNameText.Text = $"·  {_location.Name}";
            SessionText.Text = session.UserEmail;
            FloorView.SetMenu(cats, items);
            FloorView.SetFloorData(_tables, _liveOrders);
            FloorView.ClearTicket();
            KitchenView.RefreshQueue(_liveOrders, TablesById());
            FooterText.Text = $"Signed in as {session.UserEmail} · {session.UserId[..8]}";

            StartRealtime();
            _safetyPoll.Start();

            // crossfade: login out, shell in
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
            fadeOut.Completed += (_, _) => LoginView.Visibility = Visibility.Collapsed;
            ShellRoot.Visibility = Visibility.Visible;
            ShellRoot.Opacity = 0;
            LoginView.BeginAnimation(OpacityProperty, fadeOut);
            ShellRoot.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
        }
        catch (ApiError ex)
        {
            StopRealtime();
            LoginView.SetBusy(false);
            LoginView.ShowError($"Connected, but the board could not be loaded: {ex.Message}");
        }
    }

    private Dictionary<string, DiningTable> TablesById() =>
        _tables.ToDictionary(t => t.Id, StringComparer.Ordinal);

    // ================= realtime =================

    private void StartRealtime()
    {
        if (_config is null) return;
        StopRealtime();
        var client = new MesaRealtimeClient(_config.SupabaseUrl, _config.SupabaseKey, _api!.AccessToken);
        client.Connected += () => { LogRealtime("WS connected"); OnUi(() => SetConnection(true, "live")); };
        client.Disconnected += () => { LogRealtime("WS disconnected"); OnUi(() => SetConnection(false, "reconnecting…")); };
        client.Joined += t => LogRealtime("WS join ok topic=" + t);
        client.JoinFailed += r => LogRealtime("WS join FAILED: " + r);
        client.FrameLog += (dir, text) => LogRealtime($"WS {dir} " + (text.Length > 400 ? text.Substring(0, 400) + "…" : text));
        client.Changed += DebouncedRefresh;
        LogRealtime("realtime pipeline started");
        client.Start();
        _realtime = client;
    }

    private void StopRealtime()
    {
        _realtime?.Dispose();
        _realtime = null;
        SetConnection(false, "offline");
    }

    private void DebouncedRefresh()
    {
        LogRealtime($"realtime changed event (topic={_realtime?.LastChangeTopic ?? "?"}, type={_realtime?.LastChangeType ?? "?"})");
        _refreshGate ??= Task.Delay(TimeSpan.FromMilliseconds(400))
            .ContinueWith(_ => RefreshOrdersAsync());
    }

    private async Task RefreshOrdersAsync()
    {
        if (_location is null || _api is null) return;
        _refreshGate = null;
        try
        {
            // Fetch on any thread, but marshal ALL UI updates to the UI thread.
            // Realtime events fire on background threads; WPF controls can only
            // be touched from the UI thread or the app crashes.
            List<Order> fresh = await _api.GetLiveOrdersAsync(_location.Id);
            OnUi(() =>
            {
                _liveOrders = fresh;
                FloorView.SetFloorData(_tables, _liveOrders);
                KitchenView.RefreshQueue(_liveOrders, TablesById());
            });
            LogRealtime($"REST re-sync: {fresh.Count} live orders");
        }
        catch (ApiError)
        {
            // transient: keep last known state; next tick retries
        }
        catch (Exception ex)
        {
            CrashLog.Write("RefreshOrdersAsync", ex);
        }
    }

    private void OnUi(Action action) => Dispatcher.Invoke(action);

    private void SetConnection(bool connected, string label)
    {
        ConnectionDot.Fill = (Brush)Application.Current.Resources[connected ? "B.Ok" : "B.Warn"];
        ConnectionText.Text = label;
    }

    // ================= tabs =================

    private void ShowTab(UserControl incoming, UserControl outgoing)
    {
        outgoing.Visibility = Visibility.Hidden;
        incoming.Visibility = Visibility.Visible;
        incoming.Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        incoming.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = ease,
            });
    }

    // ================= floor actions =================

    private void SelectTable(DiningTable table)
    {
        FloorView.SelectTable(table);
        FloorView.SetStatusLine("", false);
    }

    private async void OnSendTicket()
    {
        if (_location is null || _api is null) return;
        if (FloorView.SelectedTable is not { } table)
        {
            FloorView.SetStatusLine("Select a table first.", true);
            return;
        }
        var lines = FloorView.CurrentTicket.ToList();
        if (lines.Count == 0)
        {
            FloorView.SetStatusLine("Add items to the ticket first.", true);
            return;
        }

        FloorView.SetSendBusy(true);
        try
        {
            string orderId = await _api.PlaceOrderAsync(_location.Id, table.Id, lines, FloorView.NotesText);
            FloorView.ClearTicket();
            FloorView.SetStatusLine($"Order #{orderId[..8]} sent to kitchen.", false);
            await RefreshOrdersAsync();
        }
        catch (ApiError ex)
        {
            FloorView.SetStatusLine(ex.Message, true);
        }
        catch (Exception ex)
        {
            CrashLog.Write("OnSendTicket", ex);
            FloorView.SetStatusLine($"Send failed (logged to crash.log): {ex.Message}", true);
        }
        finally
        {
            FloorView.SetSendBusy(false);
        }
    }

    // ================= kitchen actions =================

    private async void OnAdvanceStatus(string orderId, string nextStatus)
    {
        if (_api is null) return;
        try
        {
            await _api.SetOrderStatusAsync(orderId, nextStatus);
            await RefreshOrdersAsync();
        }
        catch (ApiError ex)
        {
            MessageBox.Show(this, ex.Message, "MESA POS — status update failed",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            CrashLog.Write("OnAdvanceStatus", ex);
            MessageBox.Show(this, $"Status update failed (logged to crash.log): {ex.Message}",
                "MESA POS — error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ================= logout =================

    private void OnLogout(object sender, RoutedEventArgs e)
    {
        StopRealtime();
        _safetyPoll.Stop();
        _api?.Logout();
        _liveOrders = new List<Order>();
        FloorView.ClearTicket();
        KitchenView.Reset();
        FloorView.Visibility = Visibility.Visible;
        KitchenView.Visibility = Visibility.Hidden;
        LoginView.Visibility = Visibility.Visible;

        void OnLoginShown(object s, DependencyPropertyChangedEventArgs ev)
        {
            LoginView.IsVisibleChanged -= OnLoginShown;
            LoginView.PlayEntrance();
        }
        LoginView.IsVisibleChanged += OnLoginShown;

        LoginView.SetBusy(false);
        LoginView.ClearStatus();
        LoginView.PasswordBox.Password = "";
        ShellRoot.Visibility = Visibility.Hidden;
        SessionText.Text = "";
        LocationNameText.Text = "";
    }

    protected override void OnClosed(EventArgs e)
    {
        _realtime?.Dispose();
        _safetyPoll.Stop();
        _api?.Dispose();
        base.OnClosed(e);
    }
}

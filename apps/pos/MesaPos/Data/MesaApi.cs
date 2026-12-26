// MESA POS — Supabase REST + auth client
// Mirrors packages/shared/src/client.ts against the live schema:
//   anon key        : reads on locations / menu_categories / menu_items / dining_tables
//   authenticated   : owner login manages orders (insert/update), order_events, order_items
// All numeric columns are numeric(10,2) — PostgREST returns them as strings; parse defensively.
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MesaPos.Data;

public sealed class ApiError(string Message) : Exception(Message);

public sealed record LoginResult(string AccessToken, string UserEmail, string UserId);

/// <summary>A ticket line: one menu item at a snapshot price.</summary>
public sealed record TicketLine(string MenuItemId, string Name, decimal UnitPrice, int Qty)
{
    public decimal LineTotal => UnitPrice * Qty;
}

public sealed class MesaApi : IDisposable
{
    private const int ServiceChargePercent = 10; // matches shared client fallback: total = subtotal * 1.1
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly string _baseUrl;
    private readonly string _apiKey;
    private string? _authToken;
    private LoginResult? _session;

    public string? AccessToken => _authToken;
    public LoginResult? Session => _session;
    public bool IsAuthenticated => !string.IsNullOrEmpty(_authToken);

    public MesaApi(string baseUrl, string apiKey)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _apiKey = apiKey;
    }

    // ---------- auth ----------

    public async Task<LoginResult> LoginAsync(string email, string password)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/auth/v1/token?grant_type=password")
        {
            Headers = { { "apikey", _apiKey } },
            Content = new StringContent(
                new JsonObject { ["email"] = email, ["password"] = password }.ToJsonString(),
                Encoding.UTF8, "application/json"),
        };

        using var resp = await _http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            string msg = ExtractMessage(body) ?? resp.ReasonPhrase ?? "authentication failed";
            throw new ApiError(msg);
        }

        using var doc = JsonDocument.Parse(body);
        string token = doc.RootElement.GetProperty("access_token").GetString()
                      ?? throw new ApiError("auth response missing access_token");
        string userEmail = email;
        string userId = "";
        if (doc.RootElement.TryGetProperty("user", out var user))
        {
            if (user.TryGetProperty("email", out var e) && e.GetString() is { } em) userEmail = em;
            if (user.TryGetProperty("id", out var id) && id.GetString() is { } uid) userId = uid;
        }

        _authToken = token;
        _session = new LoginResult(token, userEmail, userId);
        return _session;
    }

    public void Logout()
    {
        _authToken = null;
        _session = null;
    }

    public void Dispose() => _http.Dispose();

    // ---------- reads (anon) ----------

    public async Task<Location> GetFirstLocationAsync()
    {
        string body = await Send(Rest("GET", "/rest/v1/locations?limit=1&order=created_at", null), "location read");
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.GetArrayLength() == 0) throw new ApiError("No locations found in database");
        JsonElement row = doc.RootElement[0];
        return new Location(
            row.GetProperty("id").GetString()!,
            row.GetProperty("name").GetString() ?? "location",
            row.TryGetProperty("slug", out var slug) ? slug.GetString() ?? "" : "");
    }

    public async Task<(List<MenuCategory> Categories, List<MenuItem> Items)> GetMenuAsync(string locationId)
    {
        string catBody = await Send(Rest("GET", $"/rest/v1/menu_categories?location_id=eq.{locationId}&order=sort_order", null), "menu_categories read");
        string itemBody = await Send(Rest("GET", $"/rest/v1/menu_items?location_id=eq.{locationId}&order=name", null), "menu_items read");

        var categories = ParseArray<MenuCategory>(catBody, row => new MenuCategory(
            row.GetProperty("id").GetString()!,
            row.GetProperty("name").GetString() ?? "",
            row.TryGetProperty("sort_order", out var so) ? AsInt(so) : 0));

        var items = ParseArray<MenuItem>(itemBody, row => new MenuItem(
            row.GetProperty("id").GetString()!,
            row.GetProperty("name").GetString() ?? "",
            row.TryGetProperty("description", out var d) ? d.GetString() : null,
            row.TryGetProperty("price", out var p) ? AsDecimal(p) : 0m,
            row.TryGetProperty("available", out var a) && a.ValueKind == JsonValueKind.False ? false : true,
            row.TryGetProperty("category_id", out var c) ? c.GetString() : null));
        return (categories, items);
    }

    public async Task<List<DiningTable>> GetTablesAsync(string locationId)
    {
        string body = await Send(Rest("GET", $"/rest/v1/dining_tables?location_id=eq.{locationId}&order=created_at", null), "dining_tables read");
        return ParseArray<DiningTable>(body, row => new DiningTable(
            row.GetProperty("id").GetString()!,
            row.GetProperty("name").GetString() ?? "table",
            row.TryGetProperty("seats", out var s) ? AsInt(s) : 0));
    }

    // ---------- orders (authenticated owner login) ----------

    /// <summary>Live orders for the location, with embedded items, kitchen-relevant statuses.</summary>
    public async Task<List<Order>> GetLiveOrdersAsync(string locationId)
    {
        string body = await Send(
            Rest("GET", $"/rest/v1/orders?location_id=eq.{locationId}&select=*,order_items(*)&order=created_at.desc", null),
            "orders read");
        return ParseOrders(body);
    }

    /// <summary>Creates a new POS order for a table (or walk-in, tableId = null).</summary>
    public async Task<string> PlaceOrderAsync(string locationId, string? tableId, IReadOnlyList<TicketLine> lines, string? notes)
    {
        RequireAuth("order creation");
        decimal subtotal = lines.Sum(l => l.LineTotal);
        decimal total = Math.Round(subtotal * (1m + ServiceChargePercent / 100m), 2, MidpointRounding.AwayFromZero);

        var order = new JsonObject
        {
            ["location_id"] = locationId,
            ["source"] = "pos",
            ["status"] = "pending",
            ["subtotal"] = subtotal.ToString("0.00", Inv),
            ["total"] = total.ToString("0.00", Inv),
        };
        if (tableId is not null) order["table_id"] = tableId;
        if (!string.IsNullOrWhiteSpace(notes)) order["notes"] = notes.Trim();

        string orderJson = await Send(RestPrefer("POST", "/rest/v1/orders", order), "order insert");
        string orderId = JsonDocument.Parse(orderJson).RootElement.GetProperty("id").GetString()
                        ?? throw new ApiError("order insert returned no id");

        var itemArray = new JsonArray();
        foreach (TicketLine line in lines)
        {
            itemArray.Add(new JsonObject
            {
                ["order_id"] = orderId,
                ["menu_item_id"] = line.MenuItemId,
                ["item_name"] = line.Name,
                ["unit_price"] = line.UnitPrice.ToString("0.00", Inv),
                ["qty"] = line.Qty,
            });
        }
        await Send(RestPrefer("POST", "/rest/v1/order_items", itemArray), "order items insert");
        return orderId;
    }

    /// <summary>Advances an order's status and appends the matching order_events row.</summary>
    public async Task SetOrderStatusAsync(string orderId, string status)
    {
        RequireAuth("status update");
        var patch = new JsonObject { ["status"] = status };
        await Send(RestPrefer("PATCH", $"/rest/v1/orders?id=eq.{orderId}", patch), "order status update");
        var evt = new JsonObject { ["order_id"] = orderId, ["status"] = status };
        await Send(RestPrefer("POST", "/rest/v1/order_events", evt), "order event insert");
    }

    // ---------- internals ----------

    private void RequireAuth(string what)
    {
        if (!IsAuthenticated)
            throw new ApiError($"{what} requires an owner login");
    }

    private HttpRequestMessage Rest(string method, string path, JsonNode? body)
    {
        var req = new HttpRequestMessage(new HttpMethod(method), _baseUrl + path)
        {
            Headers = { { "apikey", _apiKey } },
        };
        if (IsAuthenticated)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _authToken!);
        if (body is not null)
            req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return req;
    }

    /// <summary>PostgREST returns empty bodies on POST/PATCH unless Prefer: return=representation is sent.</summary>
    private HttpRequestMessage RestPrefer(string method, string path, JsonNode body)
    {
        var req = Rest(method, path, body);
        req.Headers.Add("Prefer", "return=representation");
        return req;
    }

    private async Task<string> Send(HttpRequestMessage req, string what)
    {
        try
        {
            using var resp = await _http.SendAsync(req);
            string body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new ApiError($"{what} failed ({(int)resp.StatusCode}): {ExtractMessage(body) ?? resp.ReasonPhrase}");
            return body;
        }
        catch (HttpRequestException ex)
        {
            throw new ApiError($"{what} — network error: {ex.Message}");
        }
    }

    private static string? ExtractMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            var node = JsonNode.Parse(body);
            return node?["message"]?.GetValue<string>() ?? node?["error_description"]?.GetValue<string>();
        }
        catch
        {
            return body.Length > 160 ? body[..160] + "…" : body;
        }
    }

    private static int AsInt(JsonElement e) =>
        e.ValueKind == JsonValueKind.String ? int.Parse(e.GetString()!, Inv) : e.GetInt32();

    private static decimal AsDecimal(JsonElement e) =>
        e.ValueKind == JsonValueKind.String ? decimal.Parse(e.GetString()!, Inv) : e.GetDecimal();

    private static List<T> ParseArray<T>(string body, Func<JsonElement, T> map)
    {
        using var doc = JsonDocument.Parse(body);
        var list = new List<T>(doc.RootElement.GetArrayLength());
        foreach (JsonElement row in doc.RootElement.EnumerateArray())
            list.Add(map(row));
        return list;
    }

    private static List<Order> ParseOrders(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var orders = new List<Order>(doc.RootElement.GetArrayLength());
        foreach (JsonElement row in doc.RootElement.EnumerateArray())
        {
            var items = new List<OrderItem>();
            if (row.TryGetProperty("order_items", out var itemsEl) && itemsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement it in itemsEl.EnumerateArray())
                {
                    items.Add(new OrderItem(
                        it.GetProperty("id").GetString() ?? "",
                        it.GetProperty("order_id").GetString() ?? row.GetProperty("id").GetString()!,
                        it.GetProperty("item_name").GetString() ?? "",
                        it.TryGetProperty("unit_price", out var up) ? AsDecimal(up) : 0m,
                        it.TryGetProperty("qty", out var q) ? AsInt(q) : 0));
                }
            }
            orders.Add(new Order(
                row.GetProperty("id").GetString()!,
                row.GetProperty("location_id").GetString() ?? "",
                row.GetProperty("source").GetString() ?? "pos",
                row.TryGetProperty("table_id", out var tbl) && tbl.ValueKind == JsonValueKind.String
                    ? tbl.GetString() : null,
                row.GetProperty("status").GetString() ?? "pending",
                row.TryGetProperty("subtotal", out var sub) ? AsDecimal(sub) : 0m,
                row.TryGetProperty("total", out var tot) ? AsDecimal(tot) : 0m,
                row.TryGetProperty("notes", out var n) ? n.GetString() : null,
                row.TryGetProperty("created_at", out var c) ? c.GetString() ?? "" : "",
                items));
        }
        return orders;
    }
}

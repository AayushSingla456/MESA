// MESA POS — minimal Supabase realtime client
// Mirrors the @supabase/realtime-js 2.x wire protocol (vsn=2.0.0):
//   url    : wss://{host}/realtime/v1/websocket?vsn=2.0.0&apikey={anon}
//   join   : {"topic":"realtime:public:{table}","event":"phx_join","ref":"1",
//             "payload":{"access_token":"{jwt}","config":{"postgres_changes":[{...}]}},"token":null}
//   heart  : {"topic":"phoenix","event":"phx_heartbeat","ref":"hbN","payload":{"jwt":"{jwt}"}}
//   change : {"topic":"realtime:public:{table}","event":"postgres_changes","ref":"","payload":{...}}
// The live table has no effective replica identity full, so change payloads carry
// empty `new` rows — the UI detects new orders by diffing ids against a REST re-sync,
// exactly like the verified dashboard implementation.
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MesaPos.Realtime;

public sealed class MesaRealtimeClient : IDisposable
{
    private readonly string _url;
    private readonly string _anonKey;
    private readonly string? _accessToken;
    private readonly string _table;
    private readonly object _sendLock = new();
    private ClientWebSocket? _ws;
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private bool _disposed;

    /// <summary>Raised on any postgres change on the subscribed table. Debounce on the UI.</summary>
    public event Action? Changed;
    public event Action? Connected;
    public event Action? Disconnected;

    public bool IsConnected { get; private set; }
    public string? LastChangeTopic { get; private set; }

    public MesaRealtimeClient(string supabaseUrl, string anonKey, string? accessToken, string table = "orders")
    {
        _table = table;
        _anonKey = anonKey;
        _accessToken = accessToken;
        Uri baseUri = new(supabaseUrl.TrimEnd('/'));
        string scheme = baseUri.Scheme.StartsWith("https", StringComparison.OrdinalIgnoreCase)
            ? "wss"
            : "ws";
        _url = $"{scheme}://{baseUri.Host}/realtime/v1/websocket?vsn=2.0.0&apikey={Uri.EscapeDataString(anonKey)}";
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _runTask = Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        int backoff = 1; // seconds, doubles up to 30
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConnectAndListenAsync(ct);
                backoff = 1; // clean disconnect handled inside; anything reaching here is a fresh start
            }
            catch (WebSocketException) { }
            catch (OperationCanceledException) { break; }
            catch (Exception) { } // malformed frame, socket fault, etc.

            if (ct.IsCancellationRequested) break;

            IsConnected = false;
            Disconnected?.Invoke();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(backoff), ct);
                backoff = Math.Min(30, backoff * 2);
            }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ConnectAndListenAsync(CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        _ws = ws;
        await ws.ConnectAsync(new Uri(_url), ct);
        IsConnected = true;
        Connected?.Invoke();

        await SendJsonCoreAsync(ws, JoinPayload(), ct);

        using var hbCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat = Task.Run(() => HeartbeatAsync(ws, hbCts.Token));
        try
        {
            await ReceiveLoopAsync(ws, ct);
        }
        finally
        {
            hbCts.Cancel(); // stops the heartbeat pump for this connection only
            _ = heartbeat;
            try { ws.Abort(); ws.Dispose(); } catch { }
        }
    }

    private async Task HeartbeatAsync(ClientWebSocket ws, CancellationToken ct)
    {
        int n = 0;
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(25), ct); // server default: drop if missed
            n++;
            try
            {
                var payload = new JsonObject();
                if (_accessToken is not null) payload["jwt"] = _accessToken;
                await SendJsonCoreAsync(ws, new JsonObject
                {
                    ["topic"] = "phoenix",
                    ["event"] = "phx_heartbeat",
                    ["payload"] = payload,
                    ["ref"] = $"hb{n}",
                }, ct);
            }
            catch { /* socket closing; receive loop drives reconnect */ }
        }
    }

    private JsonObject JoinPayload()
    {
        var config = new JsonObject
        {
            ["postgres_changes"] = new JsonArray
            {
                new JsonObject
                {
                    ["event"] = "*",
                    ["schema"] = "public",
                    ["table"] = _table,
                },
            },
        };
        var payload = new JsonObject { ["config"] = config };
        if (_accessToken is not null) payload["access_token"] = _accessToken;

        return new JsonObject
        {
            ["topic"] = $"realtime:public:{_table}",
            ["event"] = "phx_join",
            ["payload"] = payload,
            ["ref"] = "1",
            ["token"] = null,
        };
    }

    private static async Task SendJsonCoreAsync(ClientWebSocket ws, JsonNode json, CancellationToken ct)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json.ToJsonString());
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        byte[] buffer = new byte[16 * 1024];
        var message = new StringBuilder();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
            if (result.MessageType == WebSocketMessageType.Close) break;

            message.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            if (!result.EndOfMessage) continue;

            string text = message.ToString();
            message.Clear();
            HandleMessage(text);
        }
    }

    private void HandleMessage(string text)
    {
        LastChangeTopic = null;
        try
        {
            var msg = JsonNode.Parse(text) as JsonObject;
            if (msg is null) return;
            string? topic = msg["topic"]?.GetValue<string>();
            string? evt = msg["event"]?.GetValue<string>();

            // postgres_changes: the authoritative "something changed" signal.
            if (evt is "postgres_changes" && topic is not null && topic.Contains("realtime:public:", StringComparison.Ordinal))
            {
                LastChangeTopic = topic;
                Changed?.Invoke();
            }
        }
        catch (JsonException)
        {
            // Non-JSON control text; ignore — connection state is driven by close/heartbeat.
        }
    }

    public void Stop()
    {
        _disposed = true;
        _cts?.Cancel();
        try { _ws?.Abort(); } catch { }
        _ws?.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _cts?.Dispose();
        _disposed = true;
    }
}

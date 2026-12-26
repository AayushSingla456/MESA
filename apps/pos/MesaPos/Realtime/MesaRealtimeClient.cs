// MESA POS — minimal Supabase realtime client
// Phoenix wire protocol, ARRAY frame form (what the current service speaks):
//   frame  : [join_ref, ref, topic, event, payload]
//   url    : wss://{host}/realtime/v1/websocket?vsn=2.0.0&apikey={anon}
//   join   : ["1","1","realtime:public:orders","phx_join",{"access_token":jwt,
//                   "config":{"postgres_changes":[{"event":"*","schema":"public","table":"orders"}]}}]
//   ack    : join reply carries the binding list; a system frame
//            {"message":"Subscribed to PostgreSQL","status":"ok"} confirms it
//   heart  : ["hbN","hbN","phoenix","phx_heartbeat",{"jwt":jwt}]
//   change : ["","",topic,"postgres_changes",{"data":{"table","type","record","columns"}}]
// IMPORTANT: the legacy object form {"topic":...,"event":...,"ref":...} is
// SILENTLY IGNORED by the service (no join ack, no events, no heartbeats).
// Verified against a live join + INSERT on 2026-12-26 (array form delivered
// the event in <1s; object form received 0 messages in 25s).
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace MesaPos.Realtime;

public sealed class MesaRealtimeClient : IDisposable
{
    private readonly string _url;
    private readonly string _anonKey;
    private readonly string? _accessToken;
    private readonly string _table;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private ClientWebSocket? _ws;
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private bool _disposed;

    /// <summary>Raised on any postgres change on the subscribed table. Debounce on the UI.</summary>
    public event Action? Changed;
    public event Action? Connected;
    public event Action? Disconnected;

    /// <summary>Raised when the server confirms the postgres subscription
    /// (system frame "Subscribed to PostgreSQL", status ok). Until this fires,
    /// no change events will arrive on the socket.</summary>
    public event Action<string>? Joined;
    /// <summary>Raised when the join/subscription is rejected (status error/timeout).</summary>
    public event Action<string>? JoinFailed;

    /// <summary>MESA_DEBUG diagnostics: every wire frame in both directions.</summary>
    public event Action<string, string>? FrameLog;

    public bool IsConnected { get; private set; }
    public bool IsSubscribed { get; private set; }
    public string? LastChangeTopic { get; private set; }
    public string? LastChangeType { get; private set; }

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
            IsSubscribed = false;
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

        await SendFrameCoreAsync(ws, JoinFrame(), ct);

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
                var frame = new JsonArray();
                frame.Add($"hb{n}");          // join_ref
                frame.Add($"hb{n}");           // ref
                frame.Add("phoenix");          // topic
                frame.Add("phx_heartbeat");    // event
                var payload = new JsonObject();
                if (_accessToken is not null) payload["jwt"] = _accessToken;
                frame.Add(payload);
                await SendFrameCoreAsync(ws, frame, ct);
            }
            catch { /* socket closing; receive loop drives reconnect */ }
        }
    }

    // ARRAY frame: [join_ref, ref, topic, event, payload]
    private JsonNode JoinFrame()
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

        var frame = new JsonArray();
        frame.Add("1");                       // join_ref
        frame.Add("1");                        // ref
        frame.Add($"realtime:public:{_table}"); // topic
        frame.Add("phx_join");                 // event
        frame.Add(payload);                    // payload
        return frame;
    }

    private async Task SendFrameCoreAsync(ClientWebSocket ws, JsonNode json, CancellationToken ct)
    {
        string text = json.ToJsonString();
        FrameLog?.Invoke("TX", text);
        await _sendGate.WaitAsync(ct);
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
        }
        finally
        {
            _sendGate.Release();
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        byte[] buffer = new byte[64 * 1024];
        var message = new StringBuilder();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
            if (result.MessageType == WebSocketMessageType.Close) break;

            message.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            if (!result.EndOfMessage) continue;

            string text = message.ToString();
            message.Clear();
            FrameLog?.Invoke("RX", text);
            HandleMessage(text);
        }
    }

    private void HandleMessage(string text)
    {
        LastChangeTopic = null;
        try
        {
            var msg = JsonNode.Parse(text);
            // Current service sends ARRAY frames: [join_ref, ref, topic, event, payload].
            // Tolerate the legacy object form {topic,event,payload} as well.
            JsonNode? payload;
            string? topic;
            string? evt;
            if (msg is JsonArray arr && arr.Count >= 5)
            {
                topic = arr[2] is JsonNode t2 ? t2.GetValue<string>() : null;
                evt = arr[3] is JsonNode e2 ? e2.GetValue<string>() : null;
                payload = arr[4];
            }
            else if (msg is JsonObject obj)
            {
                topic = obj["topic"]?.GetValue<string>();
                evt = obj["event"]?.GetValue<string>();
                payload = obj["payload"];
            }
            else return;

            if (evt is null || topic is null) return;

            // postgres_changes: the authoritative "something changed" signal.
            if (evt is "postgres_changes" && topic.Contains("realtime:public:", StringComparison.Ordinal))
            {
                LastChangeTopic = topic;
                LastChangeType = (payload?["data"]?["type"])?.GetValue<string>();
                Changed?.Invoke();
                return;
            }

            // System frames confirm (or reject) the postgres subscription.
            if (evt is "system" && payload is JsonObject sp)
            {
                string status = sp["status"]?.GetValue<string>() ?? "";
                string messageText = sp["message"]?.GetValue<string>() ?? "";
                string ext = sp["extension"]?.GetValue<string>() ?? "";
                if (status is "ok" && ext is "postgres_changes")
                {
                    IsSubscribed = true;
                    Joined?.Invoke($"{topic} ({messageText})");
                }
                else if (status is "error" or "timeout")
                {
                    JoinFailed?.Invoke($"{topic} {status}: {messageText}");
                }
                return;
            }

            // Join reply carrying a config binding list: subscription accepted.
            if (evt is "phx_reply" && topic.Contains("realtime:public:", StringComparison.Ordinal))
            {
                if (payload?["response"]?["status"]?.GetValue<string>() is string s && s is not "ok")
                    JoinFailed?.Invoke($"{topic} {s} {payload?["response"]?["message"]?.GetValue<string>() ?? ""}");
            }
        }
        catch (Exception)
        {
            // Non-JSON or unexpected frame; ignore — connection state is driven by close/heartbeat.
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

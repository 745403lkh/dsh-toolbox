using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace WpfShell
{
    internal sealed record BridgeEndpoint(string BaseUrl, string Token, string Version, int SettingsProtocol)
    {
        public override string ToString() => $"{BaseUrl} (v{Version})";

        // Never forward the custom token header or a prompt to another endpoint.
        public static HttpClient CreateClient(TimeSpan timeout) => new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false
        }) { Timeout = timeout };
    }

    public class BridgeEvent
    {
        public long Id;
        public string Type;
        public string SessionId;
        public string Text;
        public string ApprovalId;
        internal string ApprovalSource { get; set; }
        internal bool ApprovalReady { get; set; }
        public string ToolName;
        public string Reason;
        public string Command;
        public string Outcome;
        public long ExpiresAt;
        public string Error;
        public string CallId;
        public string Name;
        public string Arguments;
        /// <summary>Raw JSON of the task-tree view (timeline event), or of /timeline's view.</summary>
        public string Timeline;
    }

    /// <summary>
    /// Loopback client for the dsh-toolbox-bridge host plugin. Reads
    /// %LOCALAPPDATA%\dsh-toolbox\bridge.json, polls /events and posts
    /// /send and /approval. Never writes anything into DSH itself.
    /// </summary>
    public class BridgeClient : IDisposable
    {
        public const string ExpectedVersion = "1.5.5";

        private readonly HttpClient http = BridgeEndpoint.CreateClient(TimeSpan.FromSeconds(8));
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private volatile BridgeEndpoint endpoint;
        private long lastId;
        private string cursorToken;
        private int connected;
        private int running;
        private string statusNote = "";

        public bool Connected { get { return Volatile.Read(ref connected) == 1; } }
        public int SettingsProtocol { get; private set; }
        public string BridgeVersion { get; private set; }
        public string StatusNote { get { return statusNote; } }
        public long LastId { get { return Interlocked.Read(ref lastId); } }

        public event Action<BridgeEvent> EventReceived;
        public event Action ConnectionChanged;

        public static string StateDirectory
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR");
                if (!string.IsNullOrEmpty(over)) return over;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dsh-toolbox");
            }
        }

        public static string BridgeFile { get { return Path.Combine(StateDirectory, "bridge.json"); } }

        public void Start()
        {
            if (Interlocked.Exchange(ref running, 1) == 1) return;
            Task.Run(async () =>
            {
                try { await Loop(cts.Token); }
                finally { Interlocked.Exchange(ref running, 0); }
            });
        }

        private async Task<bool> LoadBridgeAsync(CancellationToken stop)
        {
            var peer = await BridgeProbe.DiscoverAsync(stop);
            if (peer == null) return false;
            if (cursorToken != peer.Token)
            {
                Interlocked.Exchange(ref lastId, 0);
                cursorToken = peer.Token;
            }
            BridgeVersion = peer.Version;
            SettingsProtocol = peer.SettingsProtocol;
            endpoint = peer;
            return true;
        }

        private void SetConnected(bool value, string note)
        {
            bool changed = (Volatile.Read(ref connected) == 1) != value || statusNote != note;
            Interlocked.Exchange(ref connected, value ? 1 : 0);
            statusNote = note;
            if (changed) ConnectionChanged?.Invoke();
        }

        private async Task Loop(CancellationToken stop)
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    if (endpoint == null && !await LoadBridgeAsync(stop))
                    {
                        SetConnected(false, "未连接：等待 DSH 加载桥接插件…");
                        await Task.Delay(1200, stop);
                        continue;
                    }

                    var peer = endpoint;
                    using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
                               peer.BaseUrl + "/events?since=" + Interlocked.Read(ref lastId).ToString(CultureInfo.InvariantCulture)))
                    {
                        request.Headers.Add("x-toolbox-token", peer.Token);
                        using (HttpResponseMessage response = await http.SendAsync(request, stop))
                        {
                            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                            {
                                endpoint = null;
                                SetConnected(false, "未授权：令牌已失效，等待桥接插件重新写入");
                                await Task.Delay(800, stop);
                                continue;
                            }
                            response.EnsureSuccessStatusCode();
                            string json = await response.Content.ReadAsStringAsync();
                            using (JsonDocument doc = JsonDocument.Parse(json))
                            {
                                JsonElement root = doc.RootElement;
                                if (root.TryGetProperty("lastId", out JsonElement lid) && lid.ValueKind == JsonValueKind.Number)
                                    Interlocked.Exchange(ref lastId, lid.GetInt64());
                                if (root.TryGetProperty("events", out JsonElement events) && events.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (JsonElement item in events.EnumerateArray())
                                        Dispatch(Parse(item));
                                }
                            }
                        }
                    }

                    string note = BridgeVersion == ExpectedVersion
                        ? "已连接 · v" + ExpectedVersion
                        : "已连接，但桥接插件 v" + (BridgeVersion ?? "?") + " 与工具箱 v" + ExpectedVersion + " 不一致";
                    SetConnected(true, note);
                    await Task.Delay(250, stop);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    endpoint = null;
                    SetConnected(false, "未连接：等待桥接插件…");
                    try { await Task.Delay(1000, stop); } catch { break; }
                }
            }
        }

        private static BridgeEvent Parse(JsonElement item)
        {
            BridgeEvent ev = new BridgeEvent();
            if (item.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.Number) ev.Id = id.GetInt64();
            ev.Type = GetString(item, "type");
            ev.SessionId = GetString(item, "sessionId");
            ev.Text = GetString(item, "text");
            ev.ApprovalId = GetString(item, "approvalId");
            ev.ToolName = GetString(item, "toolName");
            ev.Command = GetString(item, "command");
            ev.Reason = GetString(item, "reason");
            ev.Outcome = GetString(item, "outcome");
            ev.Error = GetString(item, "error");
            ev.CallId = GetString(item, "callId");
            ev.Name = GetString(item, "name");
            ev.Arguments = GetString(item, "arguments");
            if (item.TryGetProperty("view", out JsonElement view) && view.ValueKind == JsonValueKind.Object) ev.Timeline = view.GetRawText();
            if (item.TryGetProperty("expiresAt", out JsonElement exp) && exp.ValueKind == JsonValueKind.Number) ev.ExpiresAt = exp.GetInt64();
            return ev;
        }

        private static string GetString(JsonElement item, string name)
        {
            return item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private void Dispatch(BridgeEvent ev)
        {
            EventReceived?.Invoke(ev);
        }

        public async Task<string> SendAsync(string sessionId, string text, bool steer = false)
        {
            var peer = endpoint;
            if (peer == null) return "桥接插件未连接";
            try
            {
                string body = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    { "sessionId", sessionId },
                    { "text", text },
                    { "mode", steer ? "steer" : "queue" }
                });
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/send"))
                {
                    request.Headers.Add("x-toolbox-token", peer.Token);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (response.IsSuccessStatusCode && doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean()) return null;
                            string error = doc.RootElement.TryGetProperty("error", out JsonElement e) ? e.GetString() : null;
                            return error ?? ("HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public async Task<string> RespondApprovalAsync(string approvalId, string outcome)
        {
            var peer = endpoint;
            if (peer == null) return "桥接插件未连接";
            try
            {
                string body = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    { "id", approvalId },
                    { "outcome", outcome }
                });
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/approval"))
                {
                    request.Headers.Add("x-toolbox-token", peer.Token);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (response.IsSuccessStatusCode && doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean()) return null;
                            string error = doc.RootElement.TryGetProperty("error", out JsonElement e) ? e.GetString() : null;
                            return error ?? ("HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public void Dispose()
        {
            try { cts.Cancel(); } catch { }
            try { http.Dispose(); } catch { }
        }

        /// <summary>Fetches the current task-tree view for a session (used when the HUD opens/switches).</summary>
        public async Task<string> FetchTimelineAsync(string sessionId)
        {
            var peer = endpoint;
            if (peer == null) return null;
            try
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
                           peer.BaseUrl + "/timeline?sessionId=" + Uri.EscapeDataString(sessionId ?? "")))
                {
                    request.Headers.Add("x-toolbox-token", peer.Token);
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (doc.RootElement.TryGetProperty("view", out JsonElement view) && view.ValueKind == JsonValueKind.Object)
                                return view.GetRawText();
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static readonly HttpClient composerHttp = BridgeEndpoint.CreateClient(TimeSpan.FromMinutes(2));

        internal async Task<JsonNode> ComposeAsync(object payload)
        {
            var peer = endpoint;
            if (peer == null || !Connected) throw new InvalidOperationException(StatusNote);
            using var request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/composer");
            request.Headers.Add("x-toolbox-token", peer.Token);
            request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(payload));
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            using var response = await composerHttp.SendAsync(request, cts.Token);
            if ((int)response.StatusCode == 404)
                throw new NotSupportedException(DshExternalTools.L.IsEnglish
                    ? "Reinstall the bundled bridge and restart DSH." : "请从工具箱离线重装内置桥接插件并重启 DSH。");
            var result = JsonNode.Parse(await response.Content.ReadAsStringAsync());
            if (!response.IsSuccessStatusCode || result?["ok"]?.GetValue<bool>() != true)
                throw new InvalidOperationException(result?["error"]?.ToString() ?? response.ReasonPhrase);
            return result;
        }

        public async Task<JsonElement> SettingsAsync(object payload)
        {
            var peer = endpoint;
            if (!Connected || peer == null) throw new InvalidOperationException("Bridge offline");
            if (peer.SettingsProtocol != 1) throw new InvalidOperationException(DshExternalTools.L.IsEnglish
                ? $"Bridge {BridgeVersion} does not advertise settings protocol 1. Install bridge {ExpectedVersion} and restart DSH."
                : $"桥接插件 {BridgeVersion} 未声明设置协议 1，请安装 {ExpectedVersion} 版桥接插件并重启 DSH。");
            using var request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/settings");
            request.Headers.Add("x-toolbox-token", peer.Token);
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await http.SendAsync(request, cts.Token);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException((int)response.StatusCode switch
                {
                    404 or 501 => DshExternalTools.L.IsEnglish ? "Update the bridge or enable DSH settings support." : "请更新桥接插件并确认 DSH 提供设置服务。",
                    409 => DshExternalTools.L.IsEnglish ? "Settings changed. Refresh first." : "设置或桥接实例已变化，请刷新。",
                    _ => DshExternalTools.L.IsEnglish ? "DSH rejected this setting." : "DSH 拒绝了此操作，请检查参数。"
                });
            using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return data.RootElement.Clone();
        }

        /// <summary>When off, DSH handles approvals directly.</summary>
        public async Task<string> SetNotificationsAsync(bool enabled)
        {
            var peer = endpoint;
            if (peer == null) return "桥接插件未连接";
            try
            {
                string body = JsonSerializer.Serialize(new Dictionary<string, object> { { "notifications", enabled } });
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/config"))
                {
                    request.Headers.Add("x-toolbox-token", peer.Token);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (response.IsSuccessStatusCode && doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean()) return null;
                            return "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        }
                    }
                }
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }
    }

    public enum BridgeState
    {
        NotInstalled,
        Stopped,
        Running
    }

    /// <summary>Read-only probe for the status capsule; /health does not mark a client as present.</summary>
    public static class BridgeProbe
    {
        private static readonly HttpClient http = CreateProbeClient();

        private static HttpClient CreateProbeClient()
        {
            var client = BridgeEndpoint.CreateClient(TimeSpan.FromMilliseconds(1500));
            client.MaxResponseContentBufferSize = 16 * 1024;
            return client;
        }

        public static async Task<BridgeState> CheckAsync(string profile)
        {
            if (string.IsNullOrEmpty(profile) || !BridgeInstaller.IsInstalled(profile)) return BridgeState.NotInstalled;
            return await DiscoverAsync(CancellationToken.None) != null ? BridgeState.Running : BridgeState.Stopped;
        }

        // A stale bridge.json may point at a reused port. Check the public identity
        // before sending credentials. This is a consistency check, not authentication.
        internal static async Task<BridgeEndpoint> DiscoverAsync(CancellationToken stop)
        {
            try
            {
                if (!File.Exists(BridgeClient.BridgeFile)) return null;
                using var doc = JsonDocument.Parse(File.ReadAllText(BridgeClient.BridgeFile, Encoding.UTF8));
                var state = doc.RootElement;
                int port = state.GetProperty("port").GetInt32();
                int pid = state.GetProperty("pid").GetInt32();
                string version = state.GetProperty("version").GetString();
                string token = state.GetProperty("token").GetString();
                if (port is < 1 or > 65535 || pid <= 0 || string.IsNullOrWhiteSpace(token) ||
                    string.IsNullOrWhiteSpace(version) || state.GetProperty("name").GetString() != BridgeInstaller.PackageName)
                    return null;

                string url = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
                using var response = await http.GetAsync(url + "/health", stop);
                if (!response.IsSuccessStatusCode) return null;
                using var health = JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop));
                var info = health.RootElement;
                if (!info.GetProperty("ok").GetBoolean() || info.GetProperty("name").GetString() != BridgeInstaller.PackageName ||
                    info.GetProperty("pid").GetInt32() != pid || info.GetProperty("version").GetString() != version)
                    return null;

                int protocol = state.TryGetProperty("settingsProtocol", out var value) &&
                    value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : 0;
                return new BridgeEndpoint(url, token, version, protocol);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
                or InvalidOperationException or KeyNotFoundException or FormatException or HttpRequestException or OperationCanceledException)
            {
                return null;
            }
        }
    }
}

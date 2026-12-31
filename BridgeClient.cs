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
    internal sealed record BridgeCapabilities(bool Events, bool Send, bool Approval, bool Timeline,
        bool Notifications, bool Composer, bool Settings);

    /// <summary>Pure parsing of the bridge discovery contract. No network or file access.</summary>
    internal static class BridgeProtocol
    {
        private static int Number(JsonElement obj, string key) => obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.Number && val.TryGetInt32(out int n) ? n : 0;

        internal static bool TryNegotiate(JsonElement state, JsonElement health, out int settingsProtocol,
            out BridgeCapabilities capabilities)
        {
            settingsProtocol = 0;
            capabilities = null;
            if (state.ValueKind != JsonValueKind.Object || health.ValueKind != JsonValueKind.Object) return false;
            settingsProtocol = Number(state, "settingsProtocol");
            if (health.TryGetProperty("settingsProtocol", out _))
            {
                int healthProtocol = Number(health, "settingsProtocol");
                // Conflicting declarations disable settings until the host is refreshed.
                settingsProtocol = state.TryGetProperty("settingsProtocol", out _) && settingsProtocol != healthProtocol ? 0 : healthProtocol;
            }
            if (!health.TryGetProperty("capabilities", out var advertised))
            {
                // Legacy bridges predate capability discovery. Settings retain their original gate.
                capabilities = new BridgeCapabilities(true, true, true, true, true, true, settingsProtocol == 1);
                return true;
            }
            if (advertised.ValueKind != JsonValueKind.Object || Number(advertised, "protocol") != 1) return false;
            bool Has(string key) => advertised.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
            capabilities = new BridgeCapabilities(Has("events"), Has("send"), Has("approval"), Has("timeline"),
                Has("notifications"), Has("composer"), Has("settings") && settingsProtocol == 1);
            return capabilities.Events;
        }

        internal static bool IsLiveApproval(BridgeEvent ev, long now) => ev != null &&
            !string.IsNullOrWhiteSpace(ev.ApprovalId) && !string.IsNullOrWhiteSpace(ev.SessionId) &&
            !string.IsNullOrWhiteSpace(ev.ToolName) && !string.IsNullOrWhiteSpace(ev.Command) && ev.ExpiresAt > now;
    }

    /// <summary>Accept each navigation request at most once per bridge instance.</summary>
    internal sealed class BridgeOpenSessionGate
    {
        private readonly HashSet<Guid> seen = new();

        internal void Reset() => seen.Clear();

        internal bool Accept(BridgeEvent ev, long now, bool firstPoll)
        {
            if (ev == null || ev.Type != "toolbox-open-session" || string.IsNullOrWhiteSpace(ev.SessionId) ||
                !Guid.TryParseExact(ev.RequestId, "D", out Guid id) || id == Guid.Empty) return false;
            // Keep IDs across reconnects to the same peer, including requests in its first batch.
            // Stop accepting navigation if the set fills, so an evicted ID cannot be replayed.
            if (seen.Count >= 65536 || !seen.Add(id)) return false;
            return !firstPoll && ev.T > 0 && ev.T <= now && now - ev.T <= 8000;
        }
    }

    internal sealed record BridgeEndpoint(string BaseUrl, string Token, string Version, int SettingsProtocol, BridgeCapabilities Capabilities)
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
        public long T;
        public string RequestId;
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
        public const string ExpectedVersion = "preview1fix1beta2";
        internal const string DisplayVersion = "Preview 1 fix 1 beta 2";
        internal static string VersionLabel(string version) => version == ExpectedVersion ? DisplayVersion : version;

        private readonly HttpClient http = BridgeEndpoint.CreateClient(TimeSpan.FromSeconds(8));
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private volatile BridgeEndpoint endpoint;
        private long lastId;
        private string cursorToken;
        private string cursorUrl;
        private int connected;
        private int running;
        private string statusNote = "";
        // A decision may only target the connection that delivered the request.
        private readonly object approvalLock = new object();
        private readonly Dictionary<string, (string Url, string Token, long ExpiresAt)> approvals = new();
        private readonly Dictionary<string, long> seenApprovals = new();
        private readonly BridgeOpenSessionGate openSessionGate = new();
        private bool firstPoll = true;

        public bool Connected { get { return Volatile.Read(ref connected) == 1; } }
        public int SettingsProtocol { get; private set; }
        public string BridgeVersion { get; private set; }
        public string StatusNote { get { return statusNote; } }
        public long LastId { get { return Interlocked.Read(ref lastId); } }

        public event Action<BridgeEvent> EventReceived;
        public event Action ConnectionChanged;

        private static string Text(string chinese, string english) => DshExternalTools.L.IsEnglish ? english : chinese;

        private static string UncertainResult(Exception error, string chinese, string english) =>
            Text(chinese, english) + " " + error.Message;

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
            if (cursorToken != peer.Token || cursorUrl != peer.BaseUrl)
            {
                Interlocked.Exchange(ref lastId, 0);
                lock (approvalLock) seenApprovals.Clear();
                openSessionGate.Reset();
                cursorToken = peer.Token;
                cursorUrl = peer.BaseUrl;
            }
            BridgeVersion = peer.Version;
            SettingsProtocol = peer.SettingsProtocol;
            endpoint = peer;
            firstPoll = true;
            return true;
        }

        private void Disconnect()
        {
            lock (approvalLock)
            {
                endpoint = null;
                approvals.Clear();
            }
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
                        SetConnected(false, Text("未连接：等待 DSH 加载桥接插件…", "Disconnected. Waiting for DSH to load the bridge…"));
                        await Task.Delay(1200, stop);
                        continue;
                    }

                    var peer = endpoint;
                    if (!BridgeProbe.MatchesCurrentState(peer))
                    {
                        Disconnect();
                        SetConnected(false, Text("桥接实例已变化，正在重新连接…", "Bridge instance changed. Reconnecting…"));
                        continue;
                    }
                    using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
                               peer.BaseUrl + "/events?since=" + Interlocked.Read(ref lastId).ToString(CultureInfo.InvariantCulture)))
                    {
                        request.Headers.Add("x-toolbox-token", peer.Token);
                        request.Headers.Add("x-toolbox-session-link", "1");
                        using (HttpResponseMessage response = await http.SendAsync(request, stop))
                        {
                            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                            {
                                Disconnect();
                                SetConnected(false, Text("未授权：令牌已失效，等待桥接插件重新写入", "Authorization expired. Waiting for the bridge to refresh its token."));
                                await Task.Delay(800, stop);
                                continue;
                            }
                            response.EnsureSuccessStatusCode();
                            string json = await response.Content.ReadAsStringAsync();
                            using (JsonDocument doc = JsonDocument.Parse(json))
                            {
                                JsonElement root = doc.RootElement;
                                long previous = Interlocked.Read(ref lastId);
                                if (!root.TryGetProperty("lastId", out JsonElement lid) || !lid.TryGetInt64(out long next) || next < 0 ||
                                    !root.TryGetProperty("events", out JsonElement eventArray) || eventArray.ValueKind != JsonValueKind.Array)
                                    throw new InvalidDataException("Invalid bridge event response");
                                // A restarted event stream can reuse a cursor. Read it again from zero,
                                // without ever presenting old approvals as new requests.
                                if (next < previous)
                                {
                                    Interlocked.Exchange(ref lastId, 0);
                                    lock (approvalLock) approvals.Clear();
                                    firstPoll = true;
                                    continue;
                                }
                                // Validate the complete envelope before committing its cursor or dispatching events.
                                // Early responses may include already-seen IDs; never dispatch an ID twice.
                                var batch = new List<BridgeEvent>();
                                long accepted = previous;
                                foreach (JsonElement item in eventArray.EnumerateArray())
                                {
                                    var ev = Parse(item);
                                    if (ev.Id <= 0 || ev.Id > next || string.IsNullOrWhiteSpace(ev.Type))
                                        throw new InvalidDataException("Invalid bridge event");
                                    if (ev.Id <= previous) continue;
                                    if (ev.Id <= accepted) throw new InvalidDataException("Repeated or unordered bridge event");
                                    batch.Add(ev);
                                    accepted = ev.Id;
                                }
                                Interlocked.Exchange(ref lastId, next);
                                foreach (var ev in batch)
                                {
                                    if (ev.Type == "toolbox-open-session" &&
                                        !openSessionGate.Accept(ev, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), firstPoll)) continue;
                                    if (ev.Type == "approval")
                                    {
                                        // Never surface approvals from a backlog after connecting or reconnecting.
                                        if (!peer.Capabilities.Approval ||
                                            !BridgeProtocol.IsLiveApproval(ev, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())) continue;
                                        lock (approvalLock)
                                        {
                                            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                                            foreach (string id in new List<string>(approvals.Keys))
                                                if (approvals[id].ExpiresAt <= now) approvals.Remove(id);
                                            foreach (string id in new List<string>(seenApprovals.Keys))
                                                if (seenApprovals[id] <= now) seenApprovals.Remove(id);
                                            // A new event ID does not authorize a previously seen request again.
                                            if (seenApprovals.ContainsKey(ev.ApprovalId)) continue;
                                            seenApprovals.Add(ev.ApprovalId, ev.ExpiresAt);
                                            if (firstPoll) continue;
                                            approvals[ev.ApprovalId] = (peer.BaseUrl, peer.Token, ev.ExpiresAt);
                                        }
                                    }
                                    else if (ev.Type == "approval-ended" && ev.ApprovalId != null)
                                    {
                                        lock (approvalLock) approvals.Remove(ev.ApprovalId);
                                    }
                                    Dispatch(ev);
                                }
                                firstPoll = false;
                            }
                        }
                    }

                    string note = BridgeVersion == ExpectedVersion
                        ? Text("已连接 · ", "Connected · ") + DisplayVersion
                        : Text("已连接，但桥接插件版本与工具箱不一致", "Connected, but bridge and toolbox versions differ") +
                            " · " + (VersionLabel(BridgeVersion) ?? "?") + " / " + DisplayVersion;
                    SetConnected(true, note);
                    await Task.Delay(250, stop);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    Disconnect();
                    SetConnected(false, Text("未连接：等待桥接插件…", "Disconnected. Waiting for the bridge…"));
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
            ev.RequestId = GetString(item, "requestId");
            if (item.TryGetProperty("t", out JsonElement time) && time.ValueKind == JsonValueKind.Number && time.TryGetInt64(out long milliseconds))
                ev.T = milliseconds;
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
            if (peer == null) return Text("桥接插件未连接", "Bridge is disconnected.");
            if (!peer.Capabilities.Send) return Text("桥接插件不支持发送，请更新桥接插件", "Update the bridge to send messages.");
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
                return UncertainResult(error, "发送结果未知，请先在 DSH 中检查，避免重复发送。",
                    "The send result is unknown. Check DSH before sending again to avoid duplicates.");
            }
        }

        public async Task<string> RespondApprovalAsync(string approvalId, string outcome)
        {
            BridgeEndpoint peer;
            lock (approvalLock)
            {
                peer = endpoint;
                if (peer == null || !Connected || !peer.Capabilities.Approval || !BridgeProbe.MatchesCurrentState(peer) || string.IsNullOrEmpty(approvalId) ||
                    !approvals.TryGetValue(approvalId, out var request) || request.Url != peer.BaseUrl ||
                    request.Token != peer.Token || request.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                    return Text("授权请求已失效，请在 DSH 中检查", "This approval has expired or the bridge changed. Check DSH.");
                if (outcome is not ("allowed-once" or "rejected" or "cancelled")) return Text("无效的授权结果", "Invalid approval outcome.");
                // Consume before sending. A timeout has an unknown outcome and must never be retried.
                approvals.Remove(approvalId);
            }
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
                return UncertainResult(error, "授权结果未知，请在 DSH 中检查。",
                    "The approval result is unknown. Check DSH.");
            }
        }

        public void Dispose()
        {
            try { cts.Cancel(); } catch { }
            Disconnect();
            SetConnected(false, Text("桥接已关闭", "Bridge closed."));
            try { http.Dispose(); } catch { }
        }

        /// <summary>Fetches the current task-tree view for a session (used when the HUD opens/switches).</summary>
        public async Task<string> FetchTimelineAsync(string sessionId)
        {
            var peer = endpoint;
            if (peer == null || !peer.Capabilities.Timeline) return null;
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
            if (peer == null || !Connected) throw new InvalidOperationException(Text("桥接插件未连接", "Bridge is disconnected."));
            if (!peer.Capabilities.Composer) throw new NotSupportedException(DshExternalTools.L.IsEnglish
                ? "Update the bridge to use the composer." : "请更新桥接插件以使用输入框功能。");
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/composer");
                request.Headers.Add("x-toolbox-token", peer.Token);
                request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(payload));
                request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                using var response = await composerHttp.SendAsync(request, cts.Token);
                if ((int)response.StatusCode == 404)
                    throw new NotSupportedException(Text("请从工具箱离线重装内置桥接插件并重启 DSH。", "Reinstall the bundled bridge and restart DSH."));
                var result = JsonNode.Parse(await response.Content.ReadAsStringAsync());
                if (!response.IsSuccessStatusCode || result?["ok"]?.GetValue<bool>() != true)
                    throw new InvalidOperationException(result?["error"]?.ToString() ?? response.ReasonPhrase ?? Text("桥接请求失败。", "Bridge request failed."));
                return result;
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
            {
                throw new InvalidOperationException(UncertainResult(error, "输入框请求结果未知，请先在 DSH 中检查。",
                    "The composer request result is unknown. Check DSH first."), error);
            }
        }

        public async Task<JsonElement> SettingsAsync(object payload)
        {
            var peer = endpoint;
            if (!Connected || peer == null) throw new InvalidOperationException(Text("桥接插件未连接", "Bridge is disconnected."));
            if (!peer.Capabilities.Settings || peer.SettingsProtocol != 1) throw new InvalidOperationException(DshExternalTools.L.IsEnglish
                ? $"Bridge {VersionLabel(BridgeVersion)} does not advertise settings protocol 1. Install bridge {DisplayVersion} and restart DSH."
                : $"桥接插件 {VersionLabel(BridgeVersion)} 未声明设置协议 1，请安装 {DisplayVersion} 版桥接插件并重启 DSH。");
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, peer.BaseUrl + "/settings");
                request.Headers.Add("x-toolbox-token", peer.Token);
                request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
                using var response = await http.SendAsync(request, cts.Token);
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException((int)response.StatusCode switch
                    {
                        404 or 501 => Text("请更新桥接插件并确认 DSH 提供设置服务。", "Update the bridge or enable DSH settings support."),
                        409 => Text("设置或桥接实例已变化，请刷新。", "Settings or the bridge instance changed. Refresh first."),
                        _ => Text("DSH 拒绝了此操作，请检查参数。", "DSH rejected this setting. Check the parameters.")
                    });
                using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return data.RootElement.Clone();
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
            {
                throw new InvalidOperationException(UncertainResult(error, "设置请求结果未知，请刷新后检查。",
                    "The settings request result is unknown. Refresh to check."), error);
            }
        }

        /// <summary>When off, DSH handles approvals directly.</summary>
        public async Task<string> SetNotificationsAsync(bool enabled)
        {
            var peer = endpoint;
            if (peer == null) return Text("桥接插件未连接", "Bridge is disconnected.");
            if (!peer.Capabilities.Notifications) return Text("桥接插件不支持通知设置", "The bridge does not support notification settings.");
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
                return UncertainResult(error, "通知设置结果未知，请检查桥接状态。", "The notification setting result is unknown. Check the bridge status.");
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

        public static async Task<BridgeState> CheckAsync(string profile, CancellationToken stop = default)
        {
            if (string.IsNullOrEmpty(profile) || !BridgeInstaller.IsInstalled(profile)) return BridgeState.NotInstalled;
            return await DiscoverAsync(stop) != null ? BridgeState.Running : BridgeState.Stopped;
        }

        // The state file may be replaced while the old server is still responding.
        // Stop using that server as soon as the current instance changes.
        internal static bool MatchesCurrentState(BridgeEndpoint peer)
        {
            if (peer == null) return false;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(BridgeClient.BridgeFile, Encoding.UTF8));
                var state = doc.RootElement;
                int port = state.GetProperty("port").GetInt32();
                return state.GetProperty("name").GetString() == BridgeInstaller.PackageName &&
                    state.GetProperty("version").GetString() == peer.Version && state.GetProperty("token").GetString() == peer.Token &&
                    peer.BaseUrl == "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
                or KeyNotFoundException or FormatException or OverflowException) { return false; }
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

                if (!BridgeProtocol.TryNegotiate(state, info, out int protocol, out var capabilities)) return null;
                return new BridgeEndpoint(url, token, version, protocol, capabilities);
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

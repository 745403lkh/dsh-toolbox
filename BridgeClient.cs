using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WpfShell
{
    public class BridgeEvent
    {
        public long Id;
        public string Type;
        public string SessionId;
        public string Text;
        public string ApprovalId;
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
        public const string ExpectedVersion = "1.5.2";

        private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private string baseUrl;
        private string token;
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

        private bool LoadBridge()
        {
            try
            {
                if (!File.Exists(BridgeFile)) return false;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(BridgeFile, Encoding.UTF8)))
                {
                    JsonElement root = doc.RootElement;
                    int port = root.GetProperty("port").GetInt32();
                    string value = root.GetProperty("token").GetString();
                    string version = root.TryGetProperty("version", out JsonElement v) ? v.GetString() : "";
                    if (port <= 0 || string.IsNullOrEmpty(value)) return false;
                    baseUrl = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
                    if (cursorToken != value)
                    {
                        Interlocked.Exchange(ref lastId, 0);
                        cursorToken = value;
                    }
                    token = value;
                    BridgeVersion = version;
                    SettingsProtocol = root.TryGetProperty("settingsProtocol", out var protocol) &&
                        protocol.ValueKind == JsonValueKind.Number && protocol.TryGetInt32(out int n) ? n : 0;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private void Reset()
        {
            baseUrl = null;
            token = null;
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
                    if (baseUrl == null && !LoadBridge())
                    {
                        SetConnected(false, "未连接：等待 DSH 加载桥接插件…");
                        await Task.Delay(1200, stop);
                        continue;
                    }

                    using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
                               baseUrl + "/events?since=" + Interlocked.Read(ref lastId).ToString(CultureInfo.InvariantCulture)))
                    {
                        request.Headers.Add("x-toolbox-token", token);
                        using (HttpResponseMessage response = await http.SendAsync(request, stop))
                        {
                            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                            {
                                Reset();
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
                    Reset();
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

        public async Task<string> SendAsync(string sessionId, string text)
        {
            if (baseUrl == null) return "桥接插件未连接";
            try
            {
                string body = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    { "sessionId", sessionId },
                    { "text", text },
                    { "mode", "queue" }
                });
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/send"))
                {
                    request.Headers.Add("x-toolbox-token", token);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean()) return null;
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
            if (baseUrl == null) return "桥接插件未连接";
            try
            {
                string body = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    { "id", approvalId },
                    { "outcome", outcome }
                });
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/approval"))
                {
                    request.Headers.Add("x-toolbox-token", token);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean()) return null;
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
            if (baseUrl == null) return null;
            try
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
                           baseUrl + "/timeline?sessionId=" + Uri.EscapeDataString(sessionId ?? "")))
                {
                    request.Headers.Add("x-toolbox-token", token);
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

        /// <summary>Toolbox "notifications" switch: the bridge stops claiming approvals when off.</summary>
        public async Task<JsonElement> SettingsAsync(object payload)
        {
            if (!Connected || baseUrl == null) throw new InvalidOperationException("Bridge offline");
            if (SettingsProtocol != 1) throw new InvalidOperationException(DshExternalTools.L.IsEnglish
                ? $"Bridge {BridgeVersion} does not advertise settings protocol 1. Install bridge {ExpectedVersion} and restart DSH."
                : $"桥接插件 {BridgeVersion} 未声明设置协议 1，请安装 {ExpectedVersion} 版桥接插件并重启 DSH。");
            using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/settings");
            request.Headers.Add("x-toolbox-token", token);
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

        public async Task<string> SetNotificationsAsync(bool enabled)
        {
            if (baseUrl == null) return "桥接插件未连接";
            try
            {
                string body = JsonSerializer.Serialize(new Dictionary<string, object> { { "notifications", enabled } });
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/config"))
                {
                    request.Headers.Add("x-toolbox-token", token);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.GetBoolean()) return null;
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
        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(1500) };

        public static async Task<BridgeState> CheckAsync(string profile)
        {
            try
            {
                if (string.IsNullOrEmpty(profile) || !BridgeInstaller.IsInstalled(profile)) return BridgeState.NotInstalled;
                if (!File.Exists(BridgeClient.BridgeFile)) return BridgeState.Stopped;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(BridgeClient.BridgeFile, Encoding.UTF8)))
                {
                    JsonElement root = doc.RootElement;
                    int port = root.GetProperty("port").GetInt32();
                    string token = root.GetProperty("token").GetString();
                    using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
                               "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/health"))
                    {
                        if (!string.IsNullOrEmpty(token)) request.Headers.Add("x-toolbox-token", token);
                        using (HttpResponseMessage response = await http.SendAsync(request))
                            return response.IsSuccessStatusCode ? BridgeState.Running : BridgeState.Stopped;
                    }
                }
            }
            catch
            {
                return BridgeState.Stopped;
            }
        }
    }
}

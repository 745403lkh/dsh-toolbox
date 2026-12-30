// Run the desktop HTTP entry points without WPF, DSH or a real profile.
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using WpfShell;

internal static class LoopbackChecks
{
    internal static async Task<int> RunAsync()
    {
        // The peer must report the package identity shipped by the JS bridge, independently of the client.
        using var package = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "bridge-package.json")));
        var name = package.RootElement.GetProperty("name").GetString();
        var version = package.RootElement.GetProperty("version").GetString();
        if (name != BridgeInstaller.PackageName || version != BridgeClient.ExpectedVersion)
        {
            Console.Error.WriteLine($"FAIL bundled bridge {name}@{version} differs from desktop {BridgeInstaller.PackageName}@{BridgeClient.ExpectedVersion}");
            return 1;
        }
        Console.WriteLine($"PASS bridge package matches desktop {name}@{version}");
        var previous = Environment.GetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR");
        var root = Directory.CreateTempSubdirectory("toolbox-loopback-").FullName;
        Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", root);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var pid = Environment.ProcessId;
        var failures = 0;
        void Check(bool ok, string label)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
            if (!ok) failures++;
        }

        async Task<string> Reply(object data, bool redirect = false)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
            using var stream = socket.GetStream();
            using var reader = new StreamReader(stream, Encoding.Latin1); // one character per wire byte
            var headers = new List<string>();
            while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 } line) headers.Add(line);
            var size = headers.FirstOrDefault(h => h.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
            if (size != null) await reader.ReadBlockAsync(new char[int.Parse(size.Split(':')[1])].AsMemory(), timeout.Token);
            var body = JsonSerializer.Serialize(data);
            var status = redirect && headers[0].StartsWith("POST /send ")
                ? $"307 Temporary Redirect\r\nLocation: http://127.0.0.1:{port}/unexpected"
                : "200 OK";
            var response = $"HTTP/1.1 {status}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response), timeout.Token);
            return string.Join("\n", headers);
        }

        try
        {
            var openGate = new BridgeOpenSessionGate();
            long clock = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            BridgeEvent Open(string id, long time, string session = "session") => new BridgeEvent
                { Type = "toolbox-open-session", SessionId = session, T = time, RequestId = id };
            string requestId = Guid.NewGuid().ToString();
            Check(!openGate.Accept(Open(requestId, clock), clock, true), "first poll does not navigate");
            Check(!openGate.Accept(Open(requestId, clock), clock, false), "backlog request cannot replay");
            requestId = Guid.NewGuid().ToString();
            Check(openGate.Accept(Open(requestId, clock), clock, false), "fresh open session accepted");
            Check(!openGate.Accept(Open(requestId, clock), clock, false), "duplicate open session rejected");
            Check(!openGate.Accept(Open(Guid.NewGuid().ToString(), clock - 8001), clock, false), "stale open session rejected");
            Check(!openGate.Accept(Open(Guid.NewGuid().ToString(), clock + 1), clock, false), "future open session rejected");
            Check(!openGate.Accept(Open("invalid", clock), clock, false) &&
                !openGate.Accept(Open(Guid.NewGuid().ToString(), clock, ""), clock, false) &&
                !openGate.Accept(Open(Guid.NewGuid().ToString(), 0), clock, false), "incomplete open session rejected");

            File.WriteAllText(Path.Combine(root, "package.json"),
                JsonSerializer.Serialize(new { dsh = new { profile = new { bundles = new[] { name } } } }));
            File.WriteAllText(BridgeClient.BridgeFile, JsonSerializer.Serialize(new { name, version, pid, port, token = "test", settingsProtocol = 0 }));

            var installer = Directory.CreateDirectory(Path.Combine(root, "installer")).FullName;
            string manifest = Path.Combine(installer, "package.json");
            File.Copy(Path.Combine(root, "package.json"), manifest);
            using (DshExternalTools.ToolboxWriteLock.Profile(installer))
            {
                Check(!BridgeInstaller.Uninstall(installer, out _) && BridgeInstaller.IsInstalled(installer) &&
                    !Directory.EnumerateFiles(installer, "*.bak-toolbox-*").Any(), "bridge removal respects the profile lock");
                Check(!BridgeInstaller.Install(installer, out _) && !Directory.Exists(Path.Combine(installer, "node_modules")),
                    "bridge installation defers before creating a link or backup");
            }
            Check(BridgeInstaller.Uninstall(installer, out _) && !BridgeInstaller.IsInstalled(installer),
                "bridge removal succeeds after the profile writer finishes");
            var probe = BridgeProbe.CheckAsync(root);
            var headers = await Reply(new { ok = true, name, version, pid });
            Check(await probe == BridgeState.Running, "matching bridge is online");
            Check(headers.StartsWith("GET /health ") && !headers.Contains("x-toolbox-token", StringComparison.OrdinalIgnoreCase),
                "public health probe omits the token");
            var discovery = BridgeProbe.DiscoverAsync(CancellationToken.None);
            await Reply(new { ok = true, name, version, pid, settingsProtocol = 1,
                capabilities = new { protocol = 1, events = true, send = false, approval = true, composer = false, settings = true } });
            var negotiated = await discovery;
            Check(negotiated != null && !negotiated.Capabilities.Send && !negotiated.Capabilities.Composer &&
                negotiated.Capabilities.Approval && !negotiated.Capabilities.Settings,
                "advertised features are honored and conflicting settings versions are disabled");
            discovery = BridgeProbe.DiscoverAsync(CancellationToken.None);
            await Reply(new { ok = true, name, version, pid, capabilities = new { protocol = 99, events = true } });
            Check(await discovery == null, "unknown capability protocol is rejected");
            discovery = BridgeProbe.DiscoverAsync(CancellationToken.None);
            await Reply(new { ok = true, name, version, pid });
            negotiated = await discovery;
            Check(negotiated != null && negotiated.Capabilities.Send && negotiated.Capabilities.Composer &&
                !negotiated.Capabilities.Settings, "legacy bridge retains established endpoints without settings support");
            foreach (var (label, body) in new (string, object)[] {
                ("missing identity", new { ok = true }),
                ("stale process", new { ok = true, name, version, pid = pid + 1 }),
                ("version mismatch", new { ok = true, name, version = "other", pid }),
                ("unrelated service", new { ok = true, name = "other", version, pid })
            })
            {
                probe = BridgeProbe.CheckAsync(root);
                await Reply(body);
                Check(await probe == BridgeState.Stopped, "offline on " + label);
            }

            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                bool observed = false;
                try { await BridgeProbe.CheckAsync(root, cancelled.Token); }
                catch (OperationCanceledException) { observed = true; }
                Check(observed, "closed-window bridge status probe can cancel without a request");
            }

            using var client = new BridgeClient();
            var received = new TaskCompletionSource<BridgeEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            var approvalIds = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var opens = new System.Collections.Concurrent.ConcurrentQueue<BridgeEvent>();
            client.EventReceived += ev => {
                if (ev.Type == "approval") { approvalIds.Enqueue(ev.ApprovalId); received.TrySetResult(ev); }
                if (ev.Type == "toolbox-open-session") opens.Enqueue(ev);
            };
            var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            client.ConnectionChanged += () => { if (client.Connected) connected.TrySetResult(); };
            client.Start();
            headers = await Reply(new { ok = true, name, version, pid });
            Check(headers.StartsWith("GET /health ") && !headers.Contains("x-toolbox-token", StringComparison.OrdinalIgnoreCase),
                "client checks the peer before authenticating");
            headers = await Reply(new { ok = true, lastId = 5, events = Array.Empty<object>() });
            await connected.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(headers.StartsWith("GET /events?since=0 ") && headers.Contains("x-toolbox-token: test", StringComparison.OrdinalIgnoreCase)
                && client.LastId == 5, "authenticated polling");

            var send = client.SendAsync("session", "hello");
            headers = await Reply(new { ok = true }, redirect: true);
            if (headers.StartsWith("GET /events")) headers = await Reply(new { ok = true }, redirect: true);
            Check(headers.StartsWith("POST /send "), "HUD send endpoint");
            // The next request should be a poll, never a replay of the POST.
            var next = await Reply(new { ok = true, lastId = 5, events = Array.Empty<object>() });
            Check(!next.Contains("/unexpected"), "no redirected request");
            Check(await send != null, "redirect cannot report send success");

            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds();
            await Reply(new { ok = true, lastId = 6, events = new[] { new {
                id = 6, type = "approval", approvalId = "live", sessionId = "session", toolName = "test",
                command = "test command", expiresAt } } });
            var approval = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(approval.ApprovalId == "live", "live approval delivered");
            Check(await client.RespondApprovalAsync("unknown", "allowed-once") != null, "unknown approval rejected locally");
            var answer = client.RespondApprovalAsync("live", "allowed-once");
            int polls = 0;
            do
            {
                headers = await Reply(new { ok = true, lastId = 6, events = Array.Empty<object>() });
            } while (headers.StartsWith("GET /events?since=") && ++polls < 10);
            if (!headers.StartsWith("POST /approval ")) throw new Exception("Approval request was not received");
            Check(headers.StartsWith("POST /approval ") && await answer == null, "live approval submitted once");
            Check(await client.RespondApprovalAsync("live", "allowed-once") != null, "approval cannot be resubmitted");

            // A malformed poll forces rediscovery. A buffered approval from the first poll
            // after reconnect must never be shown or answered.
            headers = await Reply(new { ok = true });
            Check(headers.StartsWith("GET /events?since="), "malformed poll triggers reconnect");
            headers = await Reply(new { ok = true, name, version, pid });
            Check(headers.StartsWith("GET /health "), "reconnect verifies peer identity");
            headers = await Reply(new { ok = true, lastId = 7, events = new[] { new {
                id = 7, type = "approval", approvalId = "backlog", sessionId = "session", toolName = "test",
                command = "test command", expiresAt } } });
            Check(headers.StartsWith("GET /events?since=6 "), "reconnect preserves cursor for same peer");
            headers = await Reply(new { ok = true, lastId = 7, events = Array.Empty<object>() });
            Check(headers.StartsWith("GET /events?since=7 "), "reconnect never submits a backlogged approval");
            Check(!approvalIds.Contains("backlog") && await client.RespondApprovalAsync("backlog", "allowed-once") != null,
                "backlogged approval is neither displayed nor answerable");

            // A valid fresh event ID cannot grant a previously consumed approval again.
            await Reply(new { ok = true, lastId = 9, events = new[] { new {
                id = 8, type = "approval", approvalId = "live", sessionId = "session", toolName = "test",
                command = "test command", expiresAt }, new {
                id = 9, type = "approval", approvalId = "backlog", sessionId = "session", toolName = "test",
                command = "test command", expiresAt } } });
            headers = await Reply(new { ok = true, lastId = 9, events = Array.Empty<object>() });
            Check(headers.StartsWith("GET /events?since=9 ") && approvalIds.Count(id => id == "live") == 1 &&
                await client.RespondApprovalAsync("live", "allowed-once") != null,
                "replayed approval under a new event ID cannot be answered again");
            Check(!approvalIds.Contains("backlog") && await client.RespondApprovalAsync("backlog", "allowed-once") != null,
                "replayed backlog under a new event ID cannot be answered");

            // The complete batch must be checked before delivering any event or advancing the cursor.
            var duplicate = new { id = 10, type = "approval", approvalId = "duplicate", sessionId = "session",
                toolName = "test", command = "test command", expiresAt };
            await Reply(new { ok = true, lastId = 10, events = new[] { duplicate, duplicate } });
            headers = await Reply(new { ok = true, name, version, pid });
            Check(headers.StartsWith("GET /health ") && client.LastId == 9 &&
                !approvalIds.Contains("duplicate"), "duplicate event rejects whole batch without advancing cursor");
            headers = await Reply(new { ok = true, lastId = 10, events = Array.Empty<object>() });
            Check(headers.StartsWith("GET /events?since=9 "), "duplicate batch reconnect resumes the last verified cursor");
            Check(headers.Contains("x-toolbox-session-link: 1", StringComparison.OrdinalIgnoreCase),
                "authenticated event poll advertises session navigation");
            long t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string openId = Guid.NewGuid().ToString();
            await Reply(new { ok = true, lastId = 15, events = new[] {
                new { id = 11, type = "toolbox-open-session", sessionId = "session", t, requestId = openId },
                new { id = 12, type = "toolbox-open-session", sessionId = "session", t, requestId = openId },
                new { id = 13, type = "toolbox-open-session", sessionId = "session", t = t - 8001, requestId = Guid.NewGuid().ToString() },
                new { id = 14, type = "toolbox-open-session", sessionId = "", t, requestId = Guid.NewGuid().ToString() },
                new { id = 15, type = "message", sessionId = "session", t, requestId = "" } } });
            headers = await Reply(new { ok = true, lastId = 15, events = Array.Empty<object>() });
            Check(headers.StartsWith("GET /events?since=15 ") && opens.Count == 1 &&
                opens.TryPeek(out var opened) && opened.SessionId == "session" && opened.T == t && opened.RequestId == openId,
                "poll dispatches only fresh unique navigation with its identity and timestamp");
        }
        finally
        {
            Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", previous);
            Directory.Delete(root, true);
        }
        return failures == 0 ? 0 : 1;
    }
}

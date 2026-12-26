// Run the desktop HTTP entry points without WPF, DSH or a real profile.
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using WpfShell;

var root = Directory.CreateTempSubdirectory("toolbox-loopback-").FullName;
Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", root);
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
var port = ((IPEndPoint)listener.LocalEndpoint).Port;
var name = BridgeInstaller.PackageName;
var version = BridgeClient.ExpectedVersion;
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
    File.WriteAllText(Path.Combine(root, "package.json"),
        JsonSerializer.Serialize(new { dsh = new { profile = new { bundles = new[] { name } } } }));
    File.WriteAllText(BridgeClient.BridgeFile, JsonSerializer.Serialize(new { name, version, pid, port, token = "test" }));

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

    using var client = new BridgeClient();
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
}
finally
{
    Directory.Delete(root, true);
}
return failures == 0 ? 0 : 1;

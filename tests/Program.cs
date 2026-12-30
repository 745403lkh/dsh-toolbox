using DshExternalTools;
using WpfShell;
using System.Text.Json;
using System.Text;
using System.Net;
using System.Net.Sockets;
using ZstdSharp;

if (args.Contains("--loopback"))
{
    Environment.ExitCode = await LoopbackChecks.RunAsync();
    return;
}
if (args.Contains("--ui-check") || args.Contains("--window-check"))
{
    AppearanceChecks.Run(args.Contains("--window-check"));
    return;
}
PageStateChecks.Run();
FeatureViewModelChecks.Run();
MaintenanceViewModelChecks.Run();
SessionCommandChecks.Run();
HudViewModelChecks.Run();

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
static void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or OperationCanceledException)
    { Console.WriteLine("PASS " + name + " (" + e.Message + ")"); return; }
    throw new Exception("Not rejected: " + name);
}

static void TestEmbeddedBridge(string root)
{
    string Dir(string rel) => Directory.CreateDirectory(Path.Combine(root, rel)).FullName;
    Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR",root);
    var bridgeProfile = Dir("bridge profile & test");
    var bridgeManifest = Path.Combine(bridgeProfile, "package.json");
    var link = Path.Combine(bridgeProfile, "node_modules", BridgeInstaller.PackageName);
    var original = """{"dsh":{"profile":{"bundles":["keep"]}},"dependencies":{"keep":"1"}}""";
    File.WriteAllText(bridgeManifest, original);
    int targetChecks = 0;
    Check(!BridgeInstaller.Install(bridgeProfile, out _, verifyTarget: () =>
        { if (++targetChecks == 2) throw new IOException("target changed"); }) && targetChecks == 2 &&
        File.ReadAllText(bridgeManifest) == original && !Directory.Exists(link), "bridge target rechecked under lock before link change");
    Check(!BridgeInstaller.Install(bridgeProfile, out _, verifyState: () => throw new IOException("DSH started")) &&
        File.ReadAllText(bridgeManifest) == original && !Directory.Exists(link), "bridge rolls back link on late process conflict");
    Check(BridgeInstaller.Install(bridgeProfile, out var note), "offline bridge install " + note);
    Check(BridgeInstaller.IsInstalled(bridgeProfile) && BridgeInstaller.Intact(bridgeProfile)
        && BridgeInstaller.InstalledVersion(bridgeProfile) == BridgeClient.ExpectedVersion, "embedded bridge files and version");
    Check(Directory.GetFiles(bridgeProfile, "*.bak-toolbox-*").Any(f => File.ReadAllText(f) == original), "bridge backup");
    var spec = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(bridgeManifest)).GetProperty("dependencies").GetProperty(BridgeInstaller.PackageName).GetString();
    Check(spec.StartsWith("file:") && File.Exists(Path.Combine(spec[5..], "lib", "index.js")), "offline bridge source available to package manager");
    File.Delete(Path.Combine(link, "lib", "client.js"));
    Check(!BridgeInstaller.Intact(bridgeProfile) && BridgeInstaller.Install(bridgeProfile, out _) &&
        File.Exists(Path.Combine(link, "lib", "client.js")) && BridgeInstaller.Intact(bridgeProfile),
        "upgrade same-version bridge with missing session menu");
    File.Delete(Path.Combine(link, "lib", "composer.js"));
    Check(File.Exists(Path.Combine(spec[5..], "lib", "composer.js")), "cleaning the live bridge cannot empty the offline package");
    Check(!BridgeInstaller.Intact(bridgeProfile) && BridgeInstaller.Install(bridgeProfile, out _) && BridgeInstaller.Intact(bridgeProfile), "upgrade same-version bridge with missing composer");
    File.WriteAllText(Path.Combine(link, "lib", "settings.js"), "damaged");
    Check(!BridgeInstaller.Intact(bridgeProfile), "detect damaged bridge");
    Check(BridgeInstaller.Install(bridgeProfile, out _) && BridgeInstaller.Intact(bridgeProfile), "repair embedded bridge");
    Check(BridgeInstaller.Uninstall(bridgeProfile, out _) && !Directory.Exists(link) && !BridgeInstaller.IsInstalled(bridgeProfile)
        && File.ReadAllText(bridgeManifest).Contains("keep"), "remove bridge only");
    Directory.CreateDirectory(link);
    var before = File.ReadAllText(bridgeManifest);
    Check(!BridgeInstaller.Install(bridgeProfile, out _) && Directory.Exists(link) && File.ReadAllText(bridgeManifest) == before, "preserve independent bridge directory");
    Check(!BridgeInstaller.Install(bridgeProfile, out _, true) && Directory.Exists(link), "never migrate an unidentified directory");
    File.WriteAllText(Path.Combine(link, "package.json"), """{"name":"dsh-toolbox-bridge","version":"1.3.0"}""");
    File.WriteAllText(Path.Combine(link, "local.txt"), "preserve");
    Check(BridgeInstaller.CanMigratePackage(bridgeProfile) && !BridgeInstaller.Install(bridgeProfile, out _),
        "standalone bridge requires migration opt-in");
    Check(BridgeInstaller.Install(bridgeProfile, out _, true) && BridgeInstaller.Intact(bridgeProfile) &&
        File.ReadAllText(Path.Combine(Directory.GetDirectories(bridgeProfile, "*.bridge").Single(), "local.txt")) == "preserve",
        "standalone bridge migrates with original directory preserved");
    Check(BridgeInstaller.Uninstall(bridgeProfile, out _), "uninstall migrated bridge");
}

if (args.Contains("--profile-bom-only"))
{
    var testDir = Directory.CreateTempSubdirectory("profile-bom-").FullName;
    try
    {
        var bomStore = new ManifestStore(testDir);
        string text = "{\r\n    \"name\":\"fixture\",\"dsh\":{\"profile\":{\"bundles\":[\"@deepseek-ai/dsh-base\"]}}}";
        File.WriteAllText(bomStore.ManifestPath, text, new UTF8Encoding(true));
        var diagnostics = bomStore.Diagnose();
        Check(diagnostics.Any(d => d.Level == "ERROR" && d.Title.Contains("UTF-8 BOM")) &&
            !diagnostics.Any(d => d.Level == "OK" && d.Title == "profile/package.json"), "diagnosis reports BOM without false OK");
        File.WriteAllText(bomStore.ManifestPath, text, new UTF8Encoding(false));
        Check(bomStore.Diagnose().Any(d => d.Level == "OK" && d.Title == "profile/package.json"), "clean profile passes diagnosis");
    }
    finally { Directory.Delete(testDir, true); }
    return;
}

if (args.Contains("--bridge-only"))
{
    TestEmbeddedBridge(Directory.CreateDirectory(Path.Combine("_local", "review-" + Guid.NewGuid().ToString("N"))).FullName);
    return;
}

Check(WebHost.LocalUrl("Listening http://127.0.0.1:3189/")=="http://127.0.0.1:3189/", "Web local address");
Check(WebHost.LocalUrl("http://localhost:80@external.test/")==null && WebHost.LocalUrl("https://external.test:80/")==null &&
    WebHost.LocalUrl("http://localhost:80/?token=test")==null,"Web ignores external and credential-bearing URLs");
string root = Directory.CreateDirectory(Path.Combine("_local", "review-"+Guid.NewGuid().ToString("N"))).FullName;
string Dir(string rel) => Directory.CreateDirectory(Path.Combine(root, rel)).FullName;
Check(DshEnvironment.Classify("0.4.0-rc.1") == DshVersionState.Matched &&
    DshEnvironment.Classify("0.4.0-rc.2") == DshVersionState.Matched &&
    !DshEnvironment.IsNewer("0.4.0.0"), "0.4.0 desktop compatibility retained");
Check(DshEnvironment.Classify("v0.4.1-alpha.1+win") == DshVersionState.Matched &&
    !DshEnvironment.IsNewer("v0.4.1-alpha.1+win"), "0.4.1 alpha and build metadata");
Check(new[] { "0.4.1-alpha.2", "0.4.1-rc.1", "0.4.1.0", "0.4.1", "0.4.10", "0.5.0" }
    .All(v => DshEnvironment.Classify(v) == DshVersionState.Matched && DshEnvironment.IsNewer(v)),
    "untested builds stay available without claiming validation");
Check(DshEnvironment.Classify("0.3.0") == DshVersionState.Mismatched &&
    DshEnvironment.Classify("0.4.invalid") == DshVersionState.Mismatched &&
    DshEnvironment.Classify(null) == DshVersionState.Missing, "unrecognized and older versions remain distinct");
var reviewLog = Path.Combine(root, "auto-review.log");
File.WriteAllLines(reviewLog, new[] { "AUTO_REVIEW_STOPPED", "AUTO_REVIEW_USER_REJECTED", "AUTO_REVIEW_DENIED",
    "AUTO_PRESET_UNAVAILABLE", "AUTO_REVIEW_FAILED", "workspace/installation-directory" });
var reviewIssues = LogAnalyzer.Analyze(new List<string> { reviewLog });
Check(reviewIssues.Count == 6 && reviewIssues.All(f => f.Action == "open-logs" && f.Id != "generic"),
    "DSH review outcomes and workspace warning have distinct non-mutating guidance");
var previousState = Environment.GetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR");
try
{
    string state = Dir("home-tools");
    Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", state);
    var path = Path.Combine(state, "home-tools.json");
    Check(HomeToolOptions.Load().SequenceEqual(new[] { "SessionEdit", "Plugin", "Backup", "Safety", "Log", "Hud" }), "default home cards");
    var layout = new List<string> { "Plugin", "Repair", "Web" };
    HomeToolOptions.Place(layout, "Plugin", 2);
    Check(layout.SequenceEqual(new[] { "Repair", "Web", "Plugin" }), "drag first to last");
    HomeToolOptions.Place(layout, "Plugin", 0);
    Check(layout.SequenceEqual(new[] { "Plugin", "Repair", "Web" }), "drag last to first");
    HomeToolOptions.Place(layout, "Plugin", null);
    HomeToolOptions.Place(layout, "Hud", 1);
    Check(layout.SequenceEqual(new[] { "Repair", "Hud", "Web" }), "remove and insert across tool groups");
    layout.Clear();
    HomeToolOptions.Place(layout, "Hud", 0);
    Check(layout.SequenceEqual(new[] { "Hud" }), "drag into empty grid");
    HomeToolOptions.Save(new() { "Repair", "Web", "Plugin" });
    Check(HomeToolOptions.Load().SequenceEqual(new[] { "Repair", "Web", "Plugin" }), "custom card order");
    HomeToolOptions.Save(new());
    Check(HomeToolOptions.Load().Count == 0 && Directory.GetFiles(state).Length == 1, "empty selection and no staging files");
    File.WriteAllText(path, """["Log","unknown",null,"Log","Hud"]""");
    Check(HomeToolOptions.Load().SequenceEqual(new[] { "Log", "Hud" }), "filter stale and duplicate tools");
    File.WriteAllText(path, "{");
    Check(HomeToolOptions.Load().SequenceEqual(HomeToolOptions.Defaults()), "damaged home settings");
}
finally { Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", previousState); }
string largeLog = Path.Combine(root, "large.log");
string networkHome = Dir("network");
string envPath = Path.Combine(networkHome,".env");
string sampleEnv = "OTHER='hidden'\r\nHTTP_PROXY=http://localhost:8000 # keep\r\n";
File.WriteAllText(envPath,sampleEnv);
var netConfig = new NetworkOptions(networkHome);
Reject(()=>netConfig.Write("HTTP_PROXY","http://user:password@localhost"),"reject credentials in routing URL");
Reject(()=>netConfig.Write("HTTP_PROXY","http://localhost\nOTHER=bad"),"no extra environment lines");
netConfig.Write("HTTP_PROXY","http://localhost:8080");
Check(File.ReadAllText(envPath)==sampleEnv.Replace(":8000",":8080") && File.ReadAllText(envPath+".toolbox-backup")==sampleEnv,"preserve unrelated env lines and make backup");
Reject(()=>netConfig.Write("HTTP_PROXY",""),"reject stale network edit");
new NetworkOptions(networkHome).Write("HTTP_PROXY","");
Check(new NetworkOptions(networkHome).Read("HTTP_PROXY")=="" && File.ReadAllText(envPath).Contains("OTHER='hidden'"),"remove only selected setting");
var replies = new ReplyHistory();
replies.Record("a","first");
replies.Record("a","second");
Check(replies.Browse("a","draft",true)=="second" && replies.Browse("a","second",false)=="draft","HUD draft survives history");
Check(replies.Browse("b","other",true)=="other","HUD history isolated by session");
var localTime = new DateTimeOffset(2026,1,1,22,0,0,TimeSpan.FromHours(8));
var alerts = new HudPrefs { QuietNight = true, MutedSessions = new() { "a" } };
Check(!alerts.NotifyCompletion("b",localTime) && alerts.NotifyCompletion("b",localTime.AddHours(10)), "quiet hours cross midnight");
Check(!alerts.NotifyCompletion("a",localTime.AddHours(10)),"mute one session only");
alerts.QuietNight = false;
alerts.QuietUntil = localTime.AddHours(1);
Check(!alerts.NotifyCompletion("b",localTime) && alerts.NotifyCompletion("b",localTime.AddHours(1)), "mute expires on time");
var health = new DiagnosisSummary(new[] {
    new DiagItem { Level = "WARN", Title = "安全模式" },
    new DiagItem { Level = "ERROR", Title = "缺失插件" },
    new DiagItem { Level = "WARN", Title = "重复 bundle" },
    new DiagItem { Level = "OK", Title = "日志" }
});
Check(health.Errors==1 && health.Warnings==2 && health.Routes.SequenceEqual(new[]{"plugin","safety"}),"diagnostic actions deduplicate and prioritize errors");
var maskedReport = DiagnosticPrivacy.Redact("Authorization: Bearer hidden\nhttps://user:hidden@example.com/?api_key=hidden\n{\"access_token\":\"hidden\"}\nOK");
Check(!maskedReport.Contains("hidden") && maskedReport.EndsWith("OK"), "mask diagnostic credentials without losing following lines");
File.WriteAllText(largeLog, new string('x', 3 * 1024 * 1024) + "\n一\n二\n三");
using (File.Open(largeLog, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
    Check(ManifestStore.ReadTail(largeLog, 2).SequenceEqual(new[] {"二","三"}), "live log bounded UTF8 tail");
var editor = new SessionEditorService(Dir("editor"), Dir("rename-backups"));
Dir("editor/storages");
var renameIndex = """{"tables":{"workspaces":{"a":{"title":"Old","defaultEnvironmentId":"env","sessionIds":["s"]}},"environments":{"env":{"resources":[{"kind":"dir","path":"C:/missing"}]}}}}""";
File.WriteAllText(editor.WorkspaceJsonPath, renameIndex);
var v3 = System.Text.Json.Nodes.JsonNode.Parse(renameIndex).AsObject();
v3["unit"] = System.Text.Json.Nodes.JsonNode.Parse("""{"name":"workspace","version":3}""");
v3["tables"]["environments"]["env"]["resources"].AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse("""{"kind":"dir","path":"D:/extra"}"""));
File.WriteAllText(editor.WorkspaceJsonPath,v3.ToJsonString());
Check(FullBackupService.ReadWorkspaces(Dir("editor/profiles/test")).Count==2,"backup includes all environment directories");
WorkspaceFormat.Validate(v3);
v3["unit"]["version"]=4;
Reject(()=>WorkspaceFormat.Validate(v3),"unknown workspace version");
v3["unit"]["version"]=3;
v3["global"]=System.Text.Json.Nodes.JsonNode.Parse("""{"pendingMutation":{}}""");
Reject(()=>WorkspaceFormat.Validate(v3),"pending DSH mutation");
Check(WorkspaceFormat.ProjectKey("/")== "--root--" && WorkspaceFormat.ProjectKey(new string('a',300)).Length==255,"project key limits");
File.WriteAllText(editor.WorkspaceJsonPath,renameIndex);
var beforeRename = editor.ListWorkspaces().Single();
Reject(() => editor.RenameWorkspace(beforeRename, " "), "reject empty title");
editor.RenameWorkspace(beforeRename, " 新名称 ");
var renamed = editor.ListWorkspaces().Single();
Check(renamed.Title == "新名称" && renamed.Path == "C:/missing" && renamed.SessionCount == 1, "rename preserves workspace links");
Check(File.ReadAllText(Directory.GetFiles(editor.BackupRoot, "workspace.json", SearchOption.AllDirectories).Single()) == renameIndex, "rename backup");
Reject(() => editor.RenameWorkspace(beforeRename, "stale"), "reject stale rename");
string oldSession = Dir(Path.Combine("editor", "sessions", SessionEditorService.EncodeWorkspacePath(renamed.Path), "s"));
string newProject = Dir("newProject");
string newStore = Path.Combine(editor.DshHome,"sessions",SessionEditorService.EncodeWorkspacePath(newProject));
string sessionFile = "session.v4.jsonl.zstd";
File.WriteAllText(Path.Combine(oldSession,sessionFile),"invalid");
try { editor.RelinkWorkspace(renamed,newProject); throw new Exception("accepted invalid log"); }
catch(Exception e) when (e is IOException or InvalidDataException or ZstdException or InvalidOperationException) {}
Check(!Directory.Exists(newStore) && editor.ListWorkspaces().Single().Path == renamed.Path,"rollback invalid relink");
using (var encoder = new Compressor(3))
    File.WriteAllBytes(Path.Combine(oldSession,sessionFile),encoder.Wrap(Encoding.UTF8.GetBytes("{\"type\":\"session\",\"id\":\"s\",\"cwd\":\"C:/missing\"}\n")).ToArray());
editor.RelinkWorkspace(renamed,newProject);
using (var decoder = new Decompressor())
{
    var header = JsonDocument.Parse(Encoding.UTF8.GetString(decoder.Unwrap(File.ReadAllBytes(Path.Combine(newStore,"s",sessionFile)))));
    Check(header.RootElement.GetProperty("cwd").GetString()==newProject && editor.ListWorkspaces().Single().Path==newProject && File.Exists(Path.Combine(oldSession,sessionFile)), "relink preserves original and updates cwd");
}
editor.DeleteSession("a","s");
var removedEntry = editor.DeletedSessions().Single();
editor.RenameWorkspace(editor.ListWorkspaces().Single(), "After deletion");
editor.RestoreDeleted(removedEntry);
Check(editor.DeletedSessions().Length == 0, "restored items leave recycle bin");
string duplicateProject = Path.Combine(root,"duplicateProject");
File.WriteAllText(Path.Combine(newProject,"project.txt"),"project");
Reject(()=>editor.DuplicateWorkspace("a","copy",duplicateProject,(i,n)=>throw new OperationCanceledException()),"copy cancellation");
Check(!Path.Exists(duplicateProject) && !Directory.EnumerateDirectories(root,"duplicateProject.tmp-*").Any(),"cancelled workspace copy removes staging");
var duplicateResult = editor.DuplicateWorkspace("a","copy",duplicateProject,null);
Check(duplicateResult.Count==1 && File.ReadAllText(Path.Combine(duplicateProject,"project.txt"))=="project","publish workspace and session together");
Reject(()=>editor.DuplicateWorkspace("a","copy",duplicateProject,null),"refuse existing destination");
Directory.CreateDirectory(Path.Combine(newStore,"s","assets","sub"));
File.WriteAllText(Path.Combine(newStore,"s","assets","sub","nested.txt"),"attachment");
using (var encoder = new Compressor(3))
    File.WriteAllBytes(Path.Combine(newStore,"s",sessionFile),encoder.Wrap(Encoding.UTF8.GetBytes("""
        {"type":"session","id":"s"}
        {"type":"session-log-deepseek/delivery-accepted","seq":1,"data":{"throughSeq":0}}
        {"type":"session-log-deepseek/delivery-accepted","seq":2,"data":{"sessionId":"stale","throughSeq":1}}
        {"type":"other","seq":3,"data":{"sessionId":"stale"}}
        """ + "\n")).ToArray());
editor.MoveSession("a",duplicateResult.NewWorkspaceId,"s");
Reject(()=>editor.MergeWorkspace(duplicateResult.NewWorkspaceId,"a",(i,n)=>throw new OperationCanceledException()),"rollback interrupted merge");
Check(editor.ListWorkspaces().Single(w=>w.Id==duplicateResult.NewWorkspaceId).SessionCount==2 && !Directory.Exists(Path.Combine(newStore,"s")),"rollback keeps both sessions");
editor.MoveSession(duplicateResult.NewWorkspaceId,"a","s");
using (var decoder = new Decompressor())
{
    var rows = Encoding.UTF8.GetString(decoder.Unwrap(File.ReadAllBytes(Path.Combine(newStore,"s",sessionFile))))
        .Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
    Check(rows.Skip(1).Take(2).All(row => row.GetProperty("data").GetProperty("sessionId").GetString()=="s")
        && rows[2].GetProperty("data").GetProperty("throughSeq").GetInt32()==1
        && rows[3].GetProperty("data").GetProperty("sessionId").GetString()=="stale","move repairs only delivery ownership");
}
Check(File.ReadAllText(Path.Combine(newStore,"s","assets","sub","nested.txt"))=="attachment","move preserves nested attachments");
editor.DeleteWorkspace(duplicateResult.NewWorkspaceId,null);
Check(editor.ListWorkspaces().Single().Title=="After deletion" && editor.ListWorkspaces().Single().SessionCount==1,"restore keeps newer workspace edits");
editor.RestoreDeleted(editor.DeletedSessions().Single());
Check(editor.ListWorkspaces().Count()==2,"recover removed workspace on restore");
editor.DeleteWorkspace(duplicateResult.NewWorkspaceId,null);
editor.PurgeDeleted(editor.DeletedSessions().Single());
Check(editor.DeletedSessions().Length==0,"permanent delete limited to selected bin");
Reject(()=>editor.PurgeDeleted(".."),"reject purge outside trash");
editor.RenameWorkspace(editor.ListWorkspaces().Single(),"undo this");
var latestRename = editor.History().First(x=>x.EndsWith("-rename-workspace"));
editor.UndoRename(latestRename);
Check(editor.ListWorkspaces().Single().Title=="After deletion","undo recent rename");
Reject(()=>editor.UndoRename(latestRename),"reject stale undo");
var toMove = editor.ListWorkspaces().Single();
string parentDir = Dir("move-here");
Reject(()=>editor.MigrateWorkspace(toMove,newProject,default),"block recursive migration");
Reject(()=>editor.MigrateWorkspace(toMove,parentDir,new CancellationToken(true)),"cancel before migration");
string movedDir = Path.Combine(parentDir,"newProject");
string occupied = Dir(Path.Combine("editor","sessions",SessionEditorService.EncodeWorkspacePath(movedDir)));
Reject(()=>editor.MigrateWorkspace(toMove,parentDir,default),"rollback when session destination occupied");
Check(Directory.Exists(newProject) && !Directory.Exists(movedDir),"rollback restores source folder");
Directory.Delete(occupied);
var migrated = editor.MigrateWorkspace(toMove,parentDir,default);
Check(migrated.Archive==null && !Directory.Exists(newProject) && File.ReadAllText(Path.Combine(movedDir,"project.txt"))=="project" &&
    editor.ListWorkspaces().Single().Path==movedDir && editor.ListWorkspaces().Single().SessionCount==1,"same volume move preserves project and session");
string secondVolume = Environment.GetEnvironmentVariable("DSH_TEST_SECOND_VOLUME");
if (!string.IsNullOrEmpty(secondVolume))
{
    Check(Path.IsPathFullyQualified(secondVolume) && Directory.Exists(secondVolume) &&
        !string.Equals(Path.GetPathRoot(secondVolume), Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase),
        "DSH_TEST_SECOND_VOLUME must be an existing absolute directory on another drive");
    var remoteParent = Directory.CreateDirectory(Path.Combine(secondVolume, "dsh-move-" + Guid.NewGuid().ToString("N")));
    try
    {
        Check(Path.GetPathRoot(remoteParent.FullName)==Path.GetPathRoot(secondVolume),"test folder is on second drive");
        var cross = editor.MigrateWorkspace(editor.ListWorkspaces().Single(),remoteParent.FullName,default);
        string remotePath = Path.Combine(remoteParent.FullName,"newProject");
        Check(Directory.Exists(cross.Archive) && File.ReadAllText(Path.Combine(cross.Archive,"project.txt"))=="project"
            && File.ReadAllText(Path.Combine(remotePath,"project.txt"))=="project"
            && editor.ListWorkspaces().Single().Path==remotePath && !Directory.Exists(movedDir),"cross drive move verifies data and preserves archive");
    }
    finally { remoteParent.Delete(true); }
}
string profile = Dir("profiles/a"), other = Dir("profiles/b"), backup = Dir("backups");
string first = Dir("A/demo"), second = Dir("B/demo");
string a = Path.Combine(first,"file.txt"), b = Path.Combine(second,"file.txt");
File.WriteAllText(a,"A");
File.WriteAllText(b,"B");
File.WriteAllText(Path.Combine(first,".credentials.yaml"),"fake");
File.WriteAllText(Path.Combine(Dir("storages"),"workspace.json"), JsonSerializer.Serialize(new {
    tables = new { workspaces = new { a = new { path = first }, b = new { path = second } } }
}));
var options = new BackupOptions { Mode = BackupMode.Custom, IncludeConfig = false, IncludeSettings = false,
    IncludeWorkspaces = true, Workspaces = new() {first,second}, IncludePluginData = false, IncludeWorkspaceIndex = false };
var service = new FullBackupService(profile, root, backup);
var damagedProfile = Dir("damaged/profiles/test");
var damagedConfig = Path.Combine(damagedProfile,"package.json");
File.WriteAllText(damagedConfig,"""{"dsh":{"profile":{"bundles":["core"]}}}""");
var damaged = new FullBackupService(damagedProfile,Dir("damaged"),Dir("damaged-backup"));
var configBackup = damaged.CreateBackup(new BackupOptions { Mode=BackupMode.Config },default,null);
var configManifest = FullBackupService.ListBackups(damagedProfile,damaged.BackupRoot).Single();
File.WriteAllText(Path.Combine(Dir("damaged/storages"),"workspace.json"),"{");
File.WriteAllText(damagedConfig,"""{"change":true}""");
damaged.PreviewRestore(configManifest,configBackup.Path,default);
Check(true,"configuration restore preview survives corrupted workspace index");
Reject(()=>damaged.BuildPlan(new BackupOptions {Mode=BackupMode.Full},default),"full backup rejects unreadable workspaces");
var saved = service.CreateBackup(options, default, null);
var manifest = FullBackupService.ListBackups(profile,backup).Single();
var schedule = new BackupSchedule { Hours=6, Last=localTime, Keep=1, Automatic=new() {"recent","older"} };
Check(!schedule.Due(localTime.AddHours(5)) && schedule.Due(localTime.AddHours(6)), "schedule interval");
var scheduledItems = new[] {
    new BackupManifest { BackupFolder="manual", CreatedAt="2025-01-01" },
    new BackupManifest { BackupFolder="older", CreatedAt="2025-03-01", TotalBytes=1000000 },
    new BackupManifest { BackupFolder="recent", CreatedAt="2025-04-01", TotalBytes=1000000 }
};
Check(schedule.Expired(scheduledItems,localTime).Single().BackupFolder=="older","retention preserves manual and latest");
schedule.Keep=5; schedule.LimitMB=1;
Check(schedule.Expired(scheduledItems,localTime).Single().BackupFolder=="older","schedule storage limit");
schedule.LimitMB=0; schedule.Days=1;
Check(schedule.Expired(scheduledItems,localTime).Single().BackupFolder=="older","schedule age limit");
Reject(()=>service.RemoveSnapshot(new BackupManifest { BackupFolder=first, ProfileDir=profile }),"never remove unrelated folders");
var disposableSnapshot = service.CreateBackup(options,default,null);
var disposableRecord = FullBackupService.ListBackups(profile,backup).Single(m=>m.BackupFolder==disposableSnapshot.Path);
File.WriteAllText(Path.Combine(disposableSnapshot.Path,"user.txt"),"test");
Reject(()=>service.RemoveSnapshot(disposableRecord),"preserve user-added files");
File.Delete(Path.Combine(disposableSnapshot.Path,"user.txt"));
string tuckedAway = Path.Combine(disposableSnapshot.Path,"items","extra.txt");
File.WriteAllText(tuckedAway,"added later");
Reject(()=>service.RemoveSnapshot(disposableRecord),"retain untracked nested snapshot files");
File.Delete(tuckedAway);
service.RemoveSnapshot(disposableRecord);
Check(!Directory.Exists(disposableSnapshot.Path) && Directory.Exists(saved.Path),"cleanup scoped to selected backup");
Check(manifest.FileCount == 2 && manifest.Items.Select(x=>x.Id).Distinct().Count()==2, "separate IDs and no credentials");
Check(FullBackupService.ListBackups(other,backup).Count == 0, "profile filter");
Reject(()=>new FullBackupService(other,root,backup).Restore(manifest,saved.Path,default,null),"wrong profile");
Reject(()=>new FullBackupService(profile,root,first).BuildPlan(options,default),"nested output");
File.WriteAllText(a,"oldA");
var reviewRestore = service.PreviewRestore(manifest,saved.Path,default);
Check(reviewRestore.Changed.Single()==a && reviewRestore.Unchanged==1 && File.ReadAllText(a)=="oldA","restore preview compares without writing");
File.WriteAllText(b,"oldB");
Reject(()=>service.Restore(manifest,saved.Path,default,null,reviewRestore),"reject changes after preview");
Check(File.ReadAllText(a)=="oldA" && File.ReadAllText(b)=="oldB","stale preview writes no target");
void Restore() => service.Restore(manifest,saved.Path,default,null);
string blocked = Path.Combine(Dir("profiles/a/.dsh-external-tools"),"restore-safety");
File.WriteAllText(blocked,"blocked");
Reject(Restore,"safety copy blocked");
File.Delete(blocked);
Check(File.ReadAllText(a)=="oldA" && File.ReadAllText(b)=="oldB","no premature writes");
using var cancel = new CancellationTokenSource();
Reject(()=>service.Restore(manifest,saved.Path,cancel.Token,new CancelAfterWrite(cancel)), "cancellation");
Check(File.ReadAllText(a)=="oldA" && File.ReadAllText(b)=="oldB","rollback");
Restore();
Check(File.ReadAllText(a)=="A" && File.ReadAllText(b)=="B","workspace roundtrip");
var indexBackup = service.CreateBackup(new BackupOptions { Mode = BackupMode.Custom,
    IncludeConfig = false, IncludeSettings = false, IncludePluginData = false,
    IncludeWorkspaces = false, IncludeWorkspaceIndex = true }, default, null);
string indexPath = Path.Combine(root, "storages", "workspace.json");
string originalIndex = File.ReadAllText(indexPath);
File.WriteAllText(indexPath, "{}");
service.Restore(indexBackup.Manifest, indexBackup.Path, default, null);
Check(File.ReadAllText(indexPath) == originalIndex, "standalone workspace index roundtrip");
string id = manifest.Items[1].Id;
manifest.Items[1].Id = manifest.Items[0].Id;
Reject(Restore,"duplicate ID");
manifest.Items[1].Id = id;
var file = Path.Combine(saved.Path,"items",id,"files","file.txt");
File.WriteAllText(file,"C");
Reject(Restore,"same-size corruption");
File.Delete(file);
Reject(Restore,"missing backup");

var package = Path.Combine(profile,"package.json");
string[] plugins = ["one","@deepseek-ai/dsh-base","two","@deepseek-ai/dsh-web-app"];
File.WriteAllText(package,JsonSerializer.Serialize(new { dependencies = new { one="1.0.0",two="1.0.0" },
    dsh = new { profile = new { bundles = plugins } } }));
ProfileRecovery.Run(Dir("profile-recovery"));
var store = new ManifestStore(profile);
Reject(()=>ProfileChange.TogglePlugins(store,["one","@deepseek-ai/dsh-base"],false),"reject protected plugin in batch");
Check(store.GetBundles(store.ReadDoc()).SequenceEqual(plugins),"failed batch leaves list unchanged");
ProfileChange.TogglePlugins(store,["one","two"],false).Apply();
Check(store.GetBundles(store.ReadDoc()).SequenceEqual(plugins.Where(store.IsProtected)) && store.ListBackups().Count==1,"batch disables in one snapshot");
ProfileChange.TogglePlugins(store,["one","two"],true).Apply();
Check(store.GetBundles(store.ReadDoc()).Count==4,"batch enable");
File.WriteAllText(package, JsonSerializer.Serialize(new { dependencies = new { one="1.0.0",two="1.0.0" }, dsh = new { profile = new { bundles = plugins } } }));
Check(store.BackupManifest()!=store.BackupManifest(),"unique snapshot paths");
for(int i=0; i<12; ++i)
{
    File.SetLastWriteTimeUtc(package,DateTime.UtcNow.AddDays(-i));
    if (!File.Exists(store.BackupManifest())) throw new Exception("Newest backup pruned");
}
Check(Directory.GetFiles(store.BackupDir,"package.backup-*.json").Length==10,"snapshot retention");
var invalid = Path.Combine(store.BackupDir,"package.backup-invalid.json");
File.WriteAllText(invalid,"{\"unrelated\":true}");
Reject(()=>store.RestoreBackup(invalid,false),"invalid profile");
store.EnterSafeMode(false);
store.ExitSafeMode(false);
Check(store.GetBundles(store.ReadDoc()).SequenceEqual(plugins),"safe mode order");
foreach (bool reproduced in new[] { true, false })
{
    store.EnterSafeMode(false);
    var initial = new PluginBisect(store);
    initial.Advance(null);
    Check(store.GetBundles(store.ReadDoc()).SequenceEqual(plugins.Where(p => p != "two")), "bisect preserves core order");
    Reject(()=>initial.Advance(null),"reject stale bisect step");
    new PluginBisect(store).Advance(reproduced);
    Check(new PluginBisect(store).Candidates.Single() == (reproduced ? "one" : "two"), "bisect result after reload");
    store.ExitSafeMode(false);
    Check(store.GetBundles(store.ReadDoc()).SequenceEqual(plugins),"restore after bisect");
}
File.WriteAllText(package, """{"dsh":{"profile":{"bundles":["custom","@deepseek-ai/dsh-sdk-app"]}}}""");
store.EnterSafeMode(false);
Check(store.GetBundles(store.ReadDoc()).Single()=="@deepseek-ai/dsh-sdk-app","retain SDK profile");
Reject(()=>store.EnterSafeMode(false),"preserve pending recovery");
store.ExitSafeMode(false);
File.WriteAllText(package, """{"dsh":{"profile":{"bundles":["unknown"]}}}""");
Reject(()=>store.EnterSafeMode(false),"refuse unknown profile");
Check(!File.Exists(store.SafeModePath) && store.GetBundles(store.ReadDoc()).Single()=="unknown","unknown profile untouched");
string oldProfile = File.ReadAllText(package);
File.WriteAllText(package, """{"dsh":{"profile":{"bundles":["one","two","one"]}},"other":42}""");
var dedup = ProfileChange.Deduplicate(store, out var duplicated);
dedup.Apply();
Check(duplicated.SequenceEqual(new[]{"one"}) && ProfileChange.Deduplicate(store,out _)==null &&
    JsonDocument.Parse(File.ReadAllText(package)).RootElement.GetProperty("other").GetInt32()==42,"dedup preserves unrelated settings and rechecks");
File.WriteAllText(package,oldProfile);
string validProfile = """{"dsh":{"profile":{"bundles":["@deepseek-ai/dsh-base","custom"]}},"settings":{"apiKey":"private-value"}}""";
var change = new ProfileChange(store,oldProfile,validProfile);
Check(change.Summary.Contains("custom") && !change.Summary.Contains("private-value"),"profile preview omits setting values");
Reject(()=>new ProfileChange(store,oldProfile,"{}"),"reject missing startup list");
Reject(()=>new ProfileChange(store,validProfile,oldProfile),"protect startup components");
Reject(()=>new ProfileChange(store,oldProfile,"""{"dsh":{"profile":{"bundles":["a","a"]}}}"""),"reject duplicate bundles");
change.Apply();
Check(File.ReadAllText(package)==validProfile && store.ListBackups().Any(b=>File.ReadAllText(b.Path)==oldProfile),"profile edit backed up");
Reject(()=>change.Apply(),"reject outdated profile editor");

string log=Path.Combine(root,"session.v4.jsonl.zstd");
using (var encoder = new Compressor(3))
{
    var transcript = """
    {"type":"session","id":"s"}
    {"type":"user/message","data":{"content":[{"type":"text","text":"hello <script>"}]}}
    {"type":"tool/result","data":{"result":"test"}}
    """;
    File.WriteAllBytes(log,encoder.Wrap(Encoding.UTF8.GetBytes(transcript+"\n")).ToArray());
    Check(SessionTranscript.ToolPreview(log).Contains("tool/result") && !SessionTranscript.ToolPreview(log).Contains("hello"), "tool-only preview");
    Check(SessionTranscript.Format(log,".html").Contains("hello &lt;script&gt;"), "HTML escapes message content");
    Check(SessionTranscript.Format(log,".md").Contains("hello"), "Markdown message export");
    Check(JsonDocument.Parse(SessionTranscript.Format(log,".json")).RootElement.GetArrayLength()==3, "JSON preserves tool events");
}
void WriteLog(string last)
{
    using var compressor = new Compressor(3);
    string json = "{\"type\":\"session\"}\n{\"type\":\"user/message\",\"seq\":5}\n"+last+"\n";
    File.WriteAllBytes(log,compressor.Wrap(Encoding.UTF8.GetBytes(json)).ToArray());
}
foreach(string line in new[]{
    """{"type":"developer/message","seq":8,"data":{"turn":1,"step":1,"headerSeq":100}}""",
    """{"type":"command/done","seq":8,"data":{"sourceEventSeq":50}}""",
    """{"type":"session-log-deepseek/delivery-accepted","seq":8,"data":{"sessionFormatVersion":4}}"""})
{
    WriteLog(line);
    Check(!SessionRepairService.Scan(log).CanRepair && !SessionRepairService.Repair(log).Success,"unresolved reference");
}
WriteLog("""{"type":"session/title","seq":8,"data":{"messageSeqs":[5]}}""");
using(var writer = new FileStream(log,FileMode.Append,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete))
    Check(!SessionRepairService.Repair(log).Success,"active writer rejected");
var repaired=SessionRepairService.Repair(log);
Check(repaired.Success && !SessionRepairService.Scan(log).HasIssues, "valid remap: "+repaired.Error);
Check(SessionRepairService.RestoreBackup(log,repaired.BackupPath).Success,"session restore");

TestEmbeddedBridge(root);

using var listener = new TcpListener(IPAddress.Loopback,0);
listener.Start();
int port = ((IPEndPoint)listener.LocalEndpoint).Port;
var identity = new { ok = true, name = BridgeInstaller.PackageName, version = BridgeClient.ExpectedVersion, pid = Environment.ProcessId };
void State(string token) => File.WriteAllText(BridgeClient.BridgeFile,
    JsonSerializer.Serialize(new { port, token, identity.name, identity.version, identity.pid,
        settingsProtocol = token == "second" ? 1 : 0 }));
State("first");
using var client=new BridgeClient();
client.Start();
async Task Respond(string path, object payload, Func<Task> duringRequest = null)
{
    using var timeout = new CancellationTokenSource(15000);
    using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
    using var stream = socket.GetStream();
    using var reader = new StreamReader(stream);
    var line = await reader.ReadLineAsync(timeout.Token);
    Check(line.StartsWith($"GET {path} "), "bridge request " + path);
    while(!string.IsNullOrEmpty(await reader.ReadLineAsync(timeout.Token))) {}
    if (duringRequest != null) await duringRequest();
    if(payload == null) { await Task.Delay(8500); return; }
    string body = JsonSerializer.Serialize(payload);
    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
}
Task Poll(int since, int reply) => Respond("/events?since=" + since,
    reply < 0 ? null : new { ok = true, lastId = reply, events = Array.Empty<object>() });
await Respond("/health", identity);
await Poll(0,12);
await Poll(12,-1);
Check(!client.Connected,"timeout disconnect");
await Respond("/health", identity);
await Poll(12,14);
State("second");
// The changed state file causes rediscovery before another poll to the old peer.
await Respond("/health", new { identity.ok, identity.name, identity.version, identity.pid, settingsProtocol = 1,
    capabilities = new { protocol = 1, events = true, send = true, approval = true, timeline = true,
        notifications = true, composer = true, settings = true } });
// Hold the event poll open so that only the HUD requests reach the listener.
await Respond("/events?since=0", new { ok = true, lastId = 1, events = Array.Empty<object>() }, async () =>
{
    Check(client.SettingsProtocol == 1, "reconnected bridge negotiates settings protocol");
    foreach (var mode in new[] { "queue", "steer" })
    {
        var send = mode == "queue" ? client.SendAsync("session-test", "hello") : client.SendAsync("session-test", "hello", steer: true);
        using var deadline = new CancellationTokenSource(5000);
        using var socket = await listener.AcceptTcpClientAsync(deadline.Token);
        using var stream = socket.GetStream();
        using var reader = new StreamReader(stream);
        var request = await reader.ReadLineAsync(deadline.Token);
        int length = 0;
        while (await reader.ReadLineAsync(deadline.Token) is { Length: > 0 } header)
            if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(header.Split(':')[1]);
        var content = new char[length]; // ASCII fixture
        await reader.ReadBlockAsync(content.AsMemory(), deadline.Token);
        using var body = JsonDocument.Parse(new string(content));
        var prompt = body.RootElement;
        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 11\r\nConnection: close\r\n\r\n{\"ok\":true}"));
        Check(await send == null && request.StartsWith("POST /send ") && prompt.GetProperty("mode").GetString() == mode
            && prompt.GetProperty("sessionId").GetString() == "session-test" && prompt.GetProperty("text").GetString() == "hello", "HUD " + mode);
    }
});

class CancelAfterWrite(CancellationTokenSource source): IProgress<BackupProgress>
{
    public void Report(BackupProgress value) => source.Cancel();
}

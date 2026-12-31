using System.Text.Json.Nodes;
using WpfShell;

internal static class AutoReviewRepairChecks
{
    internal static void Run(string root, Action<bool, string> check)
    {
        string home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        string sessionDir = Directory.CreateDirectory(Path.Combine(home, "sessions", "ws", "session-test")).FullName;
        string log = Path.Combine(sessionDir, "session.v4.jsonl.zstd");
        var events = new List<JsonObject>
        {
            new() { ["type"] = "session", ["version"] = 4, ["id"] = "session-test", ["cwd"] = "C:\\work" },
            new()
            {
                ["type"] = "system/message", ["seq"] = 1,
                ["data"] = new JsonObject
                {
                    ["message"] = new JsonObject
                    {
                        ["role"] = "system", ["content"] = new JsonArray(),
                        ["source"] = new JsonObject { ["kind"] = "system-prompt", ["sections"] = new JsonArray() }
                    }
                }
            },
            new()
            {
                ["type"] = "system/message", ["seq"] = 2,
                ["data"] = new JsonObject
                {
                    ["message"] = new JsonObject
                    {
                        ["role"] = "system",
                        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "keep" })
                    }
                }
            },
            new()
            {
                ["type"] = "user/message", ["seq"] = 3,
                ["data"] = new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "hello" })
                }
            }
        };
        SessionRepairService.WriteEventsForEdit(log, events);

        var found = SessionRepairService.ScanAutoReviewIssues(home);
        check(found.Count == 1 && found[0].EmptySystemMessages == 1 && found[0].Seqs.SequenceEqual(new[] { 1 }),
            "auto-review scan finds the empty system message");

        var result = SessionRepairService.RepairAutoReview(log);
        check(result.Success && result.Repaired == 1 && !string.IsNullOrEmpty(result.BackupPath) && File.Exists(result.BackupPath),
            "auto-review repair backs up the log and fixes one empty system message");

        var after = SessionRepairService.ReadEventsForEdit(log);
        var content = after[1]["data"]["message"]["content"] as JsonArray;
        check(content != null && content.Count == 1 && content[0]["type"].GetValue<string>() == "text",
            "empty system message gains a text block");
        check(after[2]["data"]["message"]["content"][0]["text"].GetValue<string>() == "keep" && after.Count == events.Count,
            "auto-review repair leaves other messages and the event count unchanged");
        check(SessionRepairService.ScanAutoReviewIssues(home).Count == 0, "auto-review rescan finds nothing left to repair");

        var again = SessionRepairService.RepairAutoReview(log);
        check(again.Success && again.Repaired == 0, "auto-review repair is a no-op when nothing is empty");
    }
}

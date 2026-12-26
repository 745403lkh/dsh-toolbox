using System;
using System.Linq;
using System.Text.Json;
using System.Net;

namespace WpfShell
{
    public static class SessionTranscript
    {
        public static string ToolPreview(string log)
        {
            return string.Join("\n\n", SessionRepairService.ReadEventsForEdit(log)
                .Where(e => e["type"]?.GetValue<string>()?.Contains("tool", StringComparison.OrdinalIgnoreCase) == true)
                .TakeLast(100).Select(e => {
                    var text = DiagnosticPrivacy.Redact(e.ToJsonString());
                    return text.Length > 4096 ? text.Substring(0, 4096) + "…" : text;
                }));
        }

        public static string Format(string log, string format)
        {
            if (format == ".json")
                return JsonSerializer.Serialize(SessionRepairService.ReadEventsForEdit(log), new JsonSerializerOptions { WriteIndented = true });
            var messages = SessionRepairService.ReadRecentMessages(log, 0);
            if (messages.Count == 0) throw new InvalidOperationException("没有可读取的文本消息。");
            if (format == ".html")
                return "<!doctype html><meta charset=utf-8><title>DSH</title><style>body{max-width:48rem;margin:3rem auto;font:16px/1.7 system-ui}article{white-space:pre-wrap;overflow-wrap:anywhere}</style>" +
                    string.Concat(messages.Select(m => "<h3>" + WebUtility.HtmlEncode(m.Role) + "</h3><article>" + WebUtility.HtmlEncode(m.Text) + "</article>"));
            return string.Join("\n\n", messages.Select(m => "### " + m.Role + "\n\n" + WebUtility.HtmlEncode(m.Text)));
        }
    }
}

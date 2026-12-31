using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using ZstdSharp;

namespace WpfShell
{
    public static partial class SessionRepairService
    {
        private static List<SessionIssue> FindIssues(List<JsonObject> events)
        {
            if (events.Count == 0) throw new InvalidDataException("日志里没有任何记录。");
            if (GetType(events[0]) != "session")
                throw new InvalidDataException("第一条记录不是会话头（session）。");

            List<SessionIssue> issues = new List<SessionIssue>();
            JsonObject header = events[0];
            if (header.ContainsKey("seq"))
                issues.Add(new SessionIssue
                {
                    Index = 0,
                    Seq = ReadInt(header, "seq"),
                    Type = "header",
                    Reason = "会话头带了 seq 字段（DSH 不写这个字段）"
                });

            int mismatched = 0;
            int firstIndex = -1, firstExpected = -1, firstActual = -1;
            for (int i = 1; i < events.Count; i++)
            {
                int expected = i - 1;
                int seq = ReadInt(events[i], "seq");
                if (seq != expected)
                {
                    mismatched++;
                    if (firstIndex < 0)
                    {
                        firstIndex = i;
                        firstExpected = expected;
                        firstActual = seq;
                    }
                }
            }
            if (mismatched > 0)
                issues.Add(new SessionIssue
                {
                    Index = firstIndex,
                    Seq = firstActual,
                    Type = "seq",
                    Reason = "seq 必须等于事件位置：共 " + mismatched + " 条不符（第 " + firstExpected +
                             " 个事件的 seq 是 " + (firstActual < 0 ? "缺失" : firstActual.ToString()) + "）"
                });

            var positions = new Dictionary<int, int>();
            for (int n = 1; n < events.Count; ++n)
            {
                int id = ReadInt(events[n], "seq");
                if (!positions.TryAdd(id, n)) positions[id] = -1;
            }
            int openTurn = 0;
            int openStep = 0;
            for (int i = 1; i < events.Count; i++)
            {
                JsonObject evt = events[i];
                string type = GetType(evt);
                int seq = ReadInt(evt, "seq");
                JsonObject data = evt["data"] as JsonObject;

                if (IsDeveloperMessage(evt))
                {
                    int turn = data == null ? -1 : ReadInt(data, "turn");
                    int step = data == null ? -1 : ReadInt(data, "step");
                    if (data == null || turn <= 0 || step <= 0)
                    {
                        int nextStep = FindNextStepStart(events, i + 1);
                        issues.Add(new SessionIssue
                        {
                            Index = i,
                            Seq = seq,
                            Type = "developer/message",
                            Turn = turn,
                            Step = step,
                            Repairable = data != null && (openStep > 0 || nextStep >= 0),
                            Reason = data == null
                                ? "developer/message 没有 data 对象"
                                : "developer/message 的 turn/step 无效（" + turn + "/" + step + "）"
                        });
                    }
                }

                CollectReferenceIssues(evt, i, seq, issues, positions);
                UpdateState(evt, ref openTurn, ref openStep);
            }
            return issues;
        }

        /// <summary>
        /// Seq references stored inside event payloads must point at an earlier event.
        /// DSH validates them (compaction ranges, titles, command sources, headerSeq).
        /// </summary>
        private static void CollectReferenceIssues(JsonObject evt, int index, int seq, List<SessionIssue> issues, Dictionary<int, int> positions)
        {
            JsonObject data = evt["data"] as JsonObject;
            if (data == null) return;

            List<int> refs = ReadSeqReferences(evt, data);
            foreach (int reference in refs)
            {
                if (reference < 0 || !positions.TryGetValue(reference, out int pos) || pos < 1 || pos >= index)
                {
                    issues.Add(new SessionIssue
                    {
                        Index = index,
                        Seq = seq,
                        Type = "reference",
                        Repairable = false,
                        Reason = "事件引用了 " + (reference < 0 ? "无效" : reference.ToString()) + " 号事件，不能唯一定位到此前的事件（" + seq + "）"
                    });
                    return;
                }
            }
        }

        private static List<int> ReadSeqReferences(JsonObject evt, JsonObject data)
        {
            List<int> refs = new List<int>();
            string type = GetType(evt);

            if (type == "session/title" || type == "session/title-llm-request")
                AddSeqArray(refs, data["messageSeqs"]);

            if (type == "developer/message" && data.ContainsKey("headerSeq"))
                refs.Add(ReadInt(data, "headerSeq"));
            if (type == "session-log-deepseek/delivery-accepted" && (ReadInt(data, "sessionFormatVersion") == 4 || data.ContainsKey("throughSeq")))
                refs.Add(ReadInt(data, "throughSeq"));
            if (type == "command/done" && data.ContainsKey("sourceEventSeq"))
                refs.Add(ReadInt(data, "sourceEventSeq"));

            if (type == "compaction/summary" || type == "compaction/prune")
            {
                AddSeqArray(refs, data["shadowedSeqs"]);
                JsonObject range = data["shadowedRange"] as JsonObject;
                if (range != null)
                {
                    if (ReadInt(range, "end") < ReadInt(range, "start")) refs.Add(-1);
                    refs.Add(ReadInt(range, "start"));
                    refs.Add(ReadInt(range, "end"));
                }
            }
            return refs;
        }

        private static void AddSeqArray(List<int> refs, JsonNode node)
        {
            if (node == null) return;
            JsonArray array = node as JsonArray;
            if (array == null) { refs.Add(-1); return; }
            foreach (JsonNode item in array)
            {
                JsonValue value = item as JsonValue;
                int number;
                refs.Add(value != null && value.TryGetValue(out number) ? number : -1);
            }
        }

        private static int FindNextStepStart(List<JsonObject> events, int start)
        {
            for (int i = start; i < events.Count; i++)
            {
                if (GetType(events[i]) == "step/start") return i;
            }
            return -1;
        }

        /// <summary>
        /// DSH requires event.seq to equal the event's position (dense, 0-based after the
        /// header) and the header to carry no seq at all. Renumbering therefore also has to
        /// remap every seq reference stored inside payloads.
        /// </summary>
        private static int RenumberAndRemap(List<JsonObject> events)
        {
            Dictionary<int, int> oldToNew = new Dictionary<int, int>();
            for (int i = 1; i < events.Count; i++)
            {
                int old = ReadInt(events[i], "seq");
                if (old >= 0 && !oldToNew.ContainsKey(old)) oldToNew[old] = i - 1;
            }

            int changed = 0;
            for (int i = 1; i < events.Count; i++)
            {
                JsonObject evt = events[i];
                int own = i - 1;
                JsonObject data = evt["data"] as JsonObject;
                if (data != null) RemapReferences(evt, data, own, oldToNew);
                if (ReadInt(evt, "seq") != own)
                {
                    evt["seq"] = own;
                    changed++;
                }
            }

            if (events[0].ContainsKey("seq"))
            {
                events[0].Remove("seq");
                changed++;
            }
            return changed;
        }

        private static int MapReference(int reference, int own, Dictionary<int, int> oldToNew)
        {
            int mapped;
            if (!oldToNew.TryGetValue(reference, out mapped) || mapped < 0 || mapped >= own)
                throw new InvalidDataException("无法安全映射引用: " + reference);
            return mapped;
        }

        private static void RemapReferences(JsonObject evt, JsonObject data, int own, Dictionary<int, int> oldToNew)
        {
            string type = GetType(evt);

            if (type == "session-log-deepseek/delivery-accepted")
            {
                int old = ReadInt(data, "throughSeq");
                if (old >= 0)
                {
                    int mapped = MapReference(old, own, oldToNew);
                    if (mapped != old) data["throughSeq"] = mapped;
                }
            }

            if (type == "session/title" || type == "session/title-llm-request")
            {
                JsonArray array = data["messageSeqs"] as JsonArray;
                if (array != null)
                {
                    JsonArray mappedArray = new JsonArray();
                    foreach (JsonNode item in array)
                    {
                        JsonValue value = item as JsonValue;
                        int number;
                        if (value == null || !value.TryGetValue(out number)) continue;
                        mappedArray.Add(MapReference(number, own, oldToNew));
                    }
                    data["messageSeqs"] = mappedArray;
                }
            }

            if (type == "developer/message" && data.ContainsKey("headerSeq"))
            {
                int old = ReadInt(data, "headerSeq");
                data["headerSeq"] = MapReference(old, own, oldToNew);
            }

            if (type == "command/done" && data.ContainsKey("sourceEventSeq"))
                data["sourceEventSeq"] = MapReference(ReadInt(data, "sourceEventSeq"), own, oldToNew);

            if (type == "compaction/summary" || type == "compaction/prune")
            {
                JsonArray shadowed = data["shadowedSeqs"] as JsonArray;
                if (shadowed != null)
                {
                    JsonArray mappedArray = new JsonArray();
                    foreach (JsonNode item in shadowed)
                    {
                        JsonValue value = item as JsonValue;
                        int number;
                        if (value == null || !value.TryGetValue(out number)) continue;
                        mappedArray.Add(MapReference(number, own, oldToNew));
                    }
                    data["shadowedSeqs"] = mappedArray;
                }

                JsonObject range = data["shadowedRange"] as JsonObject;
                if (range != null)
                {
                    int start = MapReference(ReadInt(range, "start"), own, oldToNew);
                    int end = MapReference(ReadInt(range, "end"), own, oldToNew);
                    if (end < start) throw new InvalidDataException("压缩范围顺序无效。");
                    range["start"] = start;
                    range["end"] = end;
                }
            }
        }

    }
}

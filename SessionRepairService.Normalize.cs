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
        /// <summary>Only fills developer/message turn/step when they are missing or non-positive.</summary>
        private static void FixDeveloperSteps(List<JsonObject> events)
        {
            int openTurn = 0;
            int openStep = 0;
            for (int i = 1; i < events.Count; i++)
            {
                JsonObject evt = events[i];
                if (IsDeveloperMessage(evt))
                {
                    JsonObject data = evt["data"] as JsonObject;
                    if (data == null) throw new InvalidDataException("developer/message 没有 data 对象，无法安全修复。");
                    int turn = ReadInt(data, "turn");
                    int step = ReadInt(data, "step");
                    if (turn <= 0 || step <= 0)
                    {
                        if (openStep > 0)
                        {
                            data["turn"] = openTurn;
                            data["step"] = openStep;
                        }
                        else
                        {
                            int next = FindNextStepStart(events, i + 1);
                            if (next < 0)
                                throw new InvalidDataException("developer/message 前面没有打开的 step，后面也没有 step/start，无法安全修复。");
                            JsonObject nextData = events[next]["data"] as JsonObject;
                            if (nextData == null)
                                throw new InvalidDataException("后续 step/start 没有 data 对象，无法安全修复。");
                            data["turn"] = ReadInt(nextData, "turn");
                            data["step"] = ReadInt(nextData, "step");
                        }
                    }
                }
                UpdateState(evt, ref openTurn, ref openStep);
            }
        }

        /// <summary>Re-reads the rewritten log and applies the same rules DSH applies on open.</summary>
        private static void Verify(string path)
        {
            SessionLogData log = Load(path);
            if (!log.Checksummed)
                throw new InvalidDataException("修复后的日志帧缺少 zstd 校验和。");
            List<SessionIssue> issues = FindIssues(log.Events);
            if (issues.Count > 0)
                throw new InvalidDataException("修复后的日志没有通过复验：" + issues[0].Reason);
        }

        private static void WriteFrames(string path, List<JsonObject> events)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            WriteFrames(stream, events);
        }

        private static void WriteFrames(Stream stream, List<JsonObject> events)
        {
            using (Compressor compressor = new Compressor(3))
            {
                // DSH writes one checksummed frame per batch; keep the same physical encoding.
                compressor.SetParameter(ZstdSharp.Unsafe.ZSTD_cParameter.ZSTD_c_checksumFlag, 1);
                foreach (JsonObject evt in events)
                {
                    string line = evt.ToJsonString(JsonOptions) + "\n";
                    byte[] frame = compressor.Wrap(Encoding.UTF8.GetBytes(line)).ToArray();
                    stream.Write(frame, 0, frame.Length);
                }
            }
        }

        private static void UpdateState(JsonObject evt, ref int openTurn, ref int openStep)
        {
            string type = GetType(evt);
            JsonObject data = evt["data"] as JsonObject;
            if (type == "turn/start")
            {
                openTurn = data == null ? 0 : ReadInt(data, "turn");
                openStep = 0;
            }
            else if (type == "step/start")
            {
                if (data != null)
                {
                    int turn = ReadInt(data, "turn");
                    if (turn > 0) openTurn = turn;
                    openStep = ReadInt(data, "step");
                }
            }
            else if (type == "step/end")
            {
                if (data != null && ReadInt(data, "turn") == openTurn && ReadInt(data, "step") == openStep)
                    openStep = 0;
            }
            else if (type == "turn/end")
            {
                openTurn = 0;
                openStep = 0;
            }
        }

        private static bool IsDeveloperMessage(JsonObject evt)
        {
            return GetType(evt) == "developer/message";
        }

        private static string GetType(JsonObject evt)
        {
            JsonValue value = evt["type"] as JsonValue;
            return value == null ? "" : value.ToString();
        }

        private static int ReadInt(JsonObject obj, string name)
        {
            if (obj == null) return -1;
            JsonValue value = obj[name] as JsonValue;
            int number;
            if (value != null && value.TryGetValue(out number)) return number;
            return -1;
        }
    }
}

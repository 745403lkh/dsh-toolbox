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
        private sealed class SessionLogData
        {
            public int Frames;
            public bool Checksummed;
            public List<JsonObject> Events;
        }

        private sealed class FrameInfo
        {
            public int Start;
            public int End;
            public bool Checksummed;
        }

        /// <summary>
        /// Walks the concatenated zstd frame container structurally, exactly like
        /// DSH's scanZstdFrames: magic, frame header, block headers, optional
        /// checksum. Never searches for magic bytes inside compressed payloads.
        /// </summary>
        private static List<FrameInfo> ScanFrames(byte[] raw, out int tornStart)
        {
            List<FrameInfo> frames = new List<FrameInfo>();
            tornStart = -1;
            int pos = 0;
            while (pos < raw.Length)
            {
                if (raw.Length - pos < 5)
                {
                    tornStart = pos;
                    break;
                }
                if (raw[pos] != 0x28 || raw[pos + 1] != 0xB5 || raw[pos + 2] != 0x2F || raw[pos + 3] != 0xFD)
                    throw new InvalidDataException("不是有效的 zstd 帧序列（位置 " + pos + " 不是帧起始）。");

                byte descriptor = raw[pos + 4];
                bool singleSegment = (descriptor & 0x20) != 0;
                bool hasChecksum = (descriptor & 0x04) != 0;
                int dictFlag = descriptor & 0x03;
                int contentSizeFlag = (descriptor >> 6) & 0x03;

                int cursor = pos + 5;
                if (!singleSegment) cursor += 1;
                if (dictFlag == 1) cursor += 1;
                else if (dictFlag == 2) cursor += 2;
                else if (dictFlag == 3) cursor += 4;
                if (contentSizeFlag == 0) { if (singleSegment) cursor += 1; }
                else if (contentSizeFlag == 1) cursor += 2;
                else if (contentSizeFlag == 2) cursor += 4;
                else cursor += 8;

                if (cursor > raw.Length)
                {
                    tornStart = pos;
                    break;
                }

                bool complete = true;
                int end = cursor;
                while (true)
                {
                    if (end + 3 > raw.Length) { complete = false; break; }
                    int blockHeader = raw[end] | (raw[end + 1] << 8) | (raw[end + 2] << 16);
                    bool lastBlock = (blockHeader & 1) != 0;
                    int blockType = (blockHeader >> 1) & 0x03;
                    int blockSize = blockHeader >> 3;
                    end += 3;
                    int payload = blockType == 1 ? 1 : blockSize;
                    if (end + payload > raw.Length) { complete = false; break; }
                    end += payload;
                    if (lastBlock) break;
                }

                if (!complete)
                {
                    tornStart = pos;
                    break;
                }

                if (hasChecksum)
                {
                    if (end + 4 > raw.Length)
                    {
                        tornStart = pos;
                        break;
                    }
                    end += 4;
                }

                frames.Add(new FrameInfo { Start = pos, End = end, Checksummed = hasChecksum });
                pos = end;
            }
            return frames;
        }

        private static string DecodeFrame(byte[] raw, FrameInfo frame)
        {
            using (Decompressor decompressor = new Decompressor())
            {
                byte[] slice = new byte[frame.End - frame.Start];
                Buffer.BlockCopy(raw, frame.Start, slice, 0, slice.Length);
                return Encoding.UTF8.GetString(decompressor.Unwrap(slice).ToArray());
            }
        }

        internal static JsonObject ReadSessionHeader(string path)
        {
            byte[] raw = ReadHead(path, 256 * 1024);
            var first = ScanFrames(raw, out _).FirstOrDefault();
            if (first == null) throw new InvalidDataException("无法读取会话头。");
            var line = DecodeFrame(raw, first).Split('\n', 2)[0];
            if (JsonNode.Parse(line) is not JsonObject header || GetType(header) != "session")
                throw new InvalidDataException("会话头格式错误。");
            return header;
        }

        private static SessionLogData Load(string path) => Load(File.ReadAllBytes(path));

        private static SessionLogData Load(byte[] raw)
        {
            int tornStart;
            List<FrameInfo> frames = ScanFrames(raw, out tornStart);
            if (frames.Count == 0)
                throw new InvalidDataException("日志里没有完整的 zstd 帧。");

            StringBuilder text = new StringBuilder();
            bool checksummed = true;
            for (int i = 0; i < frames.Count; i++)
            {
                try
                {
                    text.Append(DecodeFrame(raw, frames[i]));
                }
                catch (Exception error)
                {
                    throw new InvalidDataException("第 " + (i + 1) + " 个 zstd 帧无法解压：" + error.Message);
                }
                checksummed = checksummed && frames[i].Checksummed;
            }

            if (tornStart >= 0)
                throw new InvalidDataException("日志末尾有一段不完整的 zstd 帧（可能在写入时中断）。请先让 DSH 打开一次该会话完成尾部恢复，再修复。");

            string[] lines = text.ToString().Replace("\r\n", "\n").Split('\n');
            List<JsonObject> events = new List<JsonObject>();
            foreach (string line in lines)
            {
                if (line.Length == 0) continue;
                JsonNode node;
                try { node = JsonNode.Parse(line); }
                catch (Exception error) { throw new InvalidDataException("JSONL 行无法解析：" + error.Message); }
                JsonObject obj = node as JsonObject;
                if (obj == null) throw new InvalidDataException("JSONL 行不是 JSON 对象。");
                events.Add(obj);
            }

            return new SessionLogData { Frames = frames.Count, Checksummed = checksummed, Events = events };
        }

        /// <summary>Events of a session log, for the session editor to rewrite the header.</summary>
        internal static List<JsonObject> ReadEventsForEdit(string path)
        {
            return Load(path).Events;
        }

        /// <summary>Writes events as one checksummed zstd frame per line (same shape the repair does).</summary>
        internal static void WriteEventsForEdit(string path, List<JsonObject> events)
        {
            WriteFrames(path, events);
        }

    }
}

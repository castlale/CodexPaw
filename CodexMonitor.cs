using System.Text.Json;

namespace CodexPaw;

enum Phase { Offline, Idle, Thinking, Tool, Editing, Compact, Waiting, Done, Interrupted, Error }
readonly record struct Signal(Phase Phase, DateTimeOffset Time);
readonly record struct Display(Phase Phase, int Active = 0);

sealed class CodexMonitor(string folder)
{
    // Keep byte offsets, never persist transcript content. LastWriteTime on Windows
    // can remain unchanged until Codex closes its writer.
    sealed class Cursor
    {
        public long Offset = -1;
        public Signal Last;
    }

    private readonly Dictionary<string, Cursor> files = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset nextScan;

    public Display Poll(DateTimeOffset now)
    {
        if (now >= nextScan)
        {
            try
            {
                var paths = Directory.GetFiles(folder, "rollout-*.jsonl", SearchOption.AllDirectories);
                var present = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var old in files.Keys.Where(k => !present.Contains(k)).ToArray())
                    files.Remove(old);
                foreach (var path in paths)
                {
                    if (files.ContainsKey(path)) continue;
                    var info = new FileInfo(path);
                    if (!info.Exists) continue;
                    bool recent = now.UtcDateTime - info.LastWriteTimeUtc < TimeSpan.FromHours(12);
                    files[path] = new Cursor { Offset = recent ? -1 : info.Length };
                }
                nextScan = now.AddSeconds(3);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return new(Phase.Offline);
            }
        }

        int active = 0, readable = 0;
        Signal latest = default, work = default;
        foreach (var (path, cursor) in files)
        {
            try
            {
                var length = new FileInfo(path).Length;
                if (length != cursor.Offset) ReadTail(path, cursor, length);
                readable++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            var last = cursor.Last;
            var age = now - last.Time;
            if (age < TimeSpan.FromSeconds(-5) || age > TimeSpan.FromMinutes(10)) continue;
            if (last.Phase is Phase.Done or Phase.Error or Phase.Interrupted)
            {
                if (last.Time > latest.Time) latest = last;
            }
            else
            {
                active++;
                if (last.Phase == Phase.Waiting || (work.Phase != Phase.Waiting && last.Time > work.Time))
                    work = last;
            }
        }
        if (active > 0) return new(work.Phase, active);
        if (now - latest.Time < TimeSpan.FromSeconds(12)) return new(latest.Phase);
        return new(files.Count > 0 && readable == 0 ? Phase.Offline : Phase.Idle);
    }

    private static void ReadTail(string path, Cursor cursor, long length)
    {
        if (cursor.Offset > length) cursor.Last = default;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        long start = Math.Max(0, Math.Max(cursor.Offset > length ? 0 : cursor.Offset, length - 262144));
        stream.Position = start;
        var bytes = new byte[length - start];
        stream.ReadExactly(bytes);
        int pos = 0;
        while (pos < bytes.Length)
        {
            var end = Array.IndexOf(bytes, (byte)'\n', pos);
            if (end < 0) break; // Retry incomplete records on the next poll.
            var line = bytes.AsSpan(pos, end - pos);
            if (Parse(line) is Signal signal) cursor.Last = signal;
            pos = end + 1;
        }
        cursor.Offset = start + pos;
    }

    internal static Signal? Parse(ReadOnlySpan<byte> line)
    {
        if (line.IsEmpty || line[0] != '{') return null;
        try
        {
            // Read only the event envelope. Skip command arguments, text, outputs and images.
            var r = new Utf8JsonReader(line);
            string? kind = null, type = null, name = null, item = null;
            DateTimeOffset time = default;
            bool inPayload = false, inItem = false;
            while (r.Read())
            {
                if (r.TokenType == JsonTokenType.EndObject)
                {
                    if (r.CurrentDepth == 2) inItem = false;
                    if (r.CurrentDepth == 1) inPayload = false;
                }
                if (r.TokenType != JsonTokenType.PropertyName) continue;
                int depth = r.CurrentDepth;
                if (depth == 1 && r.ValueTextEquals("payload"u8)) { inPayload = true; continue; }
                if (depth == 2 && inPayload && r.ValueTextEquals("item"u8)) { inItem = true; continue; }
                if (depth == 1 && r.ValueTextEquals("timestamp"u8))
                {
                    if (!r.Read() || r.TokenType != JsonTokenType.String || !r.TryGetDateTimeOffset(out time)) return null;
                }
                else if (r.ValueTextEquals("type"u8))
                {
                    if (!r.Read() || r.TokenType != JsonTokenType.String) return null;
                    if (depth == 1) kind = r.GetString();
                    if (depth == 2 && inPayload) type = r.GetString();
                    if (depth == 3 && inItem) item = r.GetString();
                }
                else if (depth == 2 && inPayload && r.ValueTextEquals("name"u8))
                {
                    if (r.Read() && r.TokenType == JsonTokenType.String) name = r.GetString();
                }
                else { if (!r.Read()) return null; r.Skip(); }
            }
            Phase? phase = (kind, type) switch
            {
                ("event_msg", "task_started" or "user_message") => Phase.Thinking,
                ("event_msg", "task_complete") => Phase.Done,
                ("event_msg", "turn_aborted") => Phase.Interrupted,
                ("event_msg", "error") => Phase.Error,
                ("event_msg", "item_completed") when item == "FileChange" => Phase.Editing,
                ("event_msg", "item_completed") when item == "CommandExecution" => Phase.Tool,
                ("compacted", _) or ("response_item", "compaction") => Phase.Compact,
                ("response_item", "reasoning") => Phase.Thinking,
                ("response_item", "function_call" or "custom_tool_call") => name switch
                {
                    "apply_patch" => Phase.Editing,
                    "request_user_input" => Phase.Waiting,
                    _ => Phase.Tool
                },
                _ => null
            };
            return phase.HasValue && time != default ? new(phase.Value, time) : null;
        }
        catch (JsonException) { return null; }
    }
}

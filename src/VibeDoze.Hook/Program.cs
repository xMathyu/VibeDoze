using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace VibeDoze.Hook
{
    /// <summary>
    /// "VibeDoze.Hook.exe claude|codex" — started by the agent's hook system with the event JSON on stdin.
    /// Forwards a one-line summary to the running VibeDoze over a named pipe, then exits.
    /// Never fails loudly: if VibeDoze isn't running it just exits 0.
    /// </summary>
    internal static class Program
    {
        /// <summary>Kept for parsing: a SubagentStop carries the subagent's whole last message, which can be long.</summary>
        private const int ParseBytes = 256 * 1024;

        private static int Main(string[] args)
        {
            if (args.Length >= 3 && args[0] == "watchdog") return Watchdog(args[1], args[2]);
            if (args.Length >= 4 && args[0] == "update") return Update(args[1], args[2], args[3]);
            try
            {
                string agent = args.Length > 0 ? args[0].ToLowerInvariant() : "claude";
                string payload = ReadStdin();
                // Codex legacy "notify" passes the JSON as the last argument instead of stdin.
                if (payload.Length == 0 && args.Length > 1 && args[args.Length - 1].TrimStart().StartsWith("{"))
                    payload = args[args.Length - 1];

                var f = TopLevelStrings(payload);
                string line = string.Join("\t",
                    "v2",
                    Clean(agent),
                    Clean(Get(f, "hook_event_name") ?? Get(f, "type") ?? "unknown"),
                    Clean(Get(f, "session_id") ?? Get(f, "thread-id")),
                    Clean(Get(f, "cwd")),
                    Clean(Get(f, "notification_type")),
                    // Only in events from a subagent (Claude Code): tells its work apart from the main agent's.
                    Clean(Get(f, "agent_id")),
                    Clean(Get(f, "agent_type"))) + "\n";

                // Codex's elevated Windows sandbox runs hooks as a separate sandbox account but keeps the
                // session's environment, so USERNAME still names the real user (and VibeDoze's pipe).
                string user = Environment.GetEnvironmentVariable("USERNAME");
                if (string.IsNullOrEmpty(user)) user = Environment.UserName;
                string pipeName = "VibeDoze-" + user.ToLowerInvariant();
                using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
                {
                    pipe.Connect(300);
                    byte[] bytes = Encoding.UTF8.GetBytes(line);
                    pipe.Write(bytes, 0, bytes.Length);
                    pipe.Flush();
                    // Stay alive until VibeDoze has looked at our parent processes (it answers with one byte).
                    var ack = pipe.BeginRead(new byte[1], 0, 1, null, null);
                    ack.AsyncWaitHandle.WaitOne(1500);
                }
            }
            catch
            {
                // VibeDoze not running, or anything else: never disturb the agent.
            }
            return 0;
        }

        /// <summary>
        /// "VibeDoze.Hook.exe watchdog &lt;pid&gt; &lt;VibeDoze.exe&gt;" — while VibeDoze overrides the lid action,
        /// wait for it; if it dies without restoring (crash / killed), run "VibeDoze.exe restore-lid".
        /// Lives in this tiny exe so it costs a few MB instead of a second copy of the app.
        /// </summary>
        private static int Watchdog(string pidText, string mainExe)
        {
            try
            {
                int pid = int.Parse(pidText);
                using (var released = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\VibeDoze.OverrideReleased"))
                using (var parent = System.Diagnostics.Process.GetProcessById(pid))
                using (var parentExited = new ManualResetEvent(false))
                {
                    parentExited.SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(parent.Handle, false);
                    int signaled = WaitHandle.WaitAny(new WaitHandle[] { released, parentExited });
                    if (signaled == 0) return 0; // override released normally
                }
            }
            catch
            {
                // Parent already gone (GetProcessById / Handle throw) → restore below.
                // restore-lid only acts if something is still applied, so a spurious run is harmless.
            }

            try
            {
                var restore = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(mainExe, "restore-lid")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                restore?.WaitForExit(60000);
            }
            catch
            {
                return 1;
            }
            return 0;
        }

        /// <summary>
        /// "VibeDoze.Hook.exe update &lt;pid&gt; &lt;newExe&gt; &lt;targetExe&gt;" — waits for VibeDoze to exit, swaps in the
        /// downloaded (already verified) exe keeping a backup until the swap succeeded, then starts VibeDoze again.
        /// If anything fails the previous exe stays in place and is started instead.
        /// </summary>
        private static int Update(string pidText, string source, string target)
        {
            try
            {
                using (var old = System.Diagnostics.Process.GetProcessById(int.Parse(pidText)))
                    old.WaitForExit(60000);
            }
            catch
            {
                // already exited
            }

            string staged = target + ".new";
            string backup = target + ".bak";
            bool updated = false;
            for (int attempt = 0; attempt < 40 && !updated; attempt++)
            {
                try
                {
                    File.Copy(source, staged, true);       // a failed copy never touches the current exe
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(target, backup);
                    try
                    {
                        File.Move(staged, target);
                    }
                    catch
                    {
                        File.Move(backup, target);       // put the old one back
                        throw;
                    }
                    updated = true;
                }
                catch
                {
                    Thread.Sleep(500);                   // antivirus scan / file still locked
                }
            }

            if (updated)
            {
                TryDelete(backup);
                TryDelete(source);
            }
            else if (!File.Exists(target) && File.Exists(backup))
            {
                try { File.Move(backup, target); } catch { /* nothing else we can do */ }
            }
            TryDelete(staged);

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target,
                    updated ? "--background --updated" : "--background --update-failed") { UseShellExecute = false });
            }
            catch
            {
                return 1;
            }
            return updated ? 0 : 1;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // best effort
            }
        }

        private static string ReadStdin()
        {
            string result = string.Empty;
            var reader = new Thread(() =>
            {
                try
                {
                    using (var stdin = Console.OpenStandardInput())
                    {
                        var kept = new MemoryStream();
                        var buffer = new byte[32 * 1024];
                        int n;
                        while ((n = stdin.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            // Keep the head (top-level fields come first); drain the rest so the agent never sees a broken pipe.
                            if (kept.Length < ParseBytes) kept.Write(buffer, 0, (int)Math.Min(n, ParseBytes - kept.Length));
                        }
                        result = Encoding.UTF8.GetString(kept.ToArray());
                    }
                }
                catch
                {
                    // no stdin
                }
            }) { IsBackground = true };
            reader.Start();
            reader.Join(2000);
            return result;
        }

        private static string Get(Dictionary<string, string> fields, string name)
        {
            string value;
            return fields.TryGetValue(name, out value) ? value : null;
        }

        /// <summary>
        /// The root object's string properties. Nested values are skipped: a SubagentStop lists the session's other
        /// subagents (background_tasks), each with its own agent_type. Tolerates a payload cut off at ParseBytes.
        /// </summary>
        internal static Dictionary<string, string> TopLevelStrings(string json)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            int i = string.IsNullOrEmpty(json) ? -1 : json.IndexOf('{');
            if (i < 0) return result;
            i++;
            int depth = 1;
            bool expectKey = true;
            string key = null;
            while (i < json.Length)
            {
                char c = json[i];
                if (c == '"')
                {
                    bool keep = depth == 1;
                    string s = ReadString(json, ref i, keep);
                    if (s == null) break; // cut off
                    if (keep)
                    {
                        if (expectKey) key = s;
                        else if (key != null)
                        {
                            if (s.Length < 4096) result[key] = s;
                            key = null;
                        }
                    }
                    continue;
                }
                switch (c)
                {
                    case '{':
                    case '[':
                        depth++;
                        break;
                    case '}':
                    case ']':
                        if (--depth == 0) return result;
                        break;
                    case ':':
                        if (depth == 1) expectKey = false;
                        break;
                    case ',':
                        if (depth == 1)
                        {
                            expectKey = true;
                            key = null;
                        }
                        break;
                }
                i++;
            }
            return result;
        }

        /// <summary>Reads the JSON string at json[i] (its opening quote) and leaves i after it. Null if it's cut off.</summary>
        private static string ReadString(string json, ref int i, bool keep)
        {
            var text = keep ? new StringBuilder() : null;
            i++;
            while (i < json.Length)
            {
                char c = json[i++];
                if (c == '"') return keep ? text.ToString() : string.Empty;
                if (c != '\\')
                {
                    if (keep) text.Append(c);
                    continue;
                }
                if (i >= json.Length) return null;
                char e = json[i++];
                if (e == 'u')
                {
                    int code;
                    if (i + 4 > json.Length
                        || !int.TryParse(json.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        return null;
                    i += 4;
                    if (keep) text.Append((char)code);
                    continue;
                }
                if (!keep) continue;
                switch (e)
                {
                    case 'n': text.Append('\n'); break;
                    case 't': text.Append('\t'); break;
                    case 'r': text.Append('\r'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    default: text.Append(e); break; // \" \\ \/
                }
            }
            return null;
        }

        private static string Clean(string value) =>
            value == null ? string.Empty : value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }
}

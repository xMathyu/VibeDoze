namespace VibeDoze.Core;

public enum TurnState
{
    Idle,
    Working,
    Waiting,
}

internal sealed class Conversation
{
    public required string Id { get; init; }
    public TurnState State { get; set; } = TurnState.Idle;
    public DateTime StateSinceUtc { get; set; }
    public DateTime LastEventUtc { get; set; }
    public DateTime LastWorkingUtc { get; set; } = DateTime.MinValue;
    public long LastClientTicks { get; set; }
    public string? Cwd { get; set; }
    /// <summary>A Paperclip run's last sign of life (see PaperclipRun.Sign).</summary>
    public string? Sign { get; set; }
    /// <summary>Subagents by agent_id. They can keep working after the main agent ended its turn (background).</summary>
    public Dictionary<string, Subagent> Subagents { get; } = new();
}

internal sealed class Subagent
{
    public required string Type { get; init; }
    /// <summary>Hook start time (FILETIME) of its newest event: async hooks can arrive out of order.</summary>
    public long ClientTicks { get; set; }
    public DateTime LastSeenUtc { get; set; }
    /// <summary>SubagentStop arrived. Kept for a while so a late, older event doesn't bring it back.</summary>
    public bool Done { get; set; }
}

/// <summary>A running agent (root process) plus the conversations its hooks reported.</summary>
internal sealed class AgentProcess
{
    public required string Key { get; init; }
    public int Pid { get; init; }
    public AgentKind Kind { get; set; }
    public string Host { get; set; } = "…";
    public string? ExePath { get; set; }
    /// <summary>Codex's app-server (see AgentRules.IsServer): only its hooks tell when it works.</summary>
    public bool Server { get; set; }
    /// <summary>Runs on a server reached over SSH (Host is its name): only its hooks reach us, no process or CPU.</summary>
    public bool Remote { get; set; }
    /// <summary>The Paperclip company it works for. Its conversations are the runs Paperclip reported.</summary>
    public string? Company { get; set; }
    public double CpuPercent { get; set; }
    public DateTime FirstSeenUtc { get; init; }
    /// <summary>When the process started (MinValue if unknown).</summary>
    public DateTime StartedUtc { get; set; } = DateTime.MinValue;
    public DateTime LastCpuActiveUtc { get; set; } = DateTime.MinValue;
    /// <summary>Consecutive scans (~3 s each) above the CPU threshold.</summary>
    public int CpuActiveStreak { get; set; }
    /// <summary>Last scan of a streak long enough to be work, not a background spike.</summary>
    public DateTime LastCpuSustainedUtc { get; set; } = DateTime.MinValue;
    public DateTime LastHookUtc { get; set; } = DateTime.MinValue;
    public bool SeenByScanner { get; set; }
    public Dictionary<string, Conversation> Conversations { get; } = new();

    // ── computed by Evaluate ──
    public bool HasHooks => LastHookUtc != DateTime.MinValue;
    /// <summary>Tracked by hooks (its own, or its kind's are installed and working): CPU isn't read as work.</summary>
    public bool HookDriven { get; set; }
    public bool Busy { get; set; }
    public DateTime? BusySinceUtc { get; set; }
    public bool Working { get; set; }
    public bool Waiting { get; set; }
    /// <summary>Subagents working right now, in all its conversations.</summary>
    public int Subagents { get; set; }
    public DateTime LastWorkUtc { get; set; } = DateTime.MinValue;
    public TimeSpan Grace { get; set; }

    public string? Project => Company ?? Conversations.Values
        .Where(c => !string.IsNullOrEmpty(c.Cwd))
        .OrderByDescending(c => c.LastEventUtc)
        .Select(c => Path.GetFileName(c.Cwd!.TrimEnd('\\', '/')))
        .FirstOrDefault();
}

/// <summary>
/// Combines two signals per agent:
///  • hooks (precise): UserPromptSubmit → working … Stop → idle; SubagentStart … SubagentStop → a subagent
///    works, even after the main agent ended its turn (background subagents);
///  • CPU of the agent's process tree (fallback when hooks aren't installed).
/// An agent is "busy" while working and for a grace period after it finishes.
/// </summary>
internal sealed class AgentTracker
{
    /// <summary>
    /// Scans in a row above the CPU threshold before CPU alone counts as work: a spike shorter than a scan
    /// (a periodic refresh, a network retry) touches at most two.
    /// </summary>
    private const int SustainedCpuScans = 3;

    /// <summary>CPU right after a process starts is its startup (config, plugins, MCP servers), not a turn.</summary>
    private static readonly TimeSpan CpuWarmUp = TimeSpan.FromSeconds(60);

    /// <summary>How long a finished subagent is remembered: async hooks arrive within seconds, out of order.</summary>
    private static readonly TimeSpan FinishedSubagentMemory = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, AgentProcess> _procs = new();
    private Dictionary<string, string> _aliases = new(); // agent key inside a tree → root key

    public IReadOnlyCollection<AgentProcess> Processes => _procs.Values;
    public Dictionary<AgentKind, DateTime> LastHookByKind { get; } = new();

    /// <summary>Processes known from hooks, so the scanner tracks them even if the name rules don't match.</summary>
    public IReadOnlyDictionary<int, (long Creation, AgentKind Kind)> Pinned =>
        _procs.Values
            .Where(p => p.HasHooks && p.Pid != 0 && TryParseCreation(p.Key, out _))
            .GroupBy(p => p.Pid)
            .ToDictionary(g => g.Key, g =>
            {
                TryParseCreation(g.First().Key, out long c);
                return (c, g.First().Kind);
            });

    public void ApplyScan(List<AgentSample> samples, IReadOnlyDictionary<string, string> aliases,
        double cpuThreshold, DateTime now)
    {
        _aliases = new Dictionary<string, string>(aliases);
        var seen = new HashSet<string>();
        foreach (var s in samples)
        {
            if (!_procs.TryGetValue(s.Key, out var p))
            {
                p = new AgentProcess { Key = s.Key, Pid = s.Pid, Kind = s.Kind, FirstSeenUtc = now };
                _procs[s.Key] = p;
            }
            p.Host = s.Host;
            p.ExePath = s.ExePath;
            p.Server = s.Server;
            if (s.Creation > 0) p.StartedUtc = DateTime.FromFileTimeUtc(s.Creation);
            p.CpuPercent = s.CpuPercent;
            p.SeenByScanner = true;
            if (s.CpuPercent >= cpuThreshold)
            {
                p.LastCpuActiveUtc = now;
                p.CpuActiveStreak++;
                if (p.CpuActiveStreak >= SustainedCpuScans && now - p.StartedUtc > CpuWarmUp)
                    p.LastCpuSustainedUtc = now;
            }
            else
            {
                p.CpuActiveStreak = 0;
            }
            seen.Add(s.Key);
        }

        foreach (var p in _procs.Values.ToList())
        {
            if (seen.Contains(p.Key) || p.Kind == AgentKind.Paperclip) continue; // see ApplyPaperclip

            // A hook reported a process that turned out to live inside another agent's tree: merge it.
            if (_aliases.TryGetValue(p.Key, out var rootKey) && _procs.TryGetValue(rootKey, out var root) && root != p)
            {
                foreach (var (id, conv) in p.Conversations) root.Conversations[id] = conv;
                if (p.LastHookUtc > root.LastHookUtc) root.LastHookUtc = p.LastHookUtc;
                _procs.Remove(p.Key);
                continue;
            }

            bool hookOnly = p.Pid == 0;
            if (hookOnly)
            {
                bool stale = !p.Conversations.Values.Any(c => c.State == TurnState.Working)
                             && now - p.LastHookUtc > TimeSpan.FromHours(1);
                if (stale) _procs.Remove(p.Key);
            }
            else if (p.SeenByScanner || now - p.FirstSeenUtc > TimeSpan.FromSeconds(15))
            {
                _procs.Remove(p.Key); // process exited
            }
        }
    }

    /// <summary>
    /// The runs Paperclip has in progress right now. Each of its agents is one entry, and each run a conversation
    /// that works until it's gone from the list.
    /// </summary>
    public void ApplyPaperclip(IReadOnlyList<PaperclipRun> runs, DateTime now)
    {
        foreach (var run in runs)
        {
            string key = $"paperclip:{run.AgentId}";
            if (!_procs.TryGetValue(key, out var p))
                _procs[key] = p = new AgentProcess { Key = key, Kind = AgentKind.Paperclip, FirstSeenUtc = now };
            p.Host = run.Agent;
            p.Company = run.Company;

            bool isNew = !p.Conversations.TryGetValue(run.Id, out var conv);
            if (conv is null) p.Conversations[run.Id] = conv = new Conversation { Id = run.Id, StateSinceUtc = now };
            // Without signs to follow, Paperclip saying it runs is one. A silent run ends as a silent turn does (see
            // Evaluate), and only a new sign brings it back.
            if (!isNew && run.Sign is not null && run.Sign == conv.Sign) continue;
            conv.Sign = run.Sign;
            conv.LastEventUtc = now;
            SetRunState(p, conv, TurnState.Working, now);
        }

        var listed = runs.Select(r => r.Id).ToHashSet();
        foreach (var p in _procs.Values.Where(p => p.Kind == AgentKind.Paperclip).ToList())
        {
            foreach (var conv in p.Conversations.Values.Where(c => !listed.Contains(c.Id)).ToList())
            {
                SetRunState(p, conv, TurnState.Idle, now);
                // An agent that goes from task to task never leaves the list: drop its old runs (past any grace).
                if (now - conv.LastWorkingUtc > TimeSpan.FromHours(2)) p.Conversations.Remove(conv.Id);
            }
            // Kept until its grace ends, then forgotten: there's no process left to show.
            if (!p.Busy && !p.Conversations.Keys.Any(listed.Contains)) _procs.Remove(p.Key);
        }
    }

    private static void SetRunState(AgentProcess p, Conversation conv, TurnState next, DateTime now)
    {
        if (conv.State == next) return;
        Log.Info($"Paperclip ({p.Host}): {conv.State} → {next}");
        conv.State = next;
        conv.StateSinceUtc = now;
        conv.LastWorkingUtc = now;
    }

    public void OnHook(HookMessage m, DateTime now)
    {
        var kind = m.Agent == "codex" ? AgentKind.Codex : AgentKind.Claude;
        if (m.RemoteHost is null) LastHookByKind[kind] = now; // tells whether this laptop's hooks work

        string key = m.RemoteHost is { } host ? $"ssh:{host}:{m.Agent}:{m.SessionId ?? "default"}"
            : m.AgentPid != 0 ? AgentScanner.MakeKey(m.AgentPid, m.AgentCreation)
            : $"hook:{m.Agent}:{m.SessionId ?? "default"}";
        if (_aliases.TryGetValue(key, out var root)) key = root;

        if (!_procs.TryGetValue(key, out var p))
        {
            p = new AgentProcess { Key = key, Pid = m.AgentPid, Kind = kind, FirstSeenUtc = now };
            if (m.RemoteHost is not null)
            {
                p.Host = m.RemoteHost;
                p.Remote = true;
            }
            else if (m.AgentPid == 0)
            {
                p.Host = Loc.T("desconocido", "unknown");
            }
            _procs[key] = p;
        }
        p.LastHookUtc = now;

        // Claude Code's own helpers (prompt suggestions after a turn, /btw) report as subagents with no type:
        // they aren't the user's work, and counting them would wake every finished turn for a moment.
        if (!string.IsNullOrEmpty(m.SubagentId) && string.IsNullOrEmpty(m.SubagentType)) return;

        string convId = string.IsNullOrEmpty(m.SessionId) ? "default" : m.SessionId;
        if (IsEvent(m.Event, "SessionEnd"))
        {
            p.Conversations.Remove(convId);
            if (p.Remote && p.Conversations.Count == 0) _procs.Remove(key); // no process left to show
            return;
        }

        if (!p.Conversations.TryGetValue(convId, out var conv))
        {
            conv = new Conversation { Id = convId, StateSinceUtc = now };
            p.Conversations[convId] = conv;
        }
        string where = m.RemoteHost is { } h ? $"SSH {h}" : $"pid {m.AgentPid}";
        // Before the check below: that one orders the conversation's events, a subagent orders its own. A
        // SubagentStop arriving after a newer event of the main agent must still close the subagent.
        TrackSubagent(conv, m, now, $"{AgentRules.DisplayName(kind)} ({where})");
        if (m.ClientTicks != 0 && m.ClientTicks < conv.LastClientTicks) return; // older async hook arriving late
        conv.LastClientTicks = Math.Max(conv.LastClientTicks, m.ClientTicks);
        conv.LastEventUtc = now;
        if (!string.IsNullOrEmpty(m.Cwd)) conv.Cwd = m.Cwd;

        if (MapEvent(m.Event, m.NotificationType) is not { } next) return;
        if (next != conv.State)
        {
            int running = conv.Subagents.Values.Count(s => !s.Done);
            string still = next == TurnState.Idle && running > 0 ? $" · sigue{(running == 1 ? "" : "n")} {Count(running)}" : "";
            Log.Info($"{AgentRules.DisplayName(kind)} ({where}): {conv.State} → {next} [{m.Event}]{still}");
            if (conv.State == TurnState.Working) conv.LastWorkingUtc = now;
            conv.State = next;
            conv.StateSinceUtc = now;
        }
        if (conv.State == TurnState.Working) conv.LastWorkingUtc = now;
    }

    /// <param name="hookKinds">Kinds whose hooks are installed and have reported at least once.</param>
    /// <param name="lastInputUtc">Last keyboard or mouse input on this laptop.</param>
    public void Evaluate(DateTime now, AppSettings settings, IReadOnlySet<AgentKind> hookKinds, DateTime lastInputUtc)
    {
        var stale = TimeSpan.FromMinutes(settings.HookStaleMinutes);
        var hardCap = TimeSpan.FromMinutes(settings.HookHardCapMinutes);
        foreach (var p in _procs.Values)
        {
            bool working = false, waiting = false;
            var lastWork = DateTime.MinValue;
            int subagents = 0;

            foreach (var conv in p.Conversations.Values)
            {
                // Over SSH no hook arrives between answering a permission prompt and the end of the tool, and
                // there's no CPU to read: using this laptop after the prompt is taken as the answer. Otherwise
                // a long command could outlast the grace and the laptop would sleep in the middle of it.
                if (conv.State == TurnState.Waiting && p.Remote && lastInputUtc > conv.StateSinceUtc.AddSeconds(1))
                {
                    conv.State = TurnState.Working;
                    conv.StateSinceUtc = conv.LastEventUtc = lastInputUtc;
                }

                // Permission prompt answered → the tool runs and the tree uses CPU again. Require sustained
                // CPU (2+ scans) so an idle MCP server or watcher in the tree doesn't fake it.
                if (conv.State == TurnState.Waiting && p.CpuActiveStreak >= 2
                    && p.LastCpuActiveUtc > conv.StateSinceUtc.AddSeconds(5))
                {
                    conv.State = TurnState.Working;
                    conv.StateSinceUtc = p.LastCpuActiveUtc;
                }

                if (conv.State == TurnState.Working)
                {
                    var lastSign = Max(conv.LastEventUtc, p.LastCpuActiveUtc);
                    // Interrupted (Esc fires no Stop), crashed, or ended with an error that fired no hook.
                    // CPU alone (dev servers, watchers left running) can't keep a turn alive forever: an active
                    // turn produces tool hooks well within the hard cap.
                    // Paperclip itself says the run goes on, so its silence gets the whole hard cap (a long command).
                    if ((now - lastSign > stale && p.Kind != AgentKind.Paperclip) || now - conv.LastEventUtc > hardCap)
                    {
                        conv.State = TurnState.Idle;
                        conv.StateSinceUtc = now;
                        conv.LastWorkingUtc = Min(lastSign, conv.LastEventUtc + hardCap);
                        Log.Info($"{AgentRules.DisplayName(p.Kind)}: turno sin señales del agente, se da por terminado");
                    }
                    else
                    {
                        working = true;
                        conv.LastWorkingUtc = now;
                    }
                }

                // Subagents in the background go on after the main agent's Stop. One waiting for a permission
                // leaves the conversation Waiting: like the main agent, that waits for the user, not for work.
                int running = CountSubagents(p, conv, now, stale, hardCap);
                subagents += running;
                if (running > 0 && conv.State != TurnState.Waiting)
                {
                    working = true;
                    conv.LastWorkingUtc = now;
                }
                waiting |= conv.State == TurnState.Waiting;
                lastWork = Max(lastWork, conv.LastWorkingUtc);
            }

            // With its kind's hooks working, a process that hasn't reported yet (open since before VibeDoze
            // started) is idle: any turn would fire hooks. Its CPU proves nothing — an idle Claude Code left
            // open in a VS Code tab keeps using 1–4 % of a core.
            // Paperclip's word is as good as a hook.
            p.HookDriven = p.HasHooks || hookKinds.Contains(p.Kind) || p.Kind == AgentKind.Paperclip;
            if (!p.HookDriven && !p.Server) // an app-server's CPU follows the editor, not turns
            {
                // CPU-only detection: sustained CPU only (see SustainedCpuScans).
                working = now - p.LastCpuSustainedUtc < TimeSpan.FromSeconds(10);
                lastWork = Max(lastWork, p.LastCpuSustainedUtc);
            }

            int graceMinutes = p.HookDriven
                ? settings.FinishGraceMinutes
                : Math.Max(settings.FinishGraceMinutes, settings.CpuOnlyMinGraceMinutes);
            p.Grace = TimeSpan.FromMinutes(graceMinutes);
            p.Working = working;
            p.Waiting = waiting && !working;
            p.Subagents = subagents;
            p.LastWorkUtc = lastWork;

            bool busy = working || (lastWork != DateTime.MinValue && now - lastWork < p.Grace);
            if (busy && !p.Busy) p.BusySinceUtc = now;
            if (!busy) p.BusySinceUtc = null;
            p.Busy = busy;
        }
    }

    /// <summary>
    /// Follows one subagent from SubagentStart to SubagentStop; its tool events show it's still alive.
    /// Only SubagentStart opens one: a session open since before these hooks were installed fires no
    /// SubagentStop, and a subagent opened from its tool events would never close.
    /// </summary>
    private static void TrackSubagent(Conversation conv, HookMessage m, DateTime now, string who)
    {
        if (string.IsNullOrEmpty(m.SubagentId) || string.IsNullOrEmpty(m.SubagentType)) return;
        bool start = IsEvent(m.Event, "SubagentStart"), stop = IsEvent(m.Event, "SubagentStop");
        if (!conv.Subagents.TryGetValue(m.SubagentId, out var s))
        {
            if (!start && !stop) return;
            // A SubagentStop ahead of its own (late) SubagentStart is kept too, already finished, so the
            // start can't open it afterwards.
            s = new Subagent { Type = m.SubagentType, Done = true };
            conv.Subagents[m.SubagentId] = s;
        }
        if (m.ClientTicks != 0 && m.ClientTicks < s.ClientTicks) return; // older than what we know of it
        s.ClientTicks = Math.Max(s.ClientTicks, m.ClientTicks);
        s.LastSeenUtc = now;

        bool done = stop || (s.Done && !start); // after SubagentStop only a SubagentStart (resume) reopens it
        if (done == s.Done) return;
        s.Done = done;
        int running = conv.Subagents.Values.Count(x => !x.Done);
        Log.Info($"{who}: subagente {s.Type} {(done ? "terminó" : "empezó")} · {Count(running)} trabajando");
    }

    /// <summary>Running subagents of a conversation. Ends the ones that went silent, forgets old finished ones.</summary>
    private static int CountSubagents(AgentProcess p, Conversation conv, DateTime now, TimeSpan stale, TimeSpan hardCap)
    {
        if (conv.Subagents.Count == 0) return 0;
        int running = 0;
        foreach (var (id, s) in conv.Subagents.ToList())
        {
            if (s.Done)
            {
                if (now - s.LastSeenUtc > FinishedSubagentMemory) conv.Subagents.Remove(id);
                continue;
            }
            // Same rules as a turn: killed with its session, or a SubagentStop that never came.
            var lastSign = Max(s.LastSeenUtc, p.LastCpuActiveUtc);
            if (now - lastSign > stale || now - s.LastSeenUtc > hardCap)
            {
                conv.Subagents.Remove(id);
                Log.Info($"{AgentRules.DisplayName(p.Kind)}: subagente {s.Type} sin señales, se da por terminado");
                continue;
            }
            running++;
        }
        return running;
    }

    private static string Count(int subagents) => subagents == 1 ? "1 subagente" : $"{subagents} subagentes";

    private static TurnState? MapEvent(string evt, string? notificationType)
    {
        switch (evt.ToLowerInvariant())
        {
            // SubagentStart / SubagentStop: see TrackSubagent.
            case "userpromptsubmit":
            case "userpromptexpansion":
            case "pretooluse":
            case "posttooluse":
            case "posttoolusefailure":
            case "posttoolbatch":
            case "precompact":
            case "postcompact":
                return TurnState.Working;
            case "permissionrequest":
                return TurnState.Waiting;
            case "notification":
                return (notificationType ?? string.Empty).ToLowerInvariant() switch
                {
                    "permission_prompt" or "elicitation_dialog" => TurnState.Waiting,
                    "idle_prompt" => TurnState.Idle,
                    _ => null,
                };
            case "stop":
            case "stopfailure":
            case "interrupt":
            case "agent-turn-complete":
                return TurnState.Idle;
            default:
                return null;
        }
    }

    private static bool IsEvent(string evt, string name) => string.Equals(evt, name, StringComparison.OrdinalIgnoreCase);

    private static bool TryParseCreation(string key, out long creation)
    {
        creation = 0;
        int i = key.IndexOf(':');
        return i > 0 && !key.StartsWith("hook:") && long.TryParse(key.AsSpan(i + 1), out creation);
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}

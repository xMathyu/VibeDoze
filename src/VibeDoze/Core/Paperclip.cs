using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VibeDoze.Core;

public enum PaperclipStatus
{
    Starting,
    /// <summary>Nothing answers on its port.</summary>
    NotRunning,
    /// <summary>It asks for a user: VibeDoze has no key yet, or Paperclip no longer takes it.</summary>
    NeedsLogin,
    /// <summary>The approval page is open in the browser.</summary>
    WaitingApproval,
    Connected,
    Error,
}

/// <summary>A Paperclip run in progress: one agent working on one task.</summary>
/// <param name="Sign">Changes whenever the run gives a sign of life; null if Paperclip doesn't tell.</param>
internal sealed record PaperclipRun(string Id, string AgentId, string Agent, string Company, string? Sign);

/// <summary>
/// Asks Paperclip (paperclipai, the server that runs a team of agents) which of its agents are working. They can't be
/// seen from Windows when it runs in WSL or Docker, and their processes prove nothing: Paperclip keeps an agent's
/// Claude Code open after its turn. Loopback only: a Paperclip on another machine doesn't need this laptop awake.
/// Everything runs in one loop, so nothing here is shared but what the UI reads.
/// </summary>
internal sealed class PaperclipMonitor : IDisposable
{
    public const int DefaultPort = 3100;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ApprovalInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CompaniesInterval = TimeSpan.FromMinutes(1);
    /// <summary>How long the last answer holds while Paperclip doesn't reply (busy, restarting).</summary>
    private static readonly TimeSpan AnswerLife = TimeSpan.FromMinutes(1);
    /// <summary>Its keys last 30 days: renewed with this much left, the laptop can stay off for weeks and still get in.</summary>
    private static readonly TimeSpan RenewBefore = TimeSpan.FromDays(20);
    private static readonly TimeSpan RenewRetry = TimeSpan.FromHours(1);

    private readonly Func<string, Task> _saveKey;
    private readonly Action<string> _openUrl;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0);

    // ── the loop's own state ──
    private PaperclipKey? _key;
    private Login? _login;
    private bool _identified;
    /// <summary>It runs without sign-in (local_trusted): there's no access to ask for.</summary>
    private bool _noSignIn;
    private List<(string Id, string Name)> _companies = new();
    private DateTime _companiesUtc = DateTime.MinValue;
    private DateTime _renewAfterUtc = DateTime.MinValue;

    // ── shared with the UI thread ──
    private volatile PaperclipStatus _status = PaperclipStatus.Starting;
    private volatile IReadOnlyList<PaperclipRun> _runs = Array.Empty<PaperclipRun>();
    private long _answeredTicks;
    private volatile string? _error;
    private volatile bool _hasKey, _keyRejected;
    private volatile Command _command;

    private enum Command { None, Connect, Cancel, Disconnect }

    /// <param name="storedKey">What <paramref name="saveKey"/> got last (empty: never connected).</param>
    /// <param name="saveKey">Keeps the encrypted key (empty: forget it). Completes once it's on disk.</param>
    /// <param name="openUrl">Opens the approval page (the default browser if null).</param>
    public PaperclipMonitor(int port, string storedKey, Func<string, Task> saveKey, Action<string>? openUrl = null)
    {
        Port = port;
        _saveKey = saveKey;
        _openUrl = openUrl ?? (url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose());
        _key = PaperclipKey.Unprotect(storedKey);
        _hasKey = _key is not null;
        // No proxy and no redirects: the key never leaves this laptop.
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = 16 * 1024 * 1024,
        };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VibeDoze", null));
        _ = Task.Run(Loop);
    }

    public int Port { get; }
    public PaperclipStatus Status => _status;
    public string? Error => _error;
    /// <summary>VibeDoze has a key of its own (a Paperclip without sign-in needs none).</summary>
    public bool HasKey => _hasKey;
    /// <summary>It had a key, but Paperclip no longer takes it (expired or revoked).</summary>
    public bool KeyRejected => _keyRejected;

    /// <summary>What's running, by the last answer; nothing if that one is too old.</summary>
    public IReadOnlyList<PaperclipRun> Runs(DateTime now) =>
        now.Ticks - Interlocked.Read(ref _answeredTicks) <= AnswerLife.Ticks ? _runs : Array.Empty<PaperclipRun>();

    /// <summary>Opens Paperclip in the browser to approve VibeDoze's access.</summary>
    public void Connect() => Send(Command.Connect);
    public void CancelConnect() => Send(Command.Cancel);
    /// <summary>Revokes the key in Paperclip and forgets it.</summary>
    public void Disconnect() => Send(Command.Disconnect);

    private void Send(Command command)
    {
        _command = command;
        _wake.Release();
    }

    // ───────────── Loop ─────────────

    private async Task Loop()
    {
        var ct = _cts.Token;
        try
        {
            while (true)
            {
                TimeSpan wait;
                try
                {
                    wait = await Step(ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    wait = Failed(ex);
                }
                await _wake.WaitAsync(wait, ct).ConfigureAwait(false);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // disposed
        }
    }

    private async Task<TimeSpan> Step(CancellationToken ct)
    {
        var command = _command;
        _command = Command.None;
        switch (command)
        {
            case Command.Connect:
                return await StartLogin(ct).ConfigureAwait(false);
            case Command.Cancel when _login is not null:
                _login = null;
                break;
            case Command.Disconnect:
                await ForgetKey(ct).ConfigureAwait(false);
                break;
        }
        if (_login is { } login && !await CheckLogin(login, ct).ConfigureAwait(false)) return ApprovalInterval;
        return await Poll(ct).ConfigureAwait(false);
    }

    private TimeSpan Failed(Exception ex)
    {
        _identified = false; // something else may take the port meanwhile: check again before sending the key
        bool down = ex is HttpRequestException { StatusCode: null };
        string? error = down ? null
            : ex is OperationCanceledException ? Loc.T("no responde", "not responding")
            : ex.Message;
        var status = down ? PaperclipStatus.NotRunning : PaperclipStatus.Error;
        if (status != _status || error != _error)
            Log.Info($"Paperclip: {(down ? $"no está abierto en 127.0.0.1:{Port}" : error)}");
        _error = error;
        _status = status;
        return RetryInterval;
    }

    // ───────────── What's running ─────────────

    private async Task<TimeSpan> Poll(CancellationToken ct)
    {
        if (!_identified)
        {
            var health = await Request(HttpMethod.Get, "/api/health", null, null, ct).ConfigureAwait(false);
            if (health.Status == HttpStatusCode.OK && Text(health.Json, "status") is null || health.Status == HttpStatusCode.NotFound)
                throw new InvalidOperationException(Loc.T($"lo que responde en el puerto {Port} no es Paperclip", $"what answers on port {Port} isn't Paperclip"));
            Check(health);
            _noSignIn = Text(health.Json, "deploymentMode") == "local_trusted";
            _identified = true;
        }

        var now = DateTime.UtcNow;
        if (now - _companiesUtc > CompaniesInterval || _status != PaperclipStatus.Connected)
        {
            var answer = await Request(HttpMethod.Get, "/api/companies?scope=accessible", null, _key?.Token, ct).ConfigureAwait(false);
            // Without sign-in it only trusts processes it can see: from WSL or Docker, nothing on Windows (nor the browser).
            if (Denied(answer) && _noSignIn)
                throw new InvalidOperationException(Loc.T("sin inicio de sesión no acepta a Windows; usa su modo authenticated",
                    "without sign-in it refuses Windows; use its authenticated mode"));
            if (Denied(answer)) return NeedLogin();
            Check(answer);
            _companies = Items(answer.Json)
                .Where(c => Text(c, "id") is not null && Text(c, "status") != "archived")
                .Select(c => (Text(c, "id")!, Text(c, "name") ?? "Paperclip"))
                .ToList();
            _companiesUtc = now;
        }

        var runs = new List<PaperclipRun>();
        foreach (var (id, name) in _companies)
        {
            var answer = await Request(HttpMethod.Get, $"/api/companies/{Uri.EscapeDataString(id)}/live-runs", null, _key?.Token, ct).ConfigureAwait(false);
            if (answer.Status == HttpStatusCode.Unauthorized) return NeedLogin();
            if (answer.Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound) continue; // this company isn't ours to see
            Check(answer);
            // A queued run waits for its turn (or for the user to fix something): only a running one is work.
            runs.AddRange(Items(answer.Json).Where(r => Text(r, "status") == "running").Select(r => ToRun(r, name)).OfType<PaperclipRun>());
        }

        _runs = runs;
        Interlocked.Exchange(ref _answeredTicks, DateTime.UtcNow.Ticks);
        if (_status != PaperclipStatus.Connected) Log.Info($"Paperclip: conectado en 127.0.0.1:{Port} ({_companies.Count} empresa(s))");
        _error = null;
        _keyRejected = false;
        _status = PaperclipStatus.Connected;

        if (_key is { ExpiresUtc: { } expires } && expires - now < RenewBefore && now > _renewAfterUtc)
            await RenewKey(ct).ConfigureAwait(false);
        return PollInterval;
    }

    private TimeSpan NeedLogin()
    {
        if (_status != PaperclipStatus.NeedsLogin)
            Log.Info(_key is null ? "Paperclip: falta autorizar a VibeDoze" : "Paperclip: ya no acepta la clave de VibeDoze");
        _runs = Array.Empty<PaperclipRun>();
        _error = null;
        _keyRejected = _key is not null;
        _status = PaperclipStatus.NeedsLogin;
        return RetryInterval;
    }

    private static PaperclipRun? ToRun(JsonElement run, string company)
    {
        if (Text(run, "id") is not { } id || Text(run, "agentId") is not { } agentId) return null;
        // A run of someone else's private task comes without its details: no signs of life to follow.
        bool redacted = run.TryGetProperty("redacted", out var r) && r.ValueKind == JsonValueKind.True;
        string? sign = redacted ? null : string.Join('|', SignFields.Select(f => run.TryGetProperty(f, out var v) ? v.ToString() : string.Empty));
        return new PaperclipRun(id, agentId, Text(run, "agentName") ?? Loc.T("agente", "agent"), company, sign);
    }

    private static readonly string[] SignFields = { "lastOutputAt", "lastOutputSeq", "lastUsefulActionAt", "lastEventAt", "currentStatusUpdatedAt" };

    // ───────────── Access ─────────────

    /// <summary>The sign-in of Paperclip's own CLI: it hands out a key that works once the user approves it in the browser.</summary>
    private async Task<TimeSpan> StartLogin(CancellationToken ct)
    {
        _login = null;
        var answer = await Request(HttpMethod.Post, "/api/cli-auth/challenges",
            new { command = "VibeDoze", clientName = "VibeDoze", requestedAccess = "board" }, null, ct).ConfigureAwait(false);
        Check(answer);
        if (Text(answer.Json, "id") is not { } id || Text(answer.Json, "token") is not { } secret
            || Text(answer.Json, "boardApiToken") is not { } key || Text(answer.Json, "approvalPath") is not { } path
            || !path.StartsWith('/') || path.StartsWith("//"))
            throw new InvalidDataException(Loc.T("respuesta inesperada al pedir acceso", "unexpected answer when asking for access"));

        _login = new Login(id, secret, key, DateTime.UtcNow.AddMinutes(10));
        _error = null;
        _status = PaperclipStatus.WaitingApproval;
        Log.Info("Paperclip: esperando tu aprobación en el navegador");
        _openUrl($"http://127.0.0.1:{Port}{path}");
        return ApprovalInterval;
    }

    /// <returns>True once it's settled (approved, rejected or too late); false while the user decides.</returns>
    private async Task<bool> CheckLogin(Login login, CancellationToken ct)
    {
        var answer = await Request(HttpMethod.Get, $"/api/cli-auth/challenges/{Uri.EscapeDataString(login.Id)}?token={Uri.EscapeDataString(login.Secret)}",
            null, null, ct).ConfigureAwait(false);
        string? state = answer.Status == HttpStatusCode.OK ? Text(answer.Json, "status") : null;
        if (state == "approved")
        {
            _login = null;
            await KeepKey(new PaperclipKey(login.Key, DateTime.UtcNow.AddDays(30))).ConfigureAwait(false);
            Log.Info("Paperclip: acceso aprobado");
            await RenewKey(ct).ConfigureAwait(false); // for one that can do less
            return true;
        }
        if (state is not ("cancelled" or "expired") && DateTime.UtcNow < login.ExpiresUtc) return false;
        _login = null;
        Log.Info("Paperclip: el acceso no se aprobó");
        return true;
    }

    /// <summary>
    /// Trades the key for a new one and revokes the old. The new one never carries the user's instance-admin rights;
    /// Paperclip has no read-only keys. If it can't, the current key stays.
    /// </summary>
    private async Task RenewKey(CancellationToken ct)
    {
        if (_key is not { } old) return;
        try
        {
            var answer = await Request(HttpMethod.Post, "/api/board-api-keys",
                new { name = "VibeDoze", scopes = new { actions = new[] { "*" } } }, old.Token, ct).ConfigureAwait(false);
            Check(answer);
            if (Text(answer.Json, "token") is not { } token) throw new InvalidDataException("sin token");
            DateTime? expires = DateTime.TryParse(Text(answer.Json, "expiresAt"), null,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var e) ? e : null;
            await KeepKey(new PaperclipKey(token, expires)).ConfigureAwait(false);
            Log.Info("Paperclip: clave renovada");
            await Request(HttpMethod.Post, "/api/cli-auth/revoke-current", new { }, old.Token, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _renewAfterUtc = DateTime.UtcNow + RenewRetry;
            Log.Warn($"Paperclip: no se pudo renovar la clave ({ex.Message})");
        }
    }

    private async Task KeepKey(PaperclipKey key)
    {
        await _saveKey(key.Protect()).ConfigureAwait(false);
        _key = key;
        _hasKey = true;
        _keyRejected = false;
    }

    private async Task ForgetKey(CancellationToken ct)
    {
        _login = null;
        if (_key is not { } key) return;
        _key = null;
        _hasKey = false;
        _keyRejected = false;
        _runs = Array.Empty<PaperclipRun>();
        _companiesUtc = DateTime.MinValue;
        await _saveKey(string.Empty).ConfigureAwait(false);
        Log.Info("Paperclip: desconectado");
        try
        {
            await Request(HttpMethod.Post, "/api/cli-auth/revoke-current", new { }, key.Token, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Warn($"Paperclip: no se pudo revocar la clave, caducará sola ({ex.Message})");
        }
    }

    // ───────────── HTTP ─────────────

    private readonly record struct Answer(HttpStatusCode Status, JsonElement Json);

    private async Task<Answer> Request(HttpMethod method, string path, object? body, string? key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (key is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        JsonElement json = default;
        if (response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            try
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
                json = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                // not what we asked for: the caller sees no fields
            }
        }
        return new Answer(response.StatusCode, json);
    }

    private static bool Denied(Answer a) => a.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    private static void Check(Answer a)
    {
        if ((int)a.Status is < 200 or > 299)
            throw new InvalidOperationException(Loc.T($"respondió con el error {(int)a.Status}", $"answered with error {(int)a.Status}"));
    }

    private static IEnumerable<JsonElement> Items(JsonElement json) =>
        json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object) : [];

    private static string? Text(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public void Dispose()
    {
        _cts.Cancel(); // neither it nor the semaphore is disposed: the loop may still be reading them
        _http.Dispose();
    }

    private sealed record Login(string Id, string Secret, string Key, DateTime ExpiresUtc);
}

/// <summary>VibeDoze's key for Paperclip. In settings.json it's encrypted for this Windows user (DPAPI).</summary>
internal sealed record PaperclipKey(string Token, DateTime? ExpiresUtc)
{
    public string Protect() =>
        Convert.ToBase64String(ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), null, DataProtectionScope.CurrentUser));

    /// <returns>Null if there's none, or it was encrypted by another user or on another laptop.</returns>
    public static PaperclipKey? Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try
        {
            var key = JsonSerializer.Deserialize<PaperclipKey>(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser));
            return string.IsNullOrEmpty(key?.Token) ? null : key;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException)
        {
            Log.Warn($"Paperclip: no se pudo leer la clave guardada ({ex.Message})");
            return null;
        }
    }
}

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JackBean.Services.GitHub;
using JackBean.Services.Sync;

namespace JackBean.Services.Google;

/// <summary>Google Cloud 에 등록한 이 앱(종류: 데스크톱 앱). 값은 빌드할 때 들어온다(Directory.Build.targets).</summary>
public sealed record GoogleClient(string Id, string Secret)
{
    public bool Configured => Id.Length > 0 && Secret.Length > 0;
}

/// <summary>
/// Google 로그인. 기본 브라우저에서 승인하면 `http://127.0.0.1:임의 포트` 로 돌려받는다(PKCE + state 확인).
/// 갱신 토큰만 OS 보안 저장소에 두고, 한 시간짜리 액세스 토큰은 메모리에만 둔다. 어느 쪽도 오류 글에 싣지 않는다.
/// 권한은 `drive.file` 하나 — 이 앱이 만든 파일만 본다. 넓히면 Google 심사 대상이 된다.
/// </summary>
public sealed class GoogleAuth : IDisposable
{
    public const string Scope = "https://www.googleapis.com/auth/drive.file";
    private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly GoogleClient _client;
    private readonly ITokenStore _tokens;
    private readonly HttpClient _http;
    private string? _refresh;
    private string? _access;
    private DateTime _expires;

    /// <param name="handler">시험에서 가짜 서버를 끼워 넣는다.</param>
    public GoogleAuth(GoogleClient client, ITokenStore tokens, HttpMessageHandler? handler = null)
    {
        _client = client;
        _tokens = tokens;
        _http = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _refresh = tokens.Read();
    }

    public bool SignedIn => _refresh != null;

    public void Dispose() => _http.Dispose();

    /// <summary>브라우저를 열어 승인을 받는다. 취소하면 <see cref="OperationCanceledException"/>, 실패하면 <see cref="RemoteException"/>.</summary>
    /// <param name="donePage">승인한 뒤 브라우저에 보일 글.</param>
    public async Task SignInAsync(Action<string> openBrowser, string donePage, CancellationToken ct = default)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            var redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
            var verifier = Random(48);
            var state = Random(24);
            var reply = new TaskCompletionSource<Dictionary<string, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = AcceptAsync(listener, state, donePage, reply, stop.Token);
            openBrowser(AuthEndpoint + "?" + Query(new()
            {
                ["client_id"] = _client.Id, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Scope, ["state"] = state,
                ["code_challenge"] = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256",
                // 이미 승인한 계정도 이 PC 의 갱신 토큰을 받아야 한다.
                ["access_type"] = "offline", ["prompt"] = "consent select_account",
            }));

            Dictionary<string, string> answer;
            try { answer = await reply.Task.WaitAsync(TimeSpan.FromMinutes(10), ct); }
            catch (TimeoutException) { throw new RemoteException("승인을 기다리다 시간이 지났습니다. 다시 시도하세요"); }
            if (answer.TryGetValue("error", out var error))
                throw new RemoteException(error == "access_denied" ? "승인이 거절되었습니다" : $"Google: {error}");

            var j = await TokenAsync(new() { ["grant_type"] = "authorization_code", ["code"] = answer["code"], ["redirect_uri"] = redirect, ["code_verifier"] = verifier }, ct);
            // 동의 화면에서 Drive 권한만 끌 수 있다.
            if ((string?)j["scope"] is { } granted && !granted.Split(' ').Contains(Scope)) throw new RemoteException("Google Drive 권한이 허용되지 않았습니다. 다시 로그인하면서 허용해 주세요");
            var refresh = (string?)j["refresh_token"];
            if (string.IsNullOrEmpty(refresh)) throw new RemoteException("Google 이 로그인 정보를 주지 않았습니다. 다시 시도하세요");
            _tokens.Write(refresh);
            _refresh = refresh;
            Accept(j);
        }
        finally
        {
            stop.Cancel();
            listener.Stop();
        }
    }

    /// <summary>쓸 수 있는 액세스 토큰. 만료가 가까우면 갱신한다.</summary>
    public async Task<string> AccessTokenAsync(CancellationToken ct = default)
    {
        if (_access != null && DateTime.UtcNow < _expires) return _access;
        if (_refresh == null) throw new RemoteException("Google 에 로그인하지 않았습니다", 401);
        Accept(await TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = _refresh }, ct));
        return _access!;
    }

    /// <summary>서버가 거절한 액세스 토큰을 버린다 — 다음에 새로 받는다.</summary>
    public void InvalidateAccess() => _access = null;

    /// <summary>이 PC 에서만 로그아웃한다. Google 의 토큰 취소(revoke)는 다른 PC 의 로그인까지 풀어서 부르지 않는다.</summary>
    public void SignOut()
    {
        _tokens.Delete();
        _refresh = _access = null;
    }

    private void Accept(JsonObject j)
    {
        _access = (string)j["access_token"]!;
        _expires = DateTime.UtcNow.AddSeconds(Math.Max(0, ((int?)j["expires_in"] ?? 3600) - 300));   // 동기화 도중에 만료되지 않게 여유를 둔다
    }

    private async Task<JsonObject> TokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        form["client_id"] = _client.Id;
        form["client_secret"] = _client.Secret;
        HttpResponseMessage res;
        try { res = await _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct); }
        catch (HttpRequestException e) { throw new RemoteException($"네트워크에 연결하지 못했습니다: {e.Message}", offline: true); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new RemoteException("Google 의 응답이 늦어 중단했습니다", offline: true); }
        using (res)
        {
            JsonObject? j = null;
            try { j = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct)) as JsonObject; } catch (JsonException) { }
            if (res.IsSuccessStatusCode && j?["access_token"] != null) return j;
            var code = j?["error"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
            // invalid_grant = 갱신 토큰이 만료·취소됐다, unauthorized_client = 다른 클라이언트로 받은 토큰이다.
            var signInAgain = code is "invalid_grant" or "unauthorized_client";
            throw new RemoteException($"Google 로그인에 실패했습니다 ({(int)res.StatusCode}{(code == null ? "" : ": " + code)})", signInAgain ? 401 : (int)res.StatusCode is 401 ? 400 : (int)res.StatusCode);
        }
    }

    // --- 브라우저가 돌아오는 자리 ---

    private static async Task AcceptAsync(TcpListener listener, string state, string donePage, TaskCompletionSource<Dictionary<string, string>> reply, CancellationToken ct)
    {
        try
        {
            // 브라우저는 요청 없는 연결을 미리 열어 두기도 한다 — 연결마다 따로 처리해서 막히지 않게 한다.
            while (!ct.IsCancellationRequested) _ = HandleAsync(await listener.AcceptTcpClientAsync(ct), state, donePage, reply, ct);
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { /* 끝났다 */ }
    }

    private static async Task HandleAsync(TcpClient client, string state, string donePage, TaskCompletionSource<Dictionary<string, string>> reply, CancellationToken ct)
    {
        using (client)
        {
            Dictionary<string, string>? answer = null;
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                var parts = (await reader.ReadLineAsync(ct) ?? "").Split(' ');   // "GET /?code=…&state=… HTTP/1.1"
                while (!string.IsNullOrEmpty(await reader.ReadLineAsync(ct))) { }
                var query = parts.Length > 1 && parts[0] == "GET" ? ParseQuery(parts[1]) : [];
                // favicon 요청이나, state 가 맞지 않는(다른 프로그램이 보낸) 요청은 무시한다.
                var ours = query.GetValueOrDefault("state") == state && (query.ContainsKey("code") || query.ContainsKey("error"));
                if (ours) answer = query;
                var body = ours
                    ? $"<!doctype html><meta charset=\"utf-8\"><title>Jack’s Bean</title><body style=\"font:16px system-ui;padding:3em;text-align:center\">{WebUtility.HtmlEncode(donePage)}</body>"
                    : "";
                var bytes = Encoding.UTF8.GetBytes(body);
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(ours ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"), ct);
                await stream.WriteAsync(bytes, ct);
                await stream.FlushAsync(ct);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ObjectDisposedException) { /* 브라우저가 먼저 끊어도 받은 코드는 쓴다 */ }
            if (answer != null) reply.TrySetResult(answer);
        }
    }

    private static Dictionary<string, string> ParseQuery(string target)
    {
        var result = new Dictionary<string, string>();
        var at = target.IndexOf('?');
        if (at < 0) return result;
        foreach (var pair in target[(at + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq > 0) result[WebUtility.UrlDecode(pair[..eq])] = WebUtility.UrlDecode(pair[(eq + 1)..]);
        }
        return result;
    }

    internal static string Query(Dictionary<string, string> values) =>
        string.Join('&', values.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

    private static string Random(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));
    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

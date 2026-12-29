using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JackBean.Services.Sync;

namespace JackBean.Services.GitHub;

/// <summary>GitHub 와의 통신이 실패했다.</summary>
public class GitHubException(string message, int? statusCode = null, bool offline = false) : RemoteException(message, statusCode, offline);

/// <summary>파일을 올리려는 사이에 다른 곳에서 먼저 바꿨다(sha 가 어긋남) — 다시 받아서 합쳐야 한다.</summary>
public sealed class GitHubConflictException(string message) : GitHubException(message, 409);

public sealed record GitHubUser(string Login, long Id, string? Name);

/// <summary>저장소의 파일 하나: 글과, 올릴 때 "내가 본 것이 이것"이라고 알리는 sha.</summary>
public sealed record RemoteFile(string Text, string Sha);

/// <summary>
/// Google Drive 로 옮길 때 필요한 GitHub REST 호출만: 사용자, 파일 읽기·쓰기(Contents API).
/// 파일을 쓸 때는 읽은 sha 를 함께 보내서, 그 사이 다른 곳에서 바꿨으면 <see cref="GitHubConflictException"/> 으로 알려 준다(낙관적 잠금).
/// </summary>
public sealed class GitHubApi : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly string _baseUrl;

    /// <param name="handler">시험에서 가짜 서버를 끼워 넣는다.</param>
    public GitHubApi(string token, HttpMessageHandler? handler = null, string baseUrl = "https://api.github.com")
    {
        _http = handler == null ? new HttpClient { Timeout = Timeout } : new HttpClient(handler, disposeHandler: false) { Timeout = Timeout };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("JacksBean");
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public void Dispose() => _http.Dispose();

    public async Task<GitHubUser> UserAsync(CancellationToken ct = default)
    {
        var j = (await SendAsync(HttpMethod.Get, "/user", null, ct)).Body as JsonObject ?? throw new GitHubException("GitHub 응답을 읽지 못했습니다");
        return new GitHubUser((string)j["login"]!, (long)j["id"]!, (string?)j["name"]);
    }

    /// <summary>저장소 루트의 파일 하나. 없으면 null.</summary>
    public async Task<RemoteFile?> GetFileAsync(string fullName, string path, CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Get, $"/repos/{fullName}/contents/{Uri.EscapeDataString(path)}", null, ct, allowNotFound: true);
        if (response.Body is not JsonObject j) return null;
        var content = (string?)j["content"] ?? "";
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(content.Replace("\n", "").Replace("\r", "")));
        return new RemoteFile(text, (string)j["sha"]!);
    }

    /// <summary>
    /// 파일을 올린다. <paramref name="sha"/> = 읽을 때 받은 sha(새 파일이면 null). 그 사이 다른 곳에서 바꿨으면 <see cref="GitHubConflictException"/>.
    /// 올린 뒤의 sha 를 돌려준다.
    /// </summary>
    public async Task<string> PutFileAsync(string fullName, string path, string text, string? sha, string message, CancellationToken ct = default)
    {
        var body = new JsonObject { ["message"] = message, ["content"] = Convert.ToBase64String(new UTF8Encoding(false).GetBytes(text)) };
        if (sha != null) body["sha"] = sha;
        var j = (await SendAsync(HttpMethod.Put, $"/repos/{fullName}/contents/{Uri.EscapeDataString(path)}", body, ct, conflictStatuses: [409, 422])).Body as JsonObject;
        return (string?)j?["content"]?["sha"] ?? throw new GitHubException("GitHub 응답에 sha 가 없습니다");
    }

    private sealed record Response(JsonNode? Body);

    private async Task<Response> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken ct, bool allowNotFound = false, int[]? conflictStatuses = null)
    {
        using var request = new HttpRequestMessage(method, _baseUrl + path);
        if (body != null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        HttpResponseMessage res;
        try { res = await _http.SendAsync(request, ct); }
        catch (HttpRequestException e) { throw new GitHubException($"네트워크에 연결하지 못했습니다: {e.Message}", offline: true); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new GitHubException("GitHub 의 응답이 늦어 중단했습니다", offline: true); }

        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            JsonNode? json = null;
            if (text.Length > 0) { try { json = JsonNode.Parse(text); } catch (JsonException) { /* 본문이 JSON 이 아니면 메시지는 상태 코드로 */ } }
            if ((int)res.StatusCode is >= 200 and < 300) return new Response(json);
            if (allowNotFound && res.StatusCode == HttpStatusCode.NotFound) return new Response(null);

            var message = $"GitHub {(int)res.StatusCode}";
            if (json is JsonObject o && (string?)o["message"] is { } m) message += $": {m}";
            if (conflictStatuses?.Contains((int)res.StatusCode) == true) throw new GitHubConflictException(message);
            throw new GitHubException(message, (int)res.StatusCode);
        }
    }
}

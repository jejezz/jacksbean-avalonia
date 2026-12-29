using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using JackBean.Domain.Policy;
using JackBean.Domain.Settings;
using JackBean.Services.GitHub;
using JackBean.Services.Sync;

namespace JackBean.Services.Tests;

/// <summary>GitHub 의 일부를 흉내 내는 가짜 서버(메모리). 사용자·저장소·토픽·Contents API(sha 로 낙관적 잠금)와 Device Flow.</summary>
internal sealed class FakeGitHub : HttpMessageHandler
{
    public const string ValidToken = "tok-valid";

    public sealed record Repo(string FullName, bool IsPrivate, List<string> Topics);

    public Dictionary<string, (string Text, string Sha)> Files { get; } = [];   // "소유자/이름:경로" → 내용
    public List<Repo> Repos { get; } = [];
    public List<string> Requests { get; } = [];
    public Func<HttpRequestMessage, string, HttpResponseMessage?>? Override { get; set; }
    public Action<string>? BeforePut { get; set; }   // 올리기 직전에(그 사이 다른 PC 가 먼저 올린 상황을 만들려고)
    public bool Offline { get; set; }
    private int _sha;

    // Device Flow
    public Queue<JsonObject> TokenResponses { get; } = new();

    public string NextSha() => $"sha{++_sha:x4}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Offline) throw new HttpRequestException("offline");
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
        var path = request.RequestUri!.AbsolutePath;
        var method = request.Method.Method;
        Requests.Add($"{method} {path}");
        if (Override?.Invoke(request, body) is { } custom) return custom;

        // Device Flow(github.com)
        if (path == "/login/device/code") return Json(new JsonObject { ["device_code"] = "dc", ["user_code"] = "ABCD-1234", ["verification_uri"] = "https://github.com/login/device", ["interval"] = 1, ["expires_in"] = 900 });
        if (path == "/login/oauth/access_token") return Json(TokenResponses.Count > 0 ? TokenResponses.Dequeue() : new JsonObject { ["error"] = "authorization_pending" });

        // 인증
        var auth = request.Headers.Authorization?.Parameter;
        if (auth != ValidToken) return Json(new JsonObject { ["message"] = "Bad credentials" }, HttpStatusCode.Unauthorized);

        if (path == "/user" && method == "GET") return Json(new JsonObject { ["login"] = "octo", ["id"] = 42, ["name"] = "Octo Cat" });
        if (path == "/user/repos" && method == "GET")
        {
            var page = int.Parse(System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["page"] ?? "1");
            return Json(new JsonArray(Repos.Skip((page - 1) * 100).Take(100).Select(RepoJson).ToArray()));
        }
        if (path == "/user/repos" && method == "POST")
        {
            var name = (string)JsonNode.Parse(body)!["name"]!;
            if (Repos.Any(r => r.FullName == $"octo/{name}")) return Json(new JsonObject { ["message"] = "Repository creation failed.", ["errors"] = new JsonArray(new JsonObject { ["message"] = "name already exists on this account" }) }, HttpStatusCode.UnprocessableEntity);
            var repo = new Repo($"octo/{name}", (bool)JsonNode.Parse(body)!["private"]!, []);
            Repos.Add(repo);
            return Json(RepoJson(repo), HttpStatusCode.Created);
        }

        var parts = path.Trim('/').Split('/');   // repos/{o}/{r}/...
        if (parts.Length >= 4 && parts[0] == "repos")
        {
            var full = $"{parts[1]}/{parts[2]}";
            var repo = Repos.FirstOrDefault(r => r.FullName == full);
            if (repo == null) return Json(new JsonObject { ["message"] = "Not Found" }, HttpStatusCode.NotFound);
            if (parts[3] == "topics")
            {
                if (method == "GET") return Json(new JsonObject { ["names"] = new JsonArray(repo.Topics.Select(t => (JsonNode?)t).ToArray()) });
                repo.Topics.Clear();
                repo.Topics.AddRange(((JsonArray)JsonNode.Parse(body)!["names"]!).Select(n => (string)n!));
                return Json(new JsonObject { ["names"] = new JsonArray(repo.Topics.Select(t => (JsonNode?)t).ToArray()) });
            }
            if (parts[3] == "contents" && parts.Length >= 5)
            {
                var key = $"{full}:{Uri.UnescapeDataString(parts[4])}";
                if (method == "GET")
                    return Files.TryGetValue(key, out var f)
                        ? Json(new JsonObject { ["sha"] = f.Sha, ["encoding"] = "base64", ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(f.Text)).Replace("=", "=\n") })
                        : Json(new JsonObject { ["message"] = "Not Found" }, HttpStatusCode.NotFound);
                if (method == "PUT")
                {
                    BeforePut?.Invoke(key);
                    var j = JsonNode.Parse(body)!;
                    var sentSha = (string?)j["sha"];
                    var exists = Files.TryGetValue(key, out var current);
                    if (exists && sentSha == null) return Json(new JsonObject { ["message"] = "Invalid request. \"sha\" wasn't supplied." }, HttpStatusCode.UnprocessableEntity);
                    if (exists && sentSha != current.Sha) return Json(new JsonObject { ["message"] = $"{parts[4]} does not match {sentSha}" }, HttpStatusCode.Conflict);
                    var sha = NextSha();
                    Files[key] = (Encoding.UTF8.GetString(Convert.FromBase64String((string)j["content"]!)), sha);
                    return Json(new JsonObject { ["content"] = new JsonObject { ["sha"] = sha } }, exists ? HttpStatusCode.OK : HttpStatusCode.Created);
                }
            }
        }
        return Json(new JsonObject { ["message"] = "Not Found" }, HttpStatusCode.NotFound);
    }

    private static JsonObject RepoJson(Repo r) => new()
    {
        ["full_name"] = r.FullName, ["private"] = r.IsPrivate, ["description"] = null,
        ["topics"] = new JsonArray(r.Topics.Select(t => (JsonNode?)t).ToArray()),
    };

    public static HttpResponseMessage Json(JsonNode body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}

public class GitHubApiTests
{
    [Fact]
    public async Task UserIsRead()
    {
        var gh = new FakeGitHub();
        using var api = new GitHubApi(FakeGitHub.ValidToken, gh);
        var user = await api.UserAsync();
        Assert.Equal("octo", user.Login);
        Assert.Equal(42, user.Id);
    }

    [Fact]
    public async Task FileRoundTripWithUnicodeAndOptimisticLocking()
    {
        var gh = new FakeGitHub();
        gh.Repos.Add(new FakeGitHub.Repo("octo/p", true, []));
        using var api = new GitHubApi(FakeGitHub.ValidToken, gh);
        Assert.Null(await api.GetFileAsync("octo/p", "policy.windows.json"));

        var sha1 = await api.PutFileAsync("octo/p", "policy.windows.json", "{ \"앱\": \"한글 ✓\" }", null, "first");
        var read = await api.GetFileAsync("octo/p", "policy.windows.json");
        Assert.Equal("{ \"앱\": \"한글 ✓\" }", read!.Text);
        Assert.Equal(sha1, read.Sha);

        var sha2 = await api.PutFileAsync("octo/p", "policy.windows.json", "{}", sha1, "second");
        Assert.NotEqual(sha1, sha2);
        await Assert.ThrowsAsync<GitHubConflictException>(() => api.PutFileAsync("octo/p", "policy.windows.json", "{ }", sha1, "stale"));     // 옛 sha
        await Assert.ThrowsAsync<GitHubConflictException>(() => api.PutFileAsync("octo/p", "policy.windows.json", "{ }", null, "no sha"));   // sha 없이 덮어쓰기
    }

    [Fact]
    public async Task BadTokenIsUnauthorizedAndNetworkFailureIsOffline()
    {
        var gh = new FakeGitHub();
        using var bad = new GitHubApi("nope", gh);
        var unauthorized = await Assert.ThrowsAsync<GitHubException>(() => bad.UserAsync());
        Assert.True(unauthorized.Unauthorized);

        gh.Offline = true;
        using var api = new GitHubApi(FakeGitHub.ValidToken, gh);
        var offline = await Assert.ThrowsAsync<GitHubException>(() => api.UserAsync());
        Assert.True(offline.Offline);
    }
}

public class DeviceFlowTests
{
    private static JsonObject Pending => new() { ["error"] = "authorization_pending" };

    [Fact]
    public async Task ShowsTheCodeThenWaitsForApproval()
    {
        var gh = new FakeGitHub();
        var waits = new List<TimeSpan>();
        using var flow = new DeviceFlow("client", gh, delay: (t, _) => { waits.Add(t); return Task.CompletedTask; });
        var code = await flow.StartAsync();
        Assert.Equal("ABCD-1234", code.UserCode);
        Assert.Equal("https://github.com/login/device", code.VerificationUri);

        gh.TokenResponses.Enqueue(Pending);
        gh.TokenResponses.Enqueue(new JsonObject { ["error"] = "slow_down", ["interval"] = 10 });   // 더 천천히 물어보라고 한다
        gh.TokenResponses.Enqueue(new JsonObject { ["access_token"] = "gho_abc" });
        Assert.Equal("gho_abc", await flow.AwaitTokenAsync(code));
        Assert.Equal([1, 1, 10], waits.Select(w => (int)w.TotalSeconds));   // slow_down 뒤에는 간격이 늘어난다
    }

    [Theory]
    [InlineData("expired_token", "만료")]
    [InlineData("access_denied", "거절")]
    public async Task ExpiredOrDeniedStopsWithAReason(string error, string expected)
    {
        var gh = new FakeGitHub();
        using var flow = new DeviceFlow("client", gh, delay: (_, _) => Task.CompletedTask);
        var code = await flow.StartAsync();
        gh.TokenResponses.Enqueue(new JsonObject { ["error"] = error });
        var e = await Assert.ThrowsAsync<DeviceFlowException>(() => flow.AwaitTokenAsync(code));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public async Task CancellingStopsWaiting()
    {
        var gh = new FakeGitHub();
        using var cts = new CancellationTokenSource();
        using var flow = new DeviceFlow("client", gh, delay: (_, ct) => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; });
        var code = await flow.StartAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => flow.AwaitTokenAsync(code, cts.Token));
    }

    [Fact]
    public async Task ClientErrorsFromGitHubAreReported()
    {
        var gh = new FakeGitHub { Override = (r, _) => r.RequestUri!.AbsolutePath == "/login/device/code" ? FakeGitHub.Json(new JsonObject { ["error"] = "device_flow_disabled", ["error_description"] = "Device Flow must be explicitly enabled" }) : null };
        using var flow = new DeviceFlow("client", gh);
        var e = await Assert.ThrowsAsync<DeviceFlowException>(() => flow.StartAsync());
        Assert.Contains("Device Flow", e.Message);
    }
}

public class TokenStoreTests
{
    [Fact]
    public void MemoryStoreRoundTrip()
    {
        var store = new MemoryTokenStore();
        Assert.False(store.IsPersistent);
        Assert.Null(store.Read());
        store.Write("t");
        Assert.Equal("t", store.Read());
        store.Delete();
        Assert.Null(store.Read());
    }

    [Fact]
    public void WindowsCredentialManagerRoundTripWithAnIsolatedName()
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = TokenStores.Create("JacksBeanTest-" + Guid.NewGuid().ToString("N"));   // 진짜 로그인 토큰과 겹치지 않는 이름
        try
        {
            Assert.True(store.IsPersistent);
            Assert.Null(store.Read());
            store.Write("ghp_한글토큰_123");
            Assert.Equal("ghp_한글토큰_123", store.Read());
            store.Write("second");                       // 덮어쓴다
            Assert.Equal("second", store.Read());
            store.Delete();
            Assert.Null(store.Read());
            store.Delete();                              // 이미 없어도 괜찮다
        }
        finally { store.Delete(); }
    }
}

internal sealed class MemorySettingsRepository : ISettingsRepository
{
    public AppSettings Saved { get; private set; } = new();
    public AppSettings Load() => Saved;
    public void Save(AppSettings settings) => Saved = settings;
}

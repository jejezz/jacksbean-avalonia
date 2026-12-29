using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using JackBean.Domain;
using JackBean.Domain.Policy;
using JackBean.Services.GitHub;
using JackBean.Services.Google;
using JackBean.Services.Sync;

namespace JackBean.Services.Tests;

/// <summary>Google 의 토큰 서버와 Drive 를 흉내 낸다. 진짜 서버에는 닿지 않는다.</summary>
internal sealed class FakeGoogle : HttpMessageHandler
{
    public sealed class Item
    {
        public required string Id, Name, Tag;
        public bool Trashed;
        public List<(string Id, string Text)> Revisions = [];
        public string Text => Revisions[^1].Text;
    }

    public readonly List<Item> Items = [];
    public readonly List<string> Requests = [];
    public readonly List<string> TokenForms = [];
    public JsonObject? TokenError;
    public string GrantedScope = GoogleAuth.Scope;
    public bool Offline, Forbidden;
    public Action<Item>? BeforeRead, BeforeUpdate;
    private int _next, _token;
    private string? _access;

    public Item Policy => Items.Single(i => i.Tag == "policy.windows.json" && !i.Trashed);
    public void ExpireAccess() => _access = null;
    public void Write(Item item, string text) => item.Revisions.Add(($"rev{++_next}", text));

    public Item Add(string tag, string text)
    {
        var item = new Item { Id = $"file{++_next}", Name = tag, Tag = tag };
        Write(item, text);
        Items.Add(item);
        return item;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Offline) throw new HttpRequestException("no network");
        var uri = request.RequestUri!;
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
        Requests.Add($"{request.Method} {uri.AbsolutePath}");
        if (uri.Host == "oauth2.googleapis.com")
        {
            TokenForms.Add(body);
            if (TokenError != null) return FakeGitHub.Json(TokenError.DeepClone(), HttpStatusCode.BadRequest);
            _access = $"access{++_token}";
            return FakeGitHub.Json(new JsonObject { ["access_token"] = _access, ["refresh_token"] = "refresh", ["expires_in"] = 3599, ["scope"] = GrantedScope });
        }
        if (_access == null || request.Headers.Authorization?.Parameter != _access) return Error(HttpStatusCode.Unauthorized, "authError");
        if (Forbidden) return Error(HttpStatusCode.Forbidden, "insufficientPermissions");

        var path = uri.AbsolutePath.Replace("/upload", "").Replace("/drive/v3", "");
        if (path == "/about") return FakeGitHub.Json(new JsonObject { ["user"] = new JsonObject { ["emailAddress"] = "me@example.com" } });
        if (path == "/files" && request.Method == HttpMethod.Get)
        {
            var q = System.Web.HttpUtility.ParseQueryString(uri.Query)["q"]!;
            return FakeGitHub.Json(new JsonObject { ["files"] = new JsonArray(Items.Where(i => !i.Trashed && q.Contains($"value='{i.Tag}'")).Select(i => (JsonNode)Json(i)).ToArray()) });
        }
        if (path == "/files" && request.Method == HttpMethod.Post)
        {
            var (meta, text) = Parts(body);
            return FakeGitHub.Json(Json(Add((string)meta["appProperties"]!["jacksbean"]!, text ?? "")));
        }
        var parts = path.Trim('/').Split('/');
        var item = Items.FirstOrDefault(i => i.Id == parts[1]);
        if (item == null) return Error(HttpStatusCode.NotFound, "notFound");
        if (parts.Length == 4) return new HttpResponseMessage { Content = new StringContent(item.Revisions.Single(r => r.Id == parts[3]).Text) };
        if (parts.Length == 3) return FakeGitHub.Json(new JsonObject { ["revisions"] = new JsonArray(item.Revisions.Select((r, n) => (JsonNode)new JsonObject { ["id"] = r.Id, ["modifiedTime"] = $"2026-01-01T00:00:{n:00}Z" }).ToArray()) });
        if (request.Method == HttpMethod.Get) { BeforeRead?.Invoke(item); return FakeGitHub.Json(Json(item)); }
        var (patch, content) = Parts(body);
        if ((bool?)patch["trashed"] == true) item.Trashed = true;
        if (content != null) { BeforeUpdate?.Invoke(item); Write(item, content); }
        return FakeGitHub.Json(Json(item));
    }

    private JsonObject Json(Item i) => new() { ["id"] = i.Id, ["headRevisionId"] = i.Revisions[^1].Id, ["trashed"] = i.Trashed, ["createdTime"] = $"2026-01-01T00:00:{Items.IndexOf(i):00}Z" };

    private static HttpResponseMessage Error(HttpStatusCode status, string reason) =>
        FakeGitHub.Json(new JsonObject { ["error"] = new JsonObject { ["errors"] = new JsonArray(new JsonObject { ["reason"] = reason }) } }, status);

    private static (JsonNode Meta, string? Text) Parts(string body)
    {
        if (!body.StartsWith("--")) return (JsonNode.Parse(body)!, null);
        var bits = body.Split(body[..body.IndexOf("\r\n", StringComparison.Ordinal)]);
        string Content(string part) => part[(part.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..^2];
        return (JsonNode.Parse(Content(bits[1]))!, Content(bits[2]));
    }
}

public sealed class GoogleAuthTests
{
    private static readonly GoogleClient Client = new("client-id", "client-secret");

    /// <summary>브라우저 흉내: 승인 주소를 읽고 돌아오는 주소로 요청한다.</summary>
    private static Action<string> Browser(Func<System.Collections.Specialized.NameValueCollection, IEnumerable<string>> replies, List<HttpStatusCode>? statuses = null) => url => Task.Run(async () =>
    {
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
        using var http = new HttpClient();
        foreach (var reply in replies(q)) { var res = await http.GetAsync(q["redirect_uri"] + reply); statuses?.Add(res.StatusCode); }
    });

    [Fact]
    public async Task SignInUsesPkceIgnoresStrangersAndKeepsOnlyTheRefreshToken()
    {
        var google = new FakeGoogle();
        var tokens = new MemoryTokenStore();
        using var auth = new GoogleAuth(Client, tokens, google);
        System.Collections.Specialized.NameValueCollection? asked = null;
        var statuses = new List<HttpStatusCode>();
        await auth.SignInAsync(Browser(q => { asked = q; return ["/favicon.ico", "/?code=evil&state=wrong", $"/?state={q["state"]}&code=good"]; }, statuses), "done");

        Assert.Equal(GoogleAuth.Scope, asked!["scope"]);
        Assert.StartsWith("http://127.0.0.1:", asked["redirect_uri"]);
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound], statuses.Take(2));
        var form = System.Web.HttpUtility.ParseQueryString(google.TokenForms.Single());
        Assert.Equal("good", form["code"]);
        Assert.Equal("client-secret", form["client_secret"]);
        var challenge = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"]!))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(asked["code_challenge"], challenge);
        Assert.Equal("refresh", tokens.Read());
        Assert.Equal("access1", await auth.AccessTokenAsync());   // 새로 받지 않고 받은 것을 쓴다
    }

    [Fact]
    public async Task DeniedOrMissingPermissionOrCancelDoesNotSignIn()
    {
        var google = new FakeGoogle();
        var tokens = new MemoryTokenStore();
        using var auth = new GoogleAuth(Client, tokens, google);
        await Assert.ThrowsAsync<RemoteException>(() => auth.SignInAsync(Browser(q => [$"/?state={q["state"]}&error=access_denied"]), ""));
        google.GrantedScope = "openid";   // 동의 화면에서 Drive 를 껐다
        await Assert.ThrowsAsync<RemoteException>(() => auth.SignInAsync(Browser(q => [$"/?state={q["state"]}&code=good"]), ""));
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => auth.SignInAsync(_ => cts.Cancel(), "", cts.Token));
        Assert.Null(tokens.Read());
        Assert.False(auth.SignedIn);
    }

    [Fact]
    public async Task ExpiredRefreshTokenAsksToSignInButOtherFailuresDoNot()
    {
        var google = new FakeGoogle { TokenError = new JsonObject { ["error"] = "invalid_grant" } };
        var tokens = new MemoryTokenStore();
        tokens.Write("old");
        using var auth = new GoogleAuth(Client, tokens, google);
        Assert.True((await Assert.ThrowsAsync<RemoteException>(() => auth.AccessTokenAsync())).Unauthorized);
        google.TokenError = new JsonObject { ["error"] = "invalid_client" };   // 빌드에 든 값이 틀렸다 — 다시 로그인해도 소용없다
        Assert.False((await Assert.ThrowsAsync<RemoteException>(() => auth.AccessTokenAsync())).Unauthorized);
        google.Offline = true;
        Assert.True((await Assert.ThrowsAsync<RemoteException>(() => auth.AccessTokenAsync())).Offline);
        Assert.Equal("old", tokens.Read());
    }
}

public sealed class DriveSyncTests : IDisposable
{
    private readonly FakeGoogle _google = new();
    private readonly FakeGitHub _gh = new();
    private readonly List<IDisposable> _dispose = [];
    private const string GitHubPolicy = "octo/policy:policy.windows.json";
    private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public DriveSyncTests() => _gh.Repos.Add(new FakeGitHub.Repo("octo/policy", true, []));
    public void Dispose() { foreach (var d in _dispose) d.Dispose(); }

    private sealed record Pc(PolicyStore Store, DriveSyncService Drive, GitHubMigration Migration, SettingsController Settings, MemoryTokenStore GitHubTokens, string Work)
    {
        public Task Add(string app, DateTime? at = null) => Store.UpsertAppAsync(new AppUpsert(app, app + ".exe", ["{path}"]), at);
        public async Task<bool> Has(string app) => (await Store.LoadAsync()).Apps.ContainsKey(app);
        public async Task<SyncResult> Sync() { var r = await Drive.SyncAsync(); Assert.True(r.Ok, r.Error); return r; }
        public async Task<SyncResult> Move() { var r = await Migration.MoveAsync(); Assert.True(r.Ok, r.Error); return r; }
    }

    private Pc NewPc(bool onGitHub = false, FakeGoogle? google = null)
    {
        var dir = new TempDir();
        var store = new PolicyStore(PolicyOs.Windows, dir.Path);
        var settings = new SettingsController(new MemorySettingsRepository());
        settings.Update(s => s with { SyncAccount = "me@example.com", SyncRepo = onGitHub ? "octo/policy" : null });
        var tokens = new MemoryTokenStore();
        tokens.Write("refresh");
        var github = new MemoryTokenStore();
        if (onGitHub) github.Write(FakeGitHub.ValidToken);
        var work = Path.Combine(dir.Path, "sync");
        var drive = new DriveSyncService(settings, tokens, store, work, new GoogleClient("id", "secret"), "9.9", google ?? _google);
        _dispose.AddRange([drive, settings, dir]);
        return new Pc(store, drive, new GitHubMigration(settings, github, store, work, "9.9", drive, t => new GitHubApi(t, _gh)), settings, github, work);
    }

    // --- 동기화 ---

    [Fact]
    public async Task TwoPcsExchangeEditsAndDeletions()
    {
        var (a, b) = (NewPc(), NewPc());
        await a.Add("viewer");
        Assert.True((await a.Sync()).FirstSync);
        await b.Add("player");
        var second = await b.Sync();
        Assert.True(second is { ChangedLocal: true, ChangedRemote: true });
        await a.Sync();
        Assert.True(await a.Has("player"));
        var again = await a.Sync();
        Assert.False(again.ChangedLocal || again.ChangedRemote);

        Assert.True((await a.Store.RemoveAppAsync("viewer")).Ok);
        await a.Sync();
        await b.Sync();
        Assert.False(await b.Has("viewer"));
        await a.Sync();
        Assert.False(await a.Has("viewer"));
        Assert.Single(_google.Items, i => i.Tag == "folder");
    }

    private void Sneak(FakeGoogle.Item item, string app)
    {
        var other = JsonNode.Parse(item.Text)!.AsObject();
        other["apps"]![app] = new JsonObject { ["command"] = app + ".exe", ["args"] = new JsonArray("{path}") };
        _google.Write(item, PolicyStore.SerializePolicy(other));
    }

    [Theory]
    [InlineData(true)]    // 올리기 전에 알아챈다
    [InlineData(false)]   // 확인과 올리기 사이 — 덮어쓴 뒤에 버전 기록에서 찾는다
    public async Task UploadFromAnotherPcInBetweenIsNotLost(bool beforeCheck)
    {
        var a = NewPc();
        await a.Add("viewer");
        await a.Sync();
        await a.Add("player");
        var done = false;
        void Once(FakeGoogle.Item item) { if (done) return; done = true; Sneak(item, "sneaky"); }
        if (beforeCheck) _google.BeforeRead = Once; else _google.BeforeUpdate = Once;
        await a.Sync();
        Assert.True(done);
        Assert.True(await a.Has("sneaky"));
        Assert.True(await a.Has("player"));
        Assert.Contains("sneaky", _google.Policy.Text);
        Assert.Contains("player", _google.Policy.Text);
        var again = await a.Sync();
        Assert.False(again.ChangedLocal || again.ChangedRemote);
    }

    [Fact]
    public async Task MissingRemoteFileOrAnotherAccountNeverDeletesLocalItems()
    {
        var a = NewPc();
        await a.Add("viewer");
        await a.Sync();
        _google.Policy.Trashed = true;
        await a.Sync();
        Assert.True(await a.Has("viewer"));
        Assert.Contains("viewer", _google.Policy.Text);   // 다시 만들었다

        // 다른 PC 가 새로 만든 파일이라면(내 base 는 옛 파일의 것) 지운 것으로 보지 않고 합친다.
        _google.Policy.Trashed = true;
        var b = NewPc();
        await b.Add("player");
        await b.Sync();
        await a.Sync();
        Assert.True(await a.Has("viewer"));
        Assert.True(await a.Has("player"));
    }

    [Fact]
    public async Task DuplicateFilesAreMergedAndTrashed()
    {
        var a = NewPc();
        await a.Add("viewer");
        await a.Sync();
        var first = _google.Policy;
        Sneak(_google.Add("policy.windows.json", first.Text), "extra");
        await a.Sync();
        Assert.Same(first, _google.Policy);
        Assert.Contains("extra", first.Text);
        Assert.True(await a.Has("viewer"));
    }

    [Fact]
    public async Task BrokenOrNewerRemoteIsNeitherReadNorWritten()
    {
        var a = NewPc();
        await a.Add("viewer");
        var before = File.ReadAllText(a.Store.FilePath);
        foreach (var bad in new[] { "{ 깨진", """{"schema":99,"os":"windows"}""" })
        {
            _google.Items.Clear();
            var item = _google.Add("policy.windows.json", bad);
            Assert.False((await a.Drive.SyncAsync()).Ok);
            Assert.Equal(bad, item.Text);
            Assert.Equal(before, File.ReadAllText(a.Store.FilePath));
        }
    }

    [Fact]
    public async Task ExpiredAccessIsRenewedAndRejectedLoginIsReported()
    {
        var a = NewPc();
        await a.Add("viewer");
        await a.Sync();
        _google.ExpireAccess();
        await a.Sync();
        _google.Forbidden = true;
        Assert.True((await a.Drive.SyncAsync()).AuthFailed);
        Assert.True(a.Drive.NeedsReauth);
        _google.Forbidden = false;
        _google.Offline = true;
        Assert.True((await a.Drive.SyncAsync()).Offline);
        a.Drive.SignOut();
        Assert.False(a.Drive.LoggedIn);
        Assert.DoesNotContain(_google.Requests, r => r.Contains("revoke"));
    }

    // --- GitHub 에서 옮기기 ---

    /// <summary>v0.5.0 앱이 GitHub 와 동기화한 상태를 만든다.</summary>
    private async Task OldSync(Pc pc)
    {
        Directory.CreateDirectory(pc.Work);
        var text = File.ReadAllText(pc.Store.FilePath);
        _gh.Files[GitHubPolicy] = (text, _gh.NextSha());
        await File.WriteAllTextAsync(pc.Drive.BaseFile(""), text);
    }

    [Fact]
    public async Task FirstPcMovesTheDataAndLeavesAMarkOldVersionsRefuse()
    {
        var a = NewPc(onGitHub: true);
        await a.Add("viewer", Old);
        await OldSync(a);
        var remote = JsonNode.Parse(_gh.Files[GitHubPolicy].Text)!.AsObject();   // 다른 PC 가 GitHub 에만 올려 둔 것
        remote["apps"]!["onlygithub"] = new JsonObject { ["command"] = "x.exe", ["args"] = new JsonArray("{path}") };
        _gh.Files[GitHubPolicy] = (PolicyStore.SerializePolicy(remote), _gh.NextSha());

        Assert.False(a.Drive.CanSync);
        Assert.False((await a.Drive.SyncAsync()).Ok);   // 옮기기 전에는 동기화하지 않는다
        await a.Move();

        Assert.True(await a.Has("onlygithub"));
        Assert.Contains("onlygithub", _google.Policy.Text);
        Assert.Contains("viewer", _google.Policy.Text);
        var mark = JsonNode.Parse(_gh.Files[GitHubPolicy].Text)!.AsObject();
        Assert.Equal(_google.Policy.Id, (string?)mark["moved_to"]!["file"]);
        Assert.Throws<FormatException>(() => PolicyDocument.FromJson(mark));    // 옛 앱은 이 schema 를 거절한다
        Assert.NotNull(mark["apps"]!["viewer"]);                                // 내용은 남긴다
        Assert.True(a.Drive.CanSync);
        Assert.Null(a.GitHubTokens.Read());
        Assert.Null(a.Settings.Value.SyncRepo);
        await a.Sync();
    }

    [Fact]
    public async Task SecondPcMergesItsEditsAndDoesNotReviveWhatWasDeletedAfterTheMove()
    {
        var (a, b) = (NewPc(onGitHub: true), NewPc(onGitHub: true));
        await a.Add("viewer", Old);
        await a.Add("removed", Old);
        await OldSync(a);
        File.Copy(a.Store.FilePath, b.Store.FilePath, true);
        await OldSync(b);
        await b.Add("mine");                                                    // B 가 아직 안 올린 것
        await a.Move();
        Assert.True((await a.Store.RemoveAppAsync("removed")).Ok);              // 옮긴 뒤 A 가 지웠다
        await a.Sync();
        var mark = _gh.Files[GitHubPolicy];

        await b.Move();
        Assert.False(await b.Has("removed"));
        Assert.True(await b.Has("mine"));
        Assert.Equal(mark, _gh.Files[GitHubPolicy]);                            // 표시는 그대로
        await a.Sync();
        Assert.True(await a.Has("mine"));
        Assert.False(await a.Has("removed"));
    }

    [Fact]
    public async Task UploadToGitHubDuringTheMoveIsPickedUp()
    {
        var a = NewPc(onGitHub: true);
        await a.Add("viewer");
        await OldSync(a);
        var done = false;
        _gh.BeforePut = key =>
        {
            if (done) return;
            done = true;
            var other = JsonNode.Parse(_gh.Files[key].Text)!.AsObject();
            other["apps"]!["late"] = new JsonObject { ["command"] = "x.exe", ["args"] = new JsonArray("{path}") };
            _gh.Files[key] = (PolicyStore.SerializePolicy(other), _gh.NextSha());
        };
        await a.Move();
        Assert.True(done);
        Assert.True(await a.Has("late"));
        Assert.Contains("late", _google.Policy.Text);
        Assert.Contains("moved_to", _gh.Files[GitHubPolicy].Text);
    }

    [Fact]
    public async Task AnotherGoogleAccountIsRefusedAndFailuresKeepTheGitHubConnection()
    {
        var a = NewPc(onGitHub: true);
        await a.Add("viewer");
        await OldSync(a);
        _google.Offline = true;
        Assert.True((await a.Migration.MoveAsync()).Offline);
        Assert.True(a.Drive.NeedsMove);
        Assert.DoesNotContain("moved_to", _gh.Files[GitHubPolicy].Text);
        _google.Offline = false;
        await a.Move();

        var otherAccount = new FakeGoogle();
        var b = NewPc(onGitHub: true, google: otherAccount);
        Assert.False((await b.Migration.MoveAsync()).Ok);
        Assert.Empty(otherAccount.Items);
        Assert.True(b.Drive.NeedsMove);
    }

    [Fact]
    public async Task RejectedGitHubTokenIsForgottenAndSkipStartsWithoutGitHub()
    {
        var a = NewPc(onGitHub: true);
        await a.Add("viewer");
        a.GitHubTokens.Write("revoked");
        Assert.False((await a.Migration.MoveAsync()).Ok);
        Assert.False(a.Migration.LoggedIn);
        await Assert.ThrowsAsync<GitHubException>(() => a.Migration.SignInAsync("wrong"));
        Assert.False(a.Migration.LoggedIn);
        await a.Migration.SignInAsync(" " + FakeGitHub.ValidToken + " ");
        Assert.True(a.Migration.LoggedIn);

        a.Migration.Skip();
        await a.Sync();
        Assert.Contains("viewer", _google.Policy.Text);
        Assert.Empty(_gh.Files);
    }
}

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using JackBean.Domain.Notes;
using JackBean.Services.GitHub;
using JackBean.Services.Google;
using JackBean.Services.Notes;
using JackBean.Services.Sync;

namespace JackBean.Services.Tests;

/// <summary>메모 동기화가 쓰는 Drive 호출을 흉내 낸다(폰 앱의 `test/fake_drive.dart` 와 같은 동작). 진짜 서버에는 닿지 않는다.</summary>
internal sealed class FakeNotesDrive : HttpMessageHandler
{
    public sealed class Entry
    {
        public required string Id, Name;
        public required int Created;
        public List<string> Parents = [];
        public Dictionary<string, string> Props = [];
        public bool Folder, Trashed, Unlisted;
        public List<byte[]> Revisions = [];
        public string Text => Encoding.UTF8.GetString(Revisions[^1]);
    }

    public readonly List<Entry> Entries = [];
    public readonly List<string> Calls = [];
    public readonly Queue<HttpStatusCode> Failures = new();
    public string User = "u1", Access = "access";
    public bool Offline, Incomplete, RejectKeep;
    public int PageSize = 1000, TokenCount;

    /// <summary>요청을 처리하기 전에 부른다 — 다른 기기가 끼어드는 상황을 만든다.</summary>
    public Action<HttpRequestMessage>? Before;

    private readonly Lock _lock = new();
    private int _next;

    public Entry Add(string name, string? parent, string? text = null, bool folder = false)
    {
        var e = new Entry { Id = $"id{++_next}", Name = name, Created = _next, Folder = folder };
        if (parent != null) e.Parents.Add(parent);
        if (text != null) e.Revisions.Add(Encoding.UTF8.GetBytes(text));
        Entries.Add(e);
        return e;
    }

    public Entry Role(string role) => Entries.First(e => e.Props.GetValueOrDefault("n2hRole") == role && !Gone(e));
    public List<Entry> Notes => Entries.Where(e => e.Name.EndsWith(".md") && !Gone(e)).ToList();
    public Entry? Note(string id) => Notes.FirstOrDefault(e => e.Name == id + ".md");
    public bool WroteSince(int call) => Calls.Skip(call).Any(c => !c.StartsWith("GET") && !c.EndsWith("/token"));

    private bool Gone(Entry e) => e.Trashed || e.Parents.Any(p => Entries.Find(x => x.Id == p) is not { } parent || Gone(parent));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(ct);
        await Task.Yield();
        lock (_lock) return Handle(request, body);
    }

    private HttpResponseMessage Handle(HttpRequestMessage request, byte[] body)
    {
        if (Offline) throw new HttpRequestException("no route");
        var (path, query) = (request.RequestUri!.AbsolutePath, System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query));
        Calls.Add($"{request.Method} {path}");
        if (path == "/token")
        {
            Access = $"access{++TokenCount}";
            return Json(new JsonObject { ["access_token"] = Access, ["expires_in"] = 3599 });
        }
        if (request.Headers.Authorization?.Parameter != Access) return Error(HttpStatusCode.Unauthorized, "authError");
        if (Failures.TryDequeue(out var status)) return Error(status, "backendError");
        Before?.Invoke(request);
        if (Offline) throw new HttpRequestException("no route");

        if (path == "/drive/v3/about") return Json(new JsonObject { ["user"] = new JsonObject { ["permissionId"] = User } });
        if (path == "/drive/v3/files" && request.Method == HttpMethod.Get)
        {
            var roles = Regex.Matches(query["q"]!, @"key='n2hRole' and value='(\w+)'").Select(m => m.Groups[1].Value).ToHashSet();
            var parents = Regex.Matches(query["q"]!, "'([^']+)' in parents").Select(m => m.Groups[1].Value).ToHashSet();
            var hits = Entries.Where(e => !Gone(e) && !e.Unlisted && (roles.Count == 0 ? e.Parents.Any(parents.Contains) : roles.Contains(e.Props.GetValueOrDefault("n2hRole") ?? ""))).ToList();
            var from = int.Parse(query["pageToken"] ?? "0");
            var j = new JsonObject { ["files"] = new JsonArray(hits.Skip(from).Take(PageSize).Select(e => (JsonNode)Json(e)).ToArray()) };
            if (from + PageSize < hits.Count) j["nextPageToken"] = $"{from + PageSize}";
            if (Incomplete) j["incompleteSearch"] = true;
            return Json(j);
        }
        if (path == "/drive/v3/files")
        {
            var meta = JsonNode.Parse(body)!;
            var made = Add((string)meta["name"]!, (string?)meta["parents"]?[0], folder: true);
            Merge(made, meta);
            return Json(Json(made));
        }
        if (path.StartsWith("/upload/"))
        {
            if (RejectKeep && query["keepRevisionForever"] == "true") return Error(HttpStatusCode.Forbidden, "keepForeverLimit");
            var (meta, bytes) = Parts(request, body);
            var target = request.Method == HttpMethod.Post ? Add((string)meta["name"]!, (string)meta["parents"]![0]!) : Entries.Find(e => e.Id == path.Split('/')[^1]);
            if (target == null) return Error(HttpStatusCode.NotFound, "notFound");
            Merge(target, meta);
            target.Revisions.Add(bytes);
            return Json(Json(target));
        }
        var parts = path.Split('/');   // "", drive, v3, files, id, revisions?, rev?
        if (Entries.Find(e => e.Id == parts[4]) is not { } entry) return Error(HttpStatusCode.NotFound, "notFound");
        if (request.Method == HttpMethod.Patch)
        {
            entry.Trashed = (bool)JsonNode.Parse(body)!["trashed"]!;
            return Json(new JsonObject { ["id"] = entry.Id });
        }
        if (parts.Length == 6) return Json(new JsonObject { ["revisions"] = new JsonArray(entry.Revisions.Select((_, i) => (JsonNode)new JsonObject { ["id"] = $"{i}", ["modifiedTime"] = $"2026-01-0{i + 1}T00:00:00Z" }).ToArray()) });
        if (parts.Length == 7) return Bytes(entry.Revisions[int.Parse(parts[6])]);
        return query["alt"] == "media" ? Bytes(entry.Revisions[^1]) : Json(Json(entry));
    }

    private static void Merge(Entry e, JsonNode meta)
    {
        foreach (var (k, v) in meta["appProperties"]!.AsObject()) e.Props[k] = (string)v!;
    }

    private JsonObject Json(Entry e)
    {
        var j = new JsonObject
        {
            ["id"] = e.Id, ["name"] = e.Name, ["createdTime"] = $"2026-01-01T00:00:00.{e.Created:000}Z", ["trashed"] = Gone(e),
            ["parents"] = new JsonArray(e.Parents.Select(p => (JsonNode)p).ToArray()),
            ["appProperties"] = new JsonObject(e.Props.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))),
        };
        if (!e.Folder) j["md5Checksum"] = NoteFiles.Md5(e.Revisions[^1]);
        return j;
    }

    private static HttpResponseMessage Json(JsonObject j) => Bytes(Encoding.UTF8.GetBytes(j.ToJsonString()));
    private static HttpResponseMessage Bytes(byte[] bytes) => new() { Content = new ByteArrayContent(bytes) };
    private static HttpResponseMessage Error(HttpStatusCode status, string reason) => new(status)
    {
        Content = new StringContent(new JsonObject { ["error"] = new JsonObject { ["errors"] = new JsonArray(new JsonObject { ["reason"] = reason }) } }.ToJsonString()),
    };

    private static (JsonNode, byte[]) Parts(HttpRequestMessage request, byte[] body)
    {
        var boundary = request.Content!.Headers.ContentType!.Parameters.Single(p => p.Name == "boundary").Value!;
        var parts = Encoding.Latin1.GetString(body).Split("--" + boundary);
        byte[] Content(string p) => Encoding.Latin1.GetBytes(p[(p.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..^2]);
        return (JsonNode.Parse(Content(parts[1]))!, Content(parts[2]));
    }
}

public sealed class NotesSyncTests : IAsyncLifetime
{
    /// <summary>기기 하나: 자기 폴더와 기준 상태를 가진다.</summary>
    private sealed class Device : IDisposable
    {
        private readonly GoogleAuth _auth;
        private readonly NotesDriveApi _api;
        public readonly string Home = Directory.CreateTempSubdirectory("jb-notes-").FullName;
        public readonly NotesPaths Paths;
        public readonly NoteStore Store;
        public readonly NotesSync Sync;

        public Device(FakeNotesDrive drive, string name, string version = "0.12.0", NotesPaths? paths = null, int retries = 0)
        {
            Paths = paths ?? NotesPaths.In(Home);
            var tokens = new MemoryTokenStore();
            tokens.Write("refresh");
            _auth = new GoogleAuth(new GoogleClient("id", "secret"), tokens, drive);
            _api = new NotesDriveApi(_auth, drive, Enumerable.Repeat(TimeSpan.Zero, retries).ToList());
            var gate = new NoteGate();
            Store = new NoteStore(Paths, gate);
            Sync = new NotesSync(Paths, gate, _api, version, name);
        }

        public string FileOf(string id) => Path.Combine(Paths.Notes, id + ".md");
        public void Write(string id, string text) { Directory.CreateDirectory(Paths.Notes); File.WriteAllText(FileOf(id), text); }
        public string? Read(string id) => File.Exists(FileOf(id)) ? File.ReadAllText(FileOf(id)) : null;
        public void Delete(string id) => File.Delete(FileOf(id));
        public List<string> Names => Directory.Exists(Paths.Notes) ? Directory.GetFiles(Paths.Notes).Select(f => Path.GetFileName(f)).Order().ToList() : [];
        public IEnumerable<string> Texts => Names.Select(n => File.ReadAllText(Path.Combine(Paths.Notes, n)));
        public async Task Connect() => Assert.Null((await Sync.ConnectAsync()).Error);
        public async Task<NotesSyncResult> Ok() { var r = await Sync.SyncAsync(); Assert.Null(r.Error); return r; }

        public void Dispose()
        {
            _api.Dispose();
            _auth.Dispose();
            Directory.Delete(Home, recursive: true);
        }
    }

    private readonly FakeNotesDrive _drive = new();
    private readonly List<Device> _devices = [];
    private Device _a = null!, _b = null!;

    public async Task InitializeAsync()
    {
        (_a, _b) = (New("A"), New("B"));
        await _a.Connect();
    }

    public Task DisposeAsync()
    {
        foreach (var d in _devices) d.Dispose();
        return Task.CompletedTask;
    }

    private Device New(string name, string version = "0.12.0", FakeNotesDrive? drive = null, NotesPaths? paths = null, int retries = 0)
    {
        var d = new Device(drive ?? _drive, name, version, paths, retries);
        _devices.Add(d);
        return d;
    }

    private async Task Both(string id, string text)
    {
        _a.Write(id, text);
        await _a.Ok();
        await _b.Connect();
        await _b.Ok();
        Assert.Equal(text, _b.Read(id));
    }

    [Fact]
    public async Task NotesAndImagesTravelAndEditsAndDeletionsFollow()
    {
        byte[] image = [0, 13, 10, 255, 45, 45];
        Directory.CreateDirectory(_a.Paths.Assets);
        File.WriteAllBytes(Path.Combine(_a.Paths.Assets, "p.png"), image);
        await Both("n1", "한글 메모");
        Assert.Equal(image, File.ReadAllBytes(Path.Combine(_b.Paths.Assets, "p.png")));

        _b.Write("n1", "edited");
        Assert.Equal(0, (await _b.Ok()).ConflictCopies);
        Assert.True((await _a.Sync.PullAsync()).ChangedLocal);
        Assert.Equal("edited", _a.Read("n1"));

        _a.Delete("n1");
        await _a.Ok();
        Assert.Null(_drive.Note("n1"));
        Assert.Contains(_drive.Entries, e => e.Name == "n1.md" && e.Trashed);   // 휴지통이라 되살릴 수 있다
        await _b.Ok();
        Assert.Null(_b.Read("n1"));
        Assert.Empty(await _b.Sync.PendingAsync());
    }

    [Fact]
    public async Task BothEditedKeepsTheRemoteAndUploadsTheLocalAsACopy()
    {
        await Both("n1", "base");
        _a.Write("n1", "from A");
        _b.Write("n1", "from B");
        await _a.Ok();
        Assert.Equal(1, (await _b.Ok()).ConflictCopies);
        Assert.Equal("from A", _b.Read("n1"));
        Assert.Contains(_b.Texts, t => t.Contains("from B (충돌 B "));
        Assert.Equal(2, _drive.Notes.Count);
        await _a.Ok();
        Assert.Equal(_b.Names, _a.Names);
    }

    [Fact]
    public async Task EditBeatsDeletionInBothDirections()
    {
        await Both("n1", "base");
        _a.Delete("n1");
        _b.Write("n1", "kept");
        await _a.Ok();
        await _b.Ok();
        Assert.Equal("kept", _drive.Note("n1")!.Text);

        await _a.Ok();
        _a.Write("n1", "kept again");
        _b.Delete("n1");
        await _a.Ok();
        await _b.Ok();
        Assert.Equal("kept again", _b.Read("n1"));
    }

    [Fact]
    public async Task PullNeverWritesToDrive()
    {
        await Both("n1", "base");
        _a.Write("n1", "from A");
        _a.Write("n2", "new");
        await _a.Ok();
        _b.Write("n1", "from B");
        var before = _drive.Calls.Count;
        Assert.True((await _b.Sync.PullAsync()).NeedsSync);
        Assert.Equal(("from B", "new"), (_b.Read("n1"), _b.Read("n2")));
        Assert.False(_drive.WroteSince(before));
    }

    [Theory]
    [InlineData("root")]
    [InlineData("notes")]
    public async Task TrashingADriveFolderNeverDeletesLocalNotes(string role)
    {
        await Both("n1", "precious");
        _drive.Role(role).Trashed = true;
        Assert.True((await _b.Sync.PullAsync()).Ok);
        Assert.Equal("precious", _b.Read("n1"));
        await _b.Ok();
        Assert.Equal("precious", _b.Read("n1"));
        Assert.Equal("precious", _drive.Note("n1")!.Text);
        await _a.Ok();
        Assert.Equal("precious", _a.Read("n1"));
        Assert.Single(_drive.Notes);
    }

    [Fact]
    public async Task AnotherAccountGetsTheLocalNotes()
    {
        await Both("n1", "mine");
        var other = new FakeNotesDrive { User = "u2" };
        var moved = New("A", drive: other, paths: _a.Paths);
        await moved.Connect();
        await moved.Ok();
        Assert.Equal("mine", _a.Read("n1"));
        Assert.Equal("mine", other.Note("n1")!.Text);
    }

    [Fact]
    public async Task AnUploadByAnotherDeviceJustBeforeOursIsNotOverwritten()
    {
        await Both("n1", "base");
        _b.Write("n1", "from B");
        var raced = false;
        var id = _drive.Note("n1")!.Id;
        _drive.Before = r =>
        {
            if (raced || r.Method != HttpMethod.Get || r.RequestUri!.AbsolutePath != $"/drive/v3/files/{id}") return;
            raced = true;
            _drive.Note("n1")!.Revisions.Add("from A"u8.ToArray());
        };
        var result = await _b.Ok();
        Assert.True(raced);
        Assert.Equal(1, result.ConflictCopies);
        Assert.Equal("from A", _b.Read("n1"));
        Assert.Equal(2, _drive.Notes.Count);
    }

    [Fact]
    public async Task SavingWhileDownloadingIsNotLost()
    {
        await Both("n1", "base");
        _a.Write("n1", "from A");
        await _a.Ok();
        _drive.Before = r => { if (r.RequestUri!.Query.Contains("alt=media") && _b.Read("n1") == "base") _b.Write("n1", "typed meanwhile"); };
        await _b.Ok();
        Assert.Contains(_b.Texts, t => t.Contains("typed meanwhile"));
        Assert.Equal("from A", _b.Read("n1"));
    }

    [Fact]
    public async Task DuplicatesOfTheFirstUploadAreFolded()
    {
        await Both("n1", "one");
        var folder = _drive.Role("notes").Id;
        _drive.Add("n1.md", folder, "one");
        _drive.Add("n1.md", folder, "two");
        await _b.Ok();
        Assert.Single(_drive.Notes, e => e.Name == "n1.md");
        Assert.Contains(_drive.Notes, e => e.Text.Contains("two (충돌"));
    }

    [Fact]
    public async Task CrlfIsTheSameNoteAndIsUploadedAsLf()
    {
        await Both("n1", "l1\nl2\n");
        _b.Write("n1", "l1\r\nl2\r\n");
        Assert.Empty(await _b.Sync.PendingAsync());
        _b.Write("n1", "l1\r\nl2 changed\r\n");
        await _b.Ok();
        Assert.Equal("l1\nl2 changed\n", _drive.Note("n1")!.Text);
    }

    [Fact]
    public async Task AnInterruptedFirstUploadResumesWithoutDuplicates()
    {
        for (var i = 0; i < 30; i++) _a.Write($"n{i}", $"note {i}");
        var uploads = 0;
        _drive.Before = r => { if (r.RequestUri!.AbsolutePath.StartsWith("/upload/") && ++uploads > 10) _drive.Offline = true; };
        Assert.True((await _a.Sync.SyncAsync()).Offline);
        _drive.Before = null;
        _drive.Offline = false;
        await _a.Ok();
        Assert.Equal(30, _drive.Notes.Count);
        Assert.Empty(await _a.Sync.PendingAsync());
    }

    [Fact]
    public async Task UnsafeNamesInDriveAreIgnored()
    {
        _drive.Add("../../evil.md", _drive.Role("notes").Id, "x");
        _drive.Add(@"..\evil.md", _drive.Role("notes").Id, "x");
        await _a.Ok();
        Assert.Empty(_a.Names);
        Assert.Empty(Directory.GetFiles(_a.Home, "*evil*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task HistoryComesFromDriveRevisions()
    {
        _a.Write("n1", "v1");
        await _a.Ok();
        _a.Write("n1", "v2");
        await _a.Ok();
        var history = await _a.Sync.HistoryAsync("n1");
        Assert.Equal(["v2", "v1"], new[] { (await _a.Sync.VersionAsync("n1", history[0]))!.Body, (await _a.Sync.VersionAsync("n1", history[1]))!.Body });
        Assert.Empty(await _a.Sync.HistoryAsync("unknown"));
    }

    [Fact]
    public async Task AStaleOrPartialListNeverDeletesOrDuplicates()
    {
        await Both("n1", "base");
        _drive.Incomplete = true;
        Assert.True((await _b.Sync.SyncAsync()).Offline);
        _drive.Incomplete = false;
        var root = _drive.Role("root");
        root.Props.Remove("n2hRole");   // 폴더는 있는데 목록에 안 나온다
        Assert.True((await _b.Sync.SyncAsync()).Offline);
        Assert.Equal("base", _b.Read("n1"));
        Assert.Single(_drive.Entries, e => e.Name == "Notes2Hub");
    }

    [Fact]
    public async Task ANoteMissingFromTheListButStillInDriveIsKept()
    {
        await Both("n1", "base");
        _drive.Note("n1")!.Unlisted = true;
        await _b.Ok();
        Assert.Equal("base", _b.Read("n1"));
    }

    /// <summary>두 기기가 따로 만든 폴더 가운데 먼저 만든 쪽이 나중에 보이면 그쪽으로 옮겨 간다. 쓰던 폴더가 그대로 있어도 막히지 않는다.</summary>
    [Fact]
    public async Task AnOlderFolderTakesOverWithoutLosingNotes()
    {
        await Both("n1", "base");
        var older = new FakeNotesDrive.Entry { Id = "id0", Name = "Notes2Hub", Created = 0, Folder = true };
        older.Props["n2hRole"] = "root";
        _drive.Entries.Add(older);
        await _b.Ok();
        Assert.Equal("base", _b.Read("n1"));
        Assert.Contains(_drive.Notes, e => e.Name == "n1.md" && _drive.Entries.Single(f => f.Id == e.Parents[0]).Parents.Contains("id0"));
    }

    [Fact]
    public async Task LongListsComeInPages()
    {
        for (var i = 0; i < 7; i++) _a.Write($"n{i}", $"note {i}");
        await _a.Ok();
        _drive.PageSize = 2;
        await _b.Connect();
        await _b.Ok();
        Assert.Equal(7, _b.Names.Count);
    }

    [Fact]
    public async Task ExpiredTokenAndBusyServerAreRetriedOnce()
    {
        var d = New("R", retries: 2);
        for (var i = 0; i < 8; i++) d.Write($"n{i}", $"note {i}");
        await d.Connect();
        _drive.Access = "expired elsewhere";
        _drive.Failures.Enqueue(HttpStatusCode.ServiceUnavailable);
        _drive.Failures.Enqueue(HttpStatusCode.TooManyRequests);
        await d.Ok();
        Assert.Equal(8, _drive.Notes.Count);

        foreach (var _ in Enumerable.Range(0, 3)) _drive.Failures.Enqueue(HttpStatusCode.ServiceUnavailable);
        Assert.True((await d.Sync.SyncAsync()).Offline);
    }

    [Fact]
    public async Task TheLimitOfKeptRevisionsDoesNotBlockSaving()
    {
        _drive.RejectKeep = true;
        _a.Write("n1", "text");
        await _a.Ok();
        Assert.Equal("text", _drive.Note("n1")!.Text);
    }

    [Fact]
    public async Task ANewerDataFormatBlocksReadingAndWriting()
    {
        await Both("n1", "base");
        _a.Write("n1", "from A");
        await _a.Ok();
        _b.Write("n2", "local");
        var props = _drive.Role("manifest").Props;
        (props["format"], props["app"]) = ($"{NotesSync.DataFormat + 1}", "2.0.0");
        var before = _drive.Calls.Count;
        foreach (var r in new[] { await _b.Sync.SyncAsync(), await _b.Sync.PullAsync(), await _b.Sync.ConnectAsync() }) Assert.Equal("2.0.0", r.UpdateRequired);
        Assert.Equal("base", _b.Read("n1"));
        Assert.False(_drive.WroteSince(before));
    }

    [Fact]
    public async Task ThePhoneAppVersionInTheManifestIsLeftAlone()
    {
        _drive.Role("manifest").Props["app"] = "0.8.0";
        await _b.Connect();
        Assert.Equal("0.8.0", _drive.Role("manifest").Props["app"]);
        Assert.Equal("1", _drive.Role("manifest").Props["format"]);
    }

    [Fact]
    public async Task ABrokenStateFileMergesInsteadOfDeleting()
    {
        await Both("n1", "base");
        File.WriteAllText(_b.Paths.State, "{ broken");
        _a.Delete("n1");
        _a.Write("n2", "new");
        await _a.Ok();
        await _b.Ok();
        Assert.Equal(("base", "new"), (_b.Read("n1"), _b.Read("n2")));
    }

    // --- 저장소 ---

    private static Note N(string id, string body) => new() { Id = id, Created = DateTimeOffset.UnixEpoch, Updated = DateTimeOffset.UnixEpoch, Body = body };

    [Fact]
    public async Task SavingClearsTheDraftAndOrderIsKept()
    {
        await _a.Store.WriteDraftAsync(N("x", "draft"));
        Assert.Equal("draft", (await _a.Store.LoadDraftsAsync()).Single().Body);
        var work = new List<Task>();
        for (var i = 0; i < 50; i++)
        {
            work.Add(_a.Store.WriteDraftAsync(N("x", $"draft {i}")));
            work.Add(_a.Store.SaveAsync(N("x", $"saved {i}")));
        }
        await Task.WhenAll(work);
        Assert.Equal("saved 49", (await _a.Store.LoadAllAsync()).Single().Body);
        Assert.Empty(await _a.Store.LoadDraftsAsync());
        Assert.Equal(["x.md"], _a.Names);   // 임시 파일이 남지 않는다
    }

    [Fact]
    public async Task UnreadableFilesAreSkippedAndOutsideIdsAreRefused()
    {
        _a.Write("ok", "fine");
        File.WriteAllBytes(_a.FileOf("bad"), [0xff, 0xfe, 0x41]);
        Assert.Equal("ok", (await _a.Store.LoadAllAsync()).Single().Id);
        await Assert.ThrowsAsync<ArgumentException>(() => _a.Store.SaveAsync(N("../evil", "x")));
        await _a.Store.SaveAsync(N("after", "still works"));   // 앞 일이 실패해도 다음 일은 한다
        Assert.Contains("after.md", _a.Names);
    }

    // --- Notes2Hub 에서 가져오기 ---

    /// <summary>A 를 이 PC 의 Notes2Hub 로 보고 새 기기로 가져온다.</summary>
    private async Task<Device> Import()
    {
        var c = New("C");
        await Notes2HubImport.RunAsync(_a.Paths.Root, c.Paths);
        return c;
    }

    [Fact]
    public async Task ImportCopiesEverythingAndTheFirstSyncChangesNothing()
    {
        await Both("n1", "synced");
        _a.Write("n2", "not yet uploaded");
        await _a.Store.WriteDraftAsync(N("d", "draft"));
        var c = New("C");
        Assert.True(Notes2HubImport.CanImport(_a.Paths.Root, c.Paths));
        Assert.Equal(new Notes2HubImportResult(2, 0, 1), await Notes2HubImport.RunAsync(_a.Paths.Root, c.Paths));
        Assert.Equal(["n1.md", "n2.md"], _a.Names);   // 원본은 그대로
        Assert.Equal("draft", (await c.Store.LoadDraftsAsync()).Single().Body);
        Assert.Equal(["notes/n2.md"], await c.Sync.PendingAsync());

        var r = await c.Ok();
        Assert.Equal((1, 0, false), (r.Uploaded, r.ConflictCopies, r.ChangedLocal));
        await _a.Ok();   // Notes2Hub 를 계속 써도 갈라지지 않는다
        Assert.Equal(2, _drive.Notes.Count);

        Assert.False(Notes2HubImport.CanImport(_a.Paths.Root, c.Paths));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Notes2HubImport.RunAsync(_a.Paths.Root, c.Paths));
    }

    [Fact]
    public async Task AFileMissingAtImportIsNeverDeletedFromDrive()
    {
        await Both("n1", "one");
        _a.Delete("n1");   // 기준에는 있는데 파일이 없다
        _a.Write("n2", "two");
        var c = await Import();
        await c.Ok();
        Assert.Equal("one", _drive.Note("n1")!.Text);
        Assert.Equal("one", c.Read("n1"));
    }

    [Fact]
    public async Task ImportedOldNotesDoNotRevertNewerRemoteNotes()
    {
        await Both("n1", "old");
        var c = await Import();
        _b.Write("n1", "newer");
        await _b.Ok();
        var r = await c.Ok();
        Assert.Equal(("newer", 0), (c.Read("n1"), r.ConflictCopies));
    }

    [Fact]
    public void NothingToImportFromAnEmptyPc()
    {
        Assert.False(Notes2HubImport.CanImport(Path.Combine(_a.Home, "none"), _b.Paths));
        Assert.Equal(Path.Combine(_a.Home, "Notes2Hub"), Notes2HubImport.SourceBeside(Path.Combine(_a.Home, "JacksBean")));
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JackBean.Domain.Notes;
using JackBean.Services.Sync;

namespace JackBean.Services.Notes;

/// <param name="ChangedLocal">원격 변경을 가져와 이 PC 의 파일이 바뀌었다 — 화면을 다시 읽어야 한다.</param>
/// <param name="NeedsSync">받기만 했는데 올릴 것이 남아 있다.</param>
/// <param name="UpdateRequired">원격이 이 앱보다 새 형식이라 아무것도 하지 않았다. 값은 그것을 쓴 앱 버전.</param>
public sealed record NotesSyncResult(
    string? Error = null, int Uploaded = 0, bool ChangedLocal = false, int ConflictCopies = 0, bool NeedsSync = false,
    bool AuthFailed = false, bool Offline = false, string? UpdateRequired = null)
{
    public bool Ok => Error == null;
}

/// <summary>
/// 메모를 Google Drive 와 맞춘다. **폰 앱(notes2hub-flutter `lib/drive/drive_sync_engine.dart`)과 같은 Drive 폴더를 쓴다** — 폴더 표식(`n2hRole`),
/// 형식 번호, 충돌 규칙을 한쪽만 고치면 안 된다.
/// 파일마다 이 PC(L)·원격(R)·마지막으로 맞춘 것(B)의 MD5 를 비교한다. 양쪽이 같은 메모를 고쳤으면 원격이 그 파일을 차지하고
/// 이 PC 의 것은 충돌 사본으로 남긴다. 한쪽이 지우고 한쪽이 고쳤으면 고친 쪽을 살린다. 기준이 없으면 아무것도 지우지 않는다.
/// </summary>
public sealed class NotesSync(NotesPaths paths, NoteGate gate, NotesDriveApi api, string appVersion, string deviceLabel, TimeProvider? clock = null)
{
    /// <summary>예전 앱이 읽거나 쓰면 데이터가 망가지는 변경을 할 때만, 폰 앱과 함께 올린다.</summary>
    public const int DataFormat = 1;

    private const string RoleKey = "n2hRole";
    private const int Width = 4, Chunk = 24;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>첨부는 이름이 uuid 라 내용이 바뀌지 않는다 — 크기와 시각이 같으면 다시 해시하지 않는다.</summary>
    private Dictionary<string, (long Size, DateTime Time, string Hash)> _assetCache = [];

    /// <summary>끝낸 파일 수와 전체(어느 스레드에서든 불린다).</summary>
    public event Action<int, int>? Progress;

    /// <summary>로그인한 계정의 Drive 에 폴더를 준비한다. 지난번과 다른 계정이면 기준을 버린다.</summary>
    public Task<NotesSyncResult> ConnectAsync(CancellationToken ct = default) => GuardAsync(async (state, _) =>
    {
        var user = await api.UserIdAsync(ct);
        if (state.Account != user) state.Reset(user);
        await LayoutAsync(state, create: true, ct);
    }, ct);

    /// <summary>받고 올린다.</summary>
    public Task<NotesSyncResult> SyncAsync(CancellationToken ct = default) => RunAsync(pullOnly: false, ct);

    /// <summary>받기만 한다. Drive 에는 아무것도 쓰지 않는다.</summary>
    public Task<NotesSyncResult> PullAsync(CancellationToken ct = default) => RunAsync(pullOnly: true, ct);

    /// <summary>아직 올리지 않은 파일들(네트워크를 쓰지 않는다).</summary>
    public async Task<IReadOnlySet<string>> PendingAsync(CancellationToken ct = default)
    {
        await _one.WaitAsync(ct);
        try
        {
            var state = NotesSyncState.Load(paths.State);
            var local = await ScanAsync(ct);
            return local.Keys.Union(state.Files.Keys).Where(rel => local.GetValueOrDefault(rel) != state.Files.GetValueOrDefault(rel)?.Md5).ToHashSet();
        }
        finally { _one.Release(); }
    }

    /// <summary>최근 것부터. 아직 올린 적이 없는 메모면 비어 있다. 실패하면 <see cref="RemoteException"/>.</summary>
    public async Task<IReadOnlyList<NoteVersion>> HistoryAsync(string noteId, CancellationToken ct = default) =>
        RemoteIdOf(noteId) is { } id ? await api.RevisionsAsync(id, ct) : [];

    /// <summary>그 버전의 메모. 없어졌으면 null.</summary>
    public async Task<Note?> VersionAsync(string noteId, NoteVersion version, CancellationToken ct = default)
    {
        if (RemoteIdOf(noteId) is not { } id) return null;
        try { return Note.Parse(Encoding.UTF8.GetString(await api.DownloadRevisionAsync(id, version.Id, ct)), noteId, version.Time); }
        catch (RemoteException e) when (e.StatusCode == 404) { return null; }
    }

    private string? RemoteIdOf(string noteId) => NotesSyncState.Load(paths.State).Files.GetValueOrDefault($"notes/{noteId}.md")?.Id;

    // --- 한 번의 동기화 ---

    private sealed class Tally
    {
        public int Uploaded, Copies;
        public volatile bool ChangedLocal, NeedsSync, Again;
    }

    private sealed class UpdateRequiredException(string version) : Exception("Drive 의 메모가 이 앱보다 새 형식입니다. 앱을 업데이트해 주세요")
    {
        public string Version { get; } = version;
    }

    private Task<NotesSyncResult> RunAsync(bool pullOnly, CancellationToken ct) => GuardAsync(async (state, tally) =>
    {
        if (!await LayoutAsync(state, create: !pullOnly, ct))
        {
            tally.NeedsSync = true;
            return;
        }
        // 도중에 어느 한쪽이 바뀐 파일은 건너뛰고 다시 훑는다.
        for (var pass = 0; pass < 3; pass++)
        {
            tally.Again = false;
            await PassAsync(state, tally, pullOnly, ct);
            if (!tally.Again || pullOnly) break;
        }
        if (tally.Again) tally.NeedsSync = true;
    }, ct);

    /// <summary>한 번에 하나만 하고, 중간에 실패해도 거기까지의 기준은 남긴다.</summary>
    private async Task<NotesSyncResult> GuardAsync(Func<NotesSyncState, Tally, Task> work, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            var state = NotesSyncState.Load(paths.State);
            var tally = new Tally();
            NotesSyncResult result = new();
            try
            {
                try { await work(state, tally); }
                finally { await state.SaveAsync(paths.State); }
            }
            catch (UpdateRequiredException e) { result = new(e.Message, UpdateRequired: e.Version); }
            catch (RemoteException e) { result = new(e.Message, AuthFailed: e.Unauthorized, Offline: e.Offline); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { result = new(e.Message); }
            return result with { Uploaded = tally.Uploaded, ChangedLocal = tally.ChangedLocal, ConflictCopies = tally.Copies, NeedsSync = tally.NeedsSync };
        }
        finally { _one.Release(); }
    }

    /// <summary>폴더들을 찾고 없으면 만든다. <paramref name="create"/> 가 false 인데 없는 것이 있으면 false.</summary>
    private async Task<bool> LayoutAsync(NotesSyncState state, bool create, CancellationToken ct)
    {
        var any = string.Join(" or ", new[] { "root", "notes", "assets", "manifest" }.Select(r => $"appProperties has {{ key='{RoleKey}' and value='{r}' }}"));
        Task<List<NotesDriveFile>> Find() => api.ListAsync($"trashed = false and ({any})", ct);
        var found = await Find();

        NotesDriveFile? Pick(string role, string? parent) => found
            .Where(f => f.Props.GetValueOrDefault(RoleKey) == role && (parent == null || f.Parents.Contains(parent)))
            .Order(OldestFirst).FirstOrDefault();

        async Task<NotesDriveFile?> Ensure(string role, string name, string? parent, string? known)
        {
            if (Pick(role, parent) is { } hit) return hit;
            // 있는데 목록에 안 나왔다: 없다고 믿고 새로 만들면 데이터가 갈라진다.
            if (known != null && await api.GetAsync(known, ct) is { Trashed: false })
                throw new RemoteException("Google Drive 의 목록이 아직 최신이 아닙니다. 잠시 뒤에 다시 해 주세요", offline: true);
            if (!create) return null;
            var mine = await api.CreateFolderAsync(name, parent, new JsonObject { [RoleKey] = role }, ct);
            // 두 기기가 동시에 만들면 먼저 만든 쪽을 함께 쓴다.
            found = await Find();
            var first = Pick(role, parent) ?? mine;
            if (first.Id == mine.Id || OldestFirst.Compare(first, mine) >= 0) return mine;
            await api.TrashAsync(mine.Id, ct);
            return first;
        }

        // 폴더 이름은 폰 앱과 함께 쓰는 것이라 앱 이름을 바꿔도 그대로 둔다(찾는 것은 표식으로 한다).
        if (await Ensure("root", "Notes2Hub", null, state.Root) is not { } root) return false;

        var manifest = Pick("manifest", root.Id);
        var format = int.TryParse(manifest?.Props.GetValueOrDefault("format"), CultureInfo.InvariantCulture, out var n) ? n : 0;
        if (format > DataFormat) throw new UpdateRequiredException(manifest!.Props.GetValueOrDefault("app") ?? "");

        // 폴더가 바뀌었는데 옛 기준을 남겨 두면 "원격에 없음 = 지워짐"으로 보고 이 PC 의 메모를 지우게 된다.
        if (state.Root != root.Id)
        {
            state.Reset(state.Account);
            state.Root = root.Id;
        }
        var notes = await Ensure("notes", "notes", root.Id, state.Notes);
        var assets = await Ensure("assets", "assets", root.Id, state.Assets);
        if (notes == null || assets == null) return false;
        if (state.Notes != notes.Id) state.Forget("notes/");
        if (state.Assets != assets.Id) state.Forget("assets/");
        (state.Notes, state.Assets) = (notes.Id, assets.Id);

        // 데이터를 쓰기 전에 형식을 먼저 알린다. `app` 은 폰 앱의 버전 줄이다(더 새 형식일 때 "이 버전으로 올리세요"라고 보인다) — 데스크톱은
        // 버전 줄이 달라서 있는 값을 건드리지 않고, 이 앱이 처음 만들 때만 적는다.
        if (create && (manifest == null || format < DataFormat))
        {
            var app = manifest?.Props.GetValueOrDefault("app") ?? appVersion;
            var text = new JsonObject { ["app"] = "Notes2Hub", ["format"] = DataFormat, ["appVersion"] = app, ["updatedAt"] = _clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) };
            await api.UploadAsync(manifest?.Id, root.Id, "notes2hub.json", "application/json", Encoding.UTF8.GetBytes(text.ToJsonString() + "\n"),
                new JsonObject { [RoleKey] = "manifest", ["format"] = DataFormat.ToString(CultureInfo.InvariantCulture), ["app"] = app }, keepRevision: false, ct);
        }
        return true;
    }

    private static readonly Comparer<NotesDriveFile> OldestFirst = Comparer<NotesDriveFile>.Create((a, b) =>
        string.CompareOrdinal(a.Created, b.Created) is not 0 and var c ? c : string.CompareOrdinal(a.Id, b.Id));

    private async Task PassAsync(NotesSyncState state, Tally t, bool pullOnly, CancellationToken ct)
    {
        var known = new Dictionary<string, string>();
        foreach (var (rel, b) in state.Files) if (b.Id != null) known[b.Id] = rel;

        var groups = new Dictionary<string, List<NotesDriveFile>>();
        foreach (var f in await api.ListAsync($"('{state.Notes}' in parents or '{state.Assets}' in parents) and trashed = false", ct))
        {
            // 이미 아는 파일은 Drive 에서 이름을 바꿨어도 같은 메모다.
            var rel = known.GetValueOrDefault(f.Id) ?? $"{(f.Parents.Contains(state.Notes!) ? "notes" : "assets")}/{f.Name}";
            if (f.Md5 == null || !NoteFiles.IsTracked(rel)) continue;
            if (!groups.TryGetValue(rel, out var same)) groups[rel] = same = [];
            same.Add(f);
        }
        var remote = new Dictionary<string, NotesDriveFile>();
        foreach (var (rel, same) in groups)
        {
            same.Sort(OldestFirst);
            remote[rel] = same[0];
            // 두 기기가 같은 파일을 동시에 처음 올리면 같은 이름이 둘 생긴다.
            if (!pullOnly) foreach (var extra in same.Skip(1)) await FoldDuplicateAsync(rel, same[0], extra, t, ct);
        }

        var local = await ScanAsync(ct);
        var jobs = new List<Func<Task>>();
        foreach (var rel in local.Keys.Union(remote.Keys).Union(state.Files.Keys).ToList())
        {
            var l = local.GetValueOrDefault(rel);
            var r = remote.GetValueOrDefault(rel);
            var b = state.Files.GetValueOrDefault(rel);
            if (l == r?.Md5)
            {
                if (r == null) state.Files.TryRemove(rel, out _);
                else state.Files[rel] = new SyncBase(r.Id, r.Md5!);
            }
            else if (l == b?.Md5) jobs.Add(r == null ? () => DeleteLocalAsync(state, t, rel, l!, b!, ct) : () => DownloadAsync(state, t, rel, l, r, keepCopy: false, ct));
            else if (pullOnly) t.NeedsSync = true;
            else if (r?.Md5 == b?.Md5) jobs.Add(l == null ? () => TrashRemoteAsync(state, t, rel, r!, ct) : () => UploadAsync(state, t, rel, l, r, ct));
            else if (l == null) jobs.Add(() => DownloadAsync(state, t, rel, null, r!, keepCopy: false, ct));   // 여기서 지웠지만 원격이 고쳤다: 살린다
            else if (r == null) jobs.Add(() => UploadAsync(state, t, rel, l, null, ct));                        // 원격이 지웠지만 여기서 고쳤다: 살린다
            else jobs.Add(() => DownloadAsync(state, t, rel, l, r, keepCopy: NoteFiles.IsNote(rel), ct));
        }

        // 몇 개씩 동시에. 중간에 끊겨도 이어서 하게 기준을 틈틈이 저장한다.
        var done = 0;
        foreach (var chunk in jobs.Chunk(Chunk))
        {
            await Parallel.ForEachAsync(chunk, new ParallelOptions { MaxDegreeOfParallelism = Width, CancellationToken = ct }, async (job, _) =>
            {
                await job();
                Progress?.Invoke(Interlocked.Increment(ref done), jobs.Count);
            });
            await state.SaveAsync(paths.State);
        }
    }

    // --- 파일 하나의 일 ---

    private string PathOf(string rel) => Path.Combine(NoteFiles.IsNote(rel) ? paths.Notes : paths.Assets, NoteFiles.NameOf(rel));

    private async Task UploadAsync(NotesSyncState state, Tally t, string rel, string l, NotesDriveFile? r, CancellationToken ct)
    {
        var file = PathOf(rel);
        var bytes = await gate.RunAsync(async () => File.Exists(file) ? NoteFiles.Canonical(rel, await File.ReadAllBytesAsync(file, ct)) : null);
        if (bytes == null || NoteFiles.Md5(bytes) != l)
        {
            t.Again = true;   // 훑은 뒤에 또 저장했다
            return;
        }
        // Drive 에는 조건부 쓰기가 없다. 올리기 직전에 다시 확인해 다른 기기의 변경을 덮는 틈을 줄인다.
        if (r != null && await api.GetAsync(r.Id, ct) is var now && (now == null || now.Trashed || now.Md5 != r.Md5))
        {
            t.Again = true;
            return;
        }
        var note = NoteFiles.IsNote(rel);
        var up = await api.UploadAsync(r?.Id, (note ? state.Notes : state.Assets)!, r?.Name ?? NoteFiles.NameOf(rel), NoteFiles.MimeOf(rel), bytes, new JsonObject { ["app"] = appVersion }, keepRevision: note, ct);
        if (up.Md5 != l) throw new RemoteException($"올린 내용이 다릅니다: {rel}");
        state.Files[rel] = new SyncBase(up.Id, l);
        Interlocked.Increment(ref t.Uploaded);
    }

    /// <param name="l">훑을 때 이 PC 의 내용. 그사이 바뀌었으면 덮지 않는다.</param>
    /// <param name="keepCopy">밀려나는 이 PC 의 메모를 충돌 사본으로 남긴다.</param>
    private async Task DownloadAsync(NotesSyncState state, Tally t, string rel, string? l, NotesDriveFile r, bool keepCopy, CancellationToken ct)
    {
        var bytes = await api.DownloadAsync(r.Id, ct);
        var written = NoteFiles.Md5(bytes) == r.Md5 && await gate.RunAsync(async () =>   // 목록을 본 뒤에 다른 기기가 또 올렸을 수 있다
        {
            var file = PathOf(rel);
            var mine = File.Exists(file) ? await File.ReadAllBytesAsync(file, ct) : null;
            if ((mine == null ? null : NoteFiles.Hash(rel, mine)) != l) return false;
            if (keepCopy) await WriteCopyAsync(rel, mine!);
            await NoteStore.WriteAsync(file, bytes);
            return true;
        });
        if (!written)
        {
            t.Again = true;
            return;
        }
        if (keepCopy)
        {
            Interlocked.Increment(ref t.Copies);
            t.Again = true;   // 사본도 올린다
        }
        state.Files[rel] = new SyncBase(r.Id, r.Md5!);
        t.ChangedLocal = true;
    }

    private async Task DeleteLocalAsync(NotesSyncState state, Tally t, string rel, string l, SyncBase b, CancellationToken ct)
    {
        // 목록에 없다고 바로 지우지 않는다: 정말 지워졌는지 그 파일을 직접 확인한다.
        if (b.Id != null && await api.GetAsync(b.Id, ct) is { Trashed: false }) return;
        var deleted = await gate.RunAsync(async () =>
        {
            var file = PathOf(rel);
            if (!File.Exists(file)) return true;
            if (NoteFiles.Hash(rel, await File.ReadAllBytesAsync(file, ct)) != l) return false;
            File.Delete(file);
            return true;
        });
        if (!deleted)
        {
            t.Again = true;
            return;
        }
        state.Files.TryRemove(rel, out _);
        t.ChangedLocal = true;
    }

    private async Task TrashRemoteAsync(NotesSyncState state, Tally t, string rel, NotesDriveFile r, CancellationToken ct)
    {
        if (await api.GetAsync(r.Id, ct) is { Trashed: false } now)
        {
            if (now.Md5 != r.Md5)
            {
                t.Again = true;
                return;
            }
            await api.TrashAsync(r.Id, ct);
        }
        state.Files.TryRemove(rel, out _);
        Interlocked.Increment(ref t.Uploaded);
    }

    private async Task FoldDuplicateAsync(string rel, NotesDriveFile keep, NotesDriveFile extra, Tally t, CancellationToken ct)
    {
        if (extra.Md5 != keep.Md5)
        {
            if (!NoteFiles.IsNote(rel)) return;
            var bytes = await api.DownloadAsync(extra.Id, ct);
            await gate.RunAsync(() => WriteCopyAsync(rel, bytes));
            t.Copies++;
            t.ChangedLocal = true;
        }
        await api.TrashAsync(extra.Id, ct);
    }

    private Task WriteCopyAsync(string rel, byte[] bytes)
    {
        var now = _clock.GetLocalNow();
        var copy = Note.Parse(Encoding.UTF8.GetString(bytes), NoteFiles.NoteId(rel), now)
            .ConflictCopy(Guid.NewGuid().ToString(), $"{deviceLabel} {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", now);
        return NoteStore.WriteAsync(Path.Combine(paths.Notes, copy.Id + ".md"), Encoding.UTF8.GetBytes(copy.Serialize()));
    }

    /// <summary>이 PC 의 파일들: 이름 → 내용의 MD5. 읽지 못하는 파일이 있으면 던진다 — 없는 것으로 보면 원격에서 지우게 된다.</summary>
    private Task<Dictionary<string, string>> ScanAsync(CancellationToken ct) => Task.Run(() =>
    {
        var files = new Dictionary<string, string>();
        var assets = new Dictionary<string, (long, DateTime, string)>();
        foreach (var (folder, path) in new[] { ("notes", paths.Notes), ("assets", paths.Assets) })
        {
            if (!Directory.Exists(path)) continue;
            foreach (var file in new DirectoryInfo(path).EnumerateFiles())
            {
                ct.ThrowIfCancellationRequested();
                var rel = $"{folder}/{file.Name}";
                if (!NoteFiles.IsTracked(rel)) continue;
                try
                {
                    if (folder == "notes")
                    {
                        files[rel] = NoteFiles.Hash(rel, File.ReadAllBytes(file.FullName));
                        continue;
                    }
                    var (size, time) = (file.Length, file.LastWriteTimeUtc);
                    var hash = _assetCache.TryGetValue(rel, out var old) && old.Size == size && old.Time == time ? old.Hash : NoteFiles.Hash(rel, File.ReadAllBytes(file.FullName));
                    files[rel] = hash;
                    assets[rel] = (size, time, hash);
                }
                catch (FileNotFoundException) { /* 훑는 사이 지워졌다 */ }
            }
        }
        _assetCache = assets;
        return files;
    }, ct);
}

/// <param name="Id">Drive 파일 ID. 모르면 null.</param>
internal sealed record SyncBase(string? Id, string Md5);

/// <summary>마지막으로 맞춘 모습. 폰 앱의 `drive_state.json` 과 같은 모양이라 그대로 가져올 수 있다.</summary>
internal sealed class NotesSyncState
{
    private readonly SemaphoreSlim _save = new(1, 1);

    public string? Account, Root, Notes, Assets;
    public ConcurrentDictionary<string, SyncBase> Files { get; } = new();

    public void Reset(string? account)
    {
        Files.Clear();
        (Account, Root, Notes, Assets) = (account, null, null, null);
    }

    public void Forget(string prefix)
    {
        foreach (var rel in Files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))) Files.TryRemove(rel, out _);
    }

    /// <summary>파일이 없거나 깨졌으면 빈 상태 — 기준이 없으면 아무것도 지우지 않고 양쪽을 합치므로 안전하다.</summary>
    public static NotesSyncState Load(string path)
    {
        var s = new NotesSyncState();
        try
        {
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllBytes(path)) is not JsonObject j) return s;
            (s.Account, s.Root, s.Notes, s.Assets) = ((string?)j["account"], (string?)j["root"], (string?)j["notes"], (string?)j["assets"]);
            foreach (var (rel, v) in j["files"] as JsonObject ?? []) s.Files[rel] = new SyncBase((string?)v![0], (string)v[1]!);
            return s;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or NullReferenceException or IOException or UnauthorizedAccessException) { return new NotesSyncState(); }
    }

    public async Task SaveAsync(string path)
    {
        var files = new JsonObject();
        foreach (var (rel, b) in Files.OrderBy(f => f.Key, StringComparer.Ordinal)) files[rel] = new JsonArray(b.Id, b.Md5);
        var j = new JsonObject { ["account"] = Account, ["root"] = Root, ["notes"] = Notes, ["assets"] = Assets, ["files"] = files };
        await _save.WaitAsync();
        try { await NoteStore.WriteAsync(path, Encoding.UTF8.GetBytes(j.ToJsonString())); }
        finally { _save.Release(); }
    }
}

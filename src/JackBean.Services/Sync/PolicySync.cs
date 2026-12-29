using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JackBean.Domain.Policy;

namespace JackBean.Services.Sync;

public sealed record SyncResult(
    bool Ok, string? Error = null,
    bool ChangedLocal = false, bool ChangedRemote = false, bool FirstSync = false,
    IReadOnlyList<MergeNote>? Notes = null,
    bool AuthFailed = false, bool Offline = false,
    string? RemoteId = null, JsonObject? Merged = null)
{
    public IReadOnlyList<MergeNote> MergeNotes => Notes ?? [];
}

/// <summary>원격의 정책 파일 하나를 읽은 것.</summary>
/// <param name="Id">원격에서 이 파일을 가리키는 이름. 마지막으로 맞춘 모습(base)을 파일마다 따로 두는 데 쓴다.</param>
/// <param name="Version">읽을 때의 버전. 올릴 때 그대로인지 확인한다.</param>
public sealed record RemotePolicy(string Id, string Version, string Text)
{
    /// <summary>같은 자리에 잘못 하나 더 생긴 파일들. 합친 뒤 <see cref="IPolicyRemote.DiscardAsync"/> 로 치운다.</summary>
    public IReadOnlyList<RemotePolicy> Duplicates { get; init; } = [];
}

/// <param name="Overwritten">읽은 뒤 올리기까지의 짧은 틈에 다른 PC 가 올렸는데 내가 덮어쓴 내용(오래된 것부터). 다시 합쳐야 한다.</param>
public sealed record RemoteWrite(string Id, string Version, IReadOnlyList<string> Overwritten);

/// <summary>동기화가 오가는 원격의 정책 파일.</summary>
public interface IPolicyRemote
{
    /// <summary>원격의 파일. 아직 없으면 null.</summary>
    Task<RemotePolicy?> GetAsync(CancellationToken ct);

    /// <summary>올린다. <paramref name="read"/> = 읽은 것(새 파일이면 null). 그 사이 바뀌었으면 올리지 않고 <see cref="RemoteConflictException"/>.</summary>
    Task<RemoteWrite> PutAsync(string text, RemotePolicy? read, CancellationToken ct);

    /// <summary>합치고 난 중복 파일을 치운다.</summary>
    Task DiscardAsync(string id, CancellationToken ct);
}

/// <summary>
/// 정책 파일(이 PC 의 OS 것 `policy.&lt;os&gt;.json`)을 원격과 동기화한다.
/// <para>
/// 흐름: 원격 파일을 읽고 → 이 PC 파일·마지막으로 맞춘 모습(base)과 <see cref="PolicyMerger"/> 로 합치고 → 이 PC 파일을 고치고 →
/// 달라졌으면 올린다(그 사이 다른 PC 가 먼저 올렸으면 다시 읽어 합친다, 최대 3번) → 합친 모습을 새 base 로 저장.
/// 어느 쪽 파일이 깨져 있으면 아무것도 쓰지 않고 멈춘다.
/// </para>
/// <para>
/// base 는 원격 파일마다 따로 둔다(`sync/base.&lt;os&gt;.&lt;파일 ID&gt;.json`). 원격 파일이 새로 만들어졌거나 다른 계정이면 base 가 없어
/// 합집합이 된다 — 옛 base 와 비교해 "상대가 지웠다"고 오해하고 이 PC 의 규칙을 지우는 일이 없다.
/// </para>
/// </summary>
public sealed class PolicySync
{
    private const int MaxAttempts = 3;

    private readonly PolicyStore _store;
    private readonly string _workDirectory;
    private readonly IPolicyRemote _remote;

    /// <param name="workDirectory">기준 파일을 둘 폴더(보통 데이터 폴더 아래 `sync`).</param>
    public PolicySync(PolicyStore store, string workDirectory, IPolicyRemote remote)
    {
        _store = store;
        _workDirectory = workDirectory;
        _remote = remote;
    }

    /// <summary>base 파일의 자리. ID 가 비어 있으면 v0.5.0 까지 GitHub 와 맞출 때 쓰던 파일이다.</summary>
    internal string BaseFile(string remoteId) =>
        Path.Combine(_workDirectory, remoteId.Length == 0 ? $"base.{_store.Os.JsonName()}.json" : $"base.{_store.Os.JsonName()}.{remoteId}.json");

    /// <param name="pullOnly">받아서 이 PC 에 합치기만 한다. 올리지 않고, 올리지 않았으니 base 도 바꾸지 않는다.</param>
    public async Task<SyncResult> SyncAsync(CancellationToken ct = default, bool pullOnly = false)
    {
        try
        {
            Directory.CreateDirectory(_workDirectory);
            for (var attempt = 1; ; attempt++)
            {
                try { return await TryOnceAsync(pullOnly, ct); }
                catch (RemoteConflictException) when (attempt < MaxAttempts) { /* 다시 읽어 합친다 */ }
            }
        }
        catch (RemoteConflictException) { return new SyncResult(false, "다른 PC 가 계속 먼저 올려서 동기화하지 못했습니다. 잠시 뒤에 다시 해 주세요"); }
        catch (RemoteException e) { return new SyncResult(false, e.Message, AuthFailed: e.Unauthorized, Offline: e.Offline); }
        catch (OperationCanceledException) { return new SyncResult(false, "동기화가 취소되었습니다"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException) { return new SyncResult(false, e.Message); }
    }

    private async Task<SyncResult> TryOnceAsync(bool pullOnly, CancellationToken ct)
    {
        // 1) 원격 파일을 읽는다(없으면 이 PC 것을 처음 올리는 것이다). 하나라도 깨졌으면 멈춘다.
        var read = await _remote.GetAsync(ct);
        var sources = read == null ? [] : read.Duplicates.Prepend(read).Select(r => (r.Id, Json: ParseOrNull(r.Text))).ToList();
        if (sources.Any(x => x.Json == null)) return new SyncResult(false, "원격의 정책 파일이 올바른 JSON 이 아닙니다 — 고친 뒤에 다시 해 주세요");
        if (sources.Any(x => !SchemaOk(x.Json!))) return new SyncResult(false, "원격의 정책 파일의 형식(schema)이 이 앱과 다릅니다. 앱을 최신 버전으로 올려 주세요");

        // 2) 이 PC 파일.
        var doc = await _store.LoadAsync();
        if (doc.IsFallback) return new SyncResult(false, "이 PC 의 정책 파일을 읽지 못해 동기화하지 않았습니다(홈 창에서 정책 파일을 확인하세요)");
        var local = ParseOrNull(await File.ReadAllTextAsync(_store.FilePath, ct));
        if (local == null) return new SyncResult(false, "이 PC 의 정책 파일을 읽지 못했습니다");

        // 3) 합친다. 원격에 파일이 아직 없으면 이 PC 것이 곧 합친 모습이다.
        var merged = local;
        var notes = new List<MergeNote>();
        var firstSync = true;
        foreach (var (id, json) in sources)
        {
            var baseJson = File.Exists(BaseFile(id)) ? ParseOrNull(await File.ReadAllTextAsync(BaseFile(id), ct)) : null;
            firstSync &= baseJson == null;
            Merge(baseJson, json!);
        }
        var changedLocal = await SaveLocalAsync(local);

        // 4) 원격이 달라졌으면 올린다.
        var remoteId = read?.Id;
        var changedRemote = !pullOnly && (read == null || !JsonNode.DeepEquals(merged, sources[0].Json));
        if (changedRemote)
        {
            var before = sources.Count > 0 ? sources[0].Json : null;
            var current = read;
            for (var round = 1; ; round++)
            {
                var text = PolicyStore.SerializePolicy(merged);
                var write = await _remote.PutAsync(text, current, ct);
                remoteId = write.Id;
                var lost = write.Overwritten.Select(ParseOrNull).OfType<JsonObject>().Where(SchemaOk).ToList();
                if (lost.Count == 0 || round == MaxAttempts) break;
                // 내가 덮어쓴 다른 PC 의 변경을 다시 합쳐 올린다.
                var mine = merged;
                foreach (var other in lost) Merge(before, other);
                changedLocal |= await SaveLocalAsync(mine);
                before = mine;
                current = new RemotePolicy(write.Id, write.Version, text);
            }
        }
        if (pullOnly) return new SyncResult(true, ChangedLocal: changedLocal, FirstSync: firstSync, Notes: notes, RemoteId: remoteId, Merged: merged);

        foreach (var duplicate in read?.Duplicates ?? [])
            try { await _remote.DiscardAsync(duplicate.Id, ct); }
            catch (RemoteException) { /* 남아 있어도 다음에 다시 합쳐진다 */ }

        // 5) 합친 모습을 다음 동기화의 기준으로 삼는다.
        await File.WriteAllTextAsync(BaseFile(remoteId!), PolicyStore.SerializePolicy(merged), new UTF8Encoding(false), ct);
        return new SyncResult(true, ChangedLocal: changedLocal, ChangedRemote: changedRemote, FirstSync: firstSync, Notes: notes, RemoteId: remoteId, Merged: merged);

        void Merge(JsonObject? @base, JsonObject other)
        {
            var result = PolicyMerger.Merge(@base, merged, other);
            merged = result.Merged;
            notes.AddRange(result.Notes);
        }

        async Task<bool> SaveLocalAsync(JsonObject previous)
        {
            if (JsonNode.DeepEquals(merged, previous)) return false;
            var replaced = await _store.ReplaceAsync(merged);
            return replaced.Ok ? true : throw new IOException(replaced.Error);
        }
    }

    internal static JsonObject? ParseOrNull(string text)
    {
        try { return JsonNode.Parse(text) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private static bool SchemaOk(JsonObject json) => json["schema"] is JsonValue v && v.TryGetValue<int>(out var n) && n == PolicyDocument.SchemaVersion;
}

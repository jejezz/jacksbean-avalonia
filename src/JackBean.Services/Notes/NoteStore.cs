using System.Text;
using JackBean.Domain.Notes;

namespace JackBean.Services.Notes;

/// <summary>메모가 있는 자리(데이터 폴더 아래 `memo`). `data` 안의 것만 동기화하고 초안과 기준 상태는 이 PC 에만 둔다.</summary>
public sealed record NotesPaths(string Root)
{
    public static NotesPaths In(string dataDirectory) => new(Path.Combine(dataDirectory, "memo"));

    public string Data => Path.Combine(Root, "data");
    public string Notes => Path.Combine(Data, "notes");
    public string Assets => Path.Combine(Data, "assets");
    public string Drafts => Path.Combine(Root, "drafts");

    /// <summary>마지막으로 Drive 와 맞춘 모습. 폰 앱의 `drive_state.json` 과 같은 모양이다.</summary>
    public string State => Path.Combine(Root, "drive_state.json");
}

/// <summary>메모 파일을 고치는 일을 부른 순서대로 하나씩 한다. 저장과 동기화가 같은 파일을 서로 덮지 않게 둘이 함께 쓴다.</summary>
public sealed class NoteGate
{
    private readonly Lock _lock = new();
    private Task _last = Task.CompletedTask;

    public Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        lock (_lock)
        {
            var run = After(_last, work);
            _last = run;
            return run;
        }
    }

    public Task RunAsync(Func<Task> work) => RunAsync(async () => { await work(); return true; });

    private static async Task<T> After<T>(Task before, Func<Task<T>> work)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);   // 앞 일의 실패는 그것을 부른 쪽이 받는다
        return await work().ConfigureAwait(false);
    }
}

/// <summary>메모의 디스크 입출력. 편집 중인 초안은 동기화하지 않는 폴더에 따로 둔다.</summary>
public sealed class NoteStore(NotesPaths paths, NoteGate gate)
{
    /// <summary>깨진 UTF-8 을 `�` 로 바꿔 읽으면 저장할 때 원래 내용이 사라진다 — 차라리 읽지 않는다.</summary>
    internal static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>예전 Notes2Hub 가 GitHub 에 남긴 "옮겼음" 안내. 메모가 아니다.</summary>
    internal const string MovedNotice = "notes2hub-moved.md";

    public Task<IReadOnlyList<Note>> LoadAllAsync(CancellationToken ct = default) => ReadAsync(paths.Notes, ct);

    /// <summary>저장하지 않은 편집 내용. 아직 파일이 없는 새 메모도 여기에만 있다.</summary>
    public Task<IReadOnlyList<Note>> LoadDraftsAsync(CancellationToken ct = default) => ReadAsync(paths.Drafts, ct);

    public Task SaveAsync(Note note) => gate.RunAsync(async () =>
    {
        await WriteAsync(FileOf(paths.Notes, note.Id), Utf8.GetBytes(note.Serialize()));
        Delete(paths.Drafts, note.Id);
    });

    /// <summary>
    /// 디스크에 있는 지금 메모를 읽어 고쳐 쓴다(한 번에 — 동기화가 사이에 끼어들지 못한다). 화면의 옛 글을 바탕으로 저장하면 방금 받은 글을 덮게 된다.
    /// </summary>
    /// <param name="change">지금 메모(없으면 null)를 받아 적을 메모들을 준다. 비었으면 아무것도 적지 않는다.</param>
    public Task<IReadOnlyList<Note>> ChangeAsync(string id, Func<Note?, IReadOnlyList<Note>> change) => gate.RunAsync(async () =>
    {
        var file = FileOf(paths.Notes, id);
        Note? now = null;
        try { if (File.Exists(file)) now = Note.Parse(Decode(await File.ReadAllBytesAsync(file)), id, File.GetLastWriteTimeUtc(file)); }
        catch (DecoderFallbackException e) { throw new IOException("메모 파일이 깨져 있습니다", e); }
        var notes = change(now);
        foreach (var n in notes)
        {
            await WriteAsync(FileOf(paths.Notes, n.Id), Utf8.GetBytes(n.Serialize()));
            Delete(paths.Drafts, n.Id);
        }
        return notes;
    });

    public Task WriteDraftAsync(Note note) => gate.RunAsync(() => WriteAsync(FileOf(paths.Drafts, note.Id), Utf8.GetBytes(note.Serialize())));

    public Task ClearDraftAsync(string id) => gate.RunAsync(() => { Delete(paths.Drafts, id); return Task.CompletedTask; });

    /// <summary>완전히 지운다. 보통은 <see cref="Note.DeletedAt"/> 을 적어 휴지통으로 보낸다.</summary>
    public Task DeleteAsync(string id) => gate.RunAsync(() =>
    {
        Delete(paths.Notes, id);
        Delete(paths.Drafts, id);
        return Task.CompletedTask;
    });

    private static void Delete(string folder, string id)
    {
        var file = FileOf(folder, id);
        if (File.Exists(file)) File.Delete(file);
    }

    /// <summary>ID 는 파일의 frontmatter 에서 오기도 한다 — 폴더 밖을 가리키면 거절한다.</summary>
    private static string FileOf(string folder, string id) =>
        NoteFiles.IsSafeName(id + ".md") ? Path.Combine(Directory.CreateDirectory(folder).FullName, id + ".md") : throw new ArgumentException("메모 ID 로 쓸 수 없는 이름입니다", nameof(id));

    private static async Task<IReadOnlyList<Note>> ReadAsync(string folder, CancellationToken ct)
    {
        var notes = new List<Note>();
        if (!Directory.Exists(folder)) return notes;
        foreach (var file in Directory.EnumerateFiles(folder, "*.md"))
        {
            var name = Path.GetFileName(file);
            if (name == MovedNotice || !NoteFiles.IsSafeName(name)) continue;
            try { notes.Add(Note.Parse(Decode(await File.ReadAllBytesAsync(file, ct)), name[..^3], File.GetLastWriteTimeUtc(file))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException) { /* 한 파일 때문에 목록 전체가 막히면 안 된다 */ }
        }
        return notes;
    }

    /// <summary>`File.ReadAllText` 는 앞 바이트를 보고 UTF-16 으로도 읽는다 — 메모는 언제나 UTF-8 이다.</summary>
    private static string Decode(byte[] bytes) => Utf8.GetString(bytes.AsSpan().StartsWith("\uFEFF"u8) ? bytes.AsSpan(3) : bytes);

    /// <summary>임시 파일에 쓴 뒤 바꿔 끼운다 — 쓰다가 꺼져도 있던 메모가 깨지지 않는다.</summary>
    internal static async Task WriteAsync(string file, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        await using (var s = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            await s.WriteAsync(bytes);
            s.Flush(flushToDisk: true);
        }
        File.Move(temp, file, overwrite: true);
    }
}

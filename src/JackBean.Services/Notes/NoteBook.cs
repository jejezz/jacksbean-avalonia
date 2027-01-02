using System.Text.RegularExpressions;
using JackBean.Domain.Notes;

namespace JackBean.Services.Notes;

/// <summary>
/// 이 PC 의 메모 목록과 그것을 고치는 일. 화면은 모두 이것을 읽고, 바뀌면 <see cref="Changed"/> 를 받는다.
/// 파일에 적은 뒤에만 목록을 바꾼다 — 저장하지 못하면 예외를 던지고 목록은 그대로다. 한 스레드(UI)에서 부른다.
/// </summary>
public sealed partial class NoteBook(NoteStore store, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _one = new(1, 1);   // 읽고 고쳐 쓰는 동안 다른 고치기가 끼어들지 않게
    private readonly Dictionary<string, Note> _notes = [], _drafts = [];

    public event Action? Changed;

    public DateTimeOffset Now => _time.GetLocalNow();

    public IReadOnlyCollection<Note> All => _notes.Values;

    public bool IsEmpty => _notes.Values.All(n => n.IsTrashed);

    public Note? Find(string id) => _notes.GetValueOrDefault(id);

    /// <summary>저장하지 않고 닫은 글. 없으면 null.</summary>
    public string? DraftOf(string id) => _drafts.GetValueOrDefault(id)?.Body;

    /// <summary>메모 칸에 쓰다 만 새 메모.</summary>
    public Note? NewDraft => _drafts.Values.Where(d => !_notes.ContainsKey(d.Id)).MaxBy(d => d.Updated);

    public Task LoadAsync() => ChangeAsync(async () =>
    {
        foreach (var n in await store.LoadAllAsync()) _notes[n.Id] = n;
        foreach (var d in await store.LoadDraftsAsync())
            if (_notes.GetValueOrDefault(d.Id)?.Body != d.Body) _drafts[d.Id] = d;
    });

    /// <summary>새 메모를 저장한다. 메모 칸에서는 쓰다 만 글(<see cref="NewDraft"/>)의 자리를 이어받고, 보드에서는(<paramref name="fromDraft"/> 거짓) 그 글을 건드리지 않는다.</summary>
    public async Task<Note> AddAsync(string body, DateTimeOffset? remindAt = null, bool fromDraft = true)
    {
        Note? added = null;
        await ChangeAsync(async () =>
        {
            var now = Now;
            added = new Note { Id = (fromDraft ? NewDraft?.Id : null) ?? Guid.NewGuid().ToString(), Created = now, Updated = now, Body = Clean(body).Trim(), RemindAt = remindAt };
            await SaveAsync(added);
        });
        return added!;
    }

    /// <summary>본문이 그대로면 고친 시각을 바꾸지 않는다 — 알람만 바꿔도 보드에서 자리가 옮겨지지 않는다(폰 앱과 같다).</summary>
    public Task EditAsync(string id, string body, DateTimeOffset? remindAt) => UpdateAsync(id, n =>
    {
        var text = Clean(body);
        return n with { Body = text, Updated = text == n.Body ? n.Updated : Now, RemindAt = remindAt };
    }, keepDraft: false);

    /// <summary>있던 메모의 끝에 이어 쓴다. 맨 앞으로 오고, 마지막 줄이 목록이면 같은 모양의 항목으로 붙는다. 알람은 새로 고른 때만 바꾼다.</summary>
    public Task JoinAsync(string id, string text, DateTimeOffset? remindAt = null) => ChangeAsync(async () =>
    {
        if (Find(id) is not { } note) return;
        var draft = _drafts.GetValueOrDefault(id);
        await SaveAsync(note with { Body = Joined(note.Body, text), Updated = Now, RemindAt = remindAt ?? note.RemindAt });
        if (draft == null) return;
        draft = draft with { Body = Joined(draft.Body, text) };   // 고치다 만 글에도 붙인다 — 나중에 그 글을 저장해도 이어 쓴 것이 남게
        await store.WriteDraftAsync(draft);
        _drafts[id] = draft;
    });

    /// <summary>글은 그대로 두고 방금 고친 것처럼 맨 앞으로 보낸다.</summary>
    public Task BringToFrontAsync(string id) => UpdateAsync(id, n => n with { Updated = Now });

    public Task AddKeywordAsync(string id, string keyword) => UpdateAsync(id, n => NoteKeywords.Add(n, keyword));

    public Task RemoveKeywordAsync(string id, string keyword) => UpdateAsync(id, n => NoteKeywords.Remove(n, keyword));

    public Task ToggleBookmarkAsync(string id) => UpdateAsync(id, n => n with { Bookmarked = !n.Bookmarked });

    public Task SetAlarmAsync(string id, DateTimeOffset? at) => UpdateAsync(id, n => n with { RemindAt = at });

    /// <summary>휴지통으로 옮긴다. 파일은 남고 표시만 붙는다.</summary>
    public Task TrashAsync(string id) => UpdateAsync(id, n => n with { DeletedAt = Now }, keepDraft: false);

    public Task RestoreAsync(string id) => UpdateAsync(id, n => n with { DeletedAt = null });

    /// <summary>쓰던 글을 저장하지 않은 채 남긴다. 저장된 글과 같거나 비었으면 남긴 것을 지운다.</summary>
    public async Task KeepDraftAsync(string? id, string body)
    {
        await _one.WaitAsync();
        try
        {
            var text = Clean(body);
            var saved = id == null ? null : Find(id);
            var draft = id == null ? NewDraft : _drafts.GetValueOrDefault(id);
            if (text == saved?.Body || text.Trim().Length == 0)
            {
                if (draft == null) return;
                await store.ClearDraftAsync(draft.Id);
                _drafts.Remove(draft.Id);
                return;
            }
            if (draft?.Body == text) return;
            var now = Now;
            var basis = saved ?? draft ?? new Note { Id = Guid.NewGuid().ToString(), Created = now, Updated = now, Body = "" };
            var next = basis with { Body = text, Updated = now };
            await store.WriteDraftAsync(next);
            _drafts[next.Id] = next;
        }
        finally { _one.Release(); }
    }

    /// <summary>울려야 할 알람, 이른 것부터. 앱이 꺼진 사이에 지난 것도 들어 있다.</summary>
    public IReadOnlyList<Note> DueAlarms() => [.. Alarms().Where(n => n.RemindAt <= Now)];

    /// <summary>다음에 울릴 알람.</summary>
    public Note? NextAlarm() => Alarms().FirstOrDefault(n => n.RemindAt > Now);

    private IEnumerable<Note> Alarms() => _notes.Values.Where(n => !n.IsTrashed && n.RemindAt != null).OrderBy(n => n.RemindAt);

    private Task UpdateAsync(string id, Func<Note, Note> change, bool keepDraft = true) => ChangeAsync(async () =>
    {
        if (Find(id) is not { } note) return;
        var draft = keepDraft ? _drafts.GetValueOrDefault(id) : null;
        await SaveAsync(change(note));
        if (draft == null) return;
        await store.WriteDraftAsync(draft);   // 저장은 초안을 지운다 — 글을 고친 것이 아니면 되살린다
        _drafts[id] = draft;
    });

    private async Task SaveAsync(Note note)
    {
        await store.SaveAsync(note);
        _notes[note.Id] = note;
        _drafts.Remove(note.Id);
    }

    private async Task ChangeAsync(Func<Task> change)
    {
        await _one.WaitAsync();
        try { await change(); }
        finally { _one.Release(); }
        Changed?.Invoke();
    }

    private static string Joined(string body, string text)
    {
        var (head, lines) = (body.TrimEnd(), Clean(text).Trim().Split('\n'));
        var mark = ListMark().Match(head[(head.LastIndexOf('\n') + 1)..]);
        var start = !mark.Success ? "" : mark.Groups[2].Success ? $"{mark.Groups[1].Value} [ ] " : $"{mark.Groups[1].Value} ";
        return head + (head.Length > 0 ? "\n" : "") + string.Join('\n', lines.Select(l => l.Trim().Length == 0 || ListMark().IsMatch(l) ? l : start + l));
    }

    [GeneratedRegex(@"^(\s*[-*+])\s+(\[[ xX]\]\s+)?")] private static partial Regex ListMark();

    /// <summary>Windows 의 입력칸은 줄바꿈으로 CRLF 를 넣는다.</summary>
    private static string Clean(string body) => body.Replace("\r\n", "\n").Replace('\r', '\n');
}

using JackBean.Domain.Notes;
using JackBean.Services.Notes;

namespace JackBean.Services.Tests;

public sealed class NoteBookTests : IDisposable
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value = new(2026, 10, 14, 1, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Value;
    }

    private readonly string _home = Directory.CreateTempSubdirectory("jb-book-").FullName;
    private readonly Clock _clock = new();
    private readonly NoteBook _book;

    public NoteBookTests() => _book = Open();
    public void Dispose() => Directory.Delete(_home, recursive: true);

    private NotesPaths Paths => NotesPaths.In(_home);
    private NoteBook Open() => new(new NoteStore(Paths, new NoteGate()), _clock);
    private async Task<NoteBook> Reopened() { var b = Open(); await b.LoadAsync(); return b; }

    [Fact]
    public async Task 저장한_메모는_다시_열어도_있다()
    {
        var changes = 0;
        _book.Changed += () => changes++;
        var n = await _book.AddAsync("  장보기\r\n우유 \n", _clock.Value.AddHours(1));
        Assert.Equal(("장보기\n우유", 1), (n.Body, changes));
        var back = (await Reopened()).Find(n.Id)!;
        Assert.Equal((n.Body, n.Created, n.RemindAt), (back.Body, back.Created, back.RemindAt));
    }

    [Fact]
    public async Task 글을_고칠_때만_고친_시각이_바뀐다()
    {
        var n = await _book.AddAsync("글");
        _clock.Value += TimeSpan.FromHours(1);
        await _book.ToggleBookmarkAsync(n.Id);
        await _book.EditAsync(n.Id, "글", _clock.Value.AddHours(1));
        Assert.Equal((n.Updated, true), (_book.Find(n.Id)!.Updated, _book.Find(n.Id)!.Bookmarked));
        await _book.EditAsync(n.Id, "고친 글", null);
        Assert.Equal((_clock.Value, (DateTimeOffset?)null), (_book.Find(n.Id)!.Updated, _book.Find(n.Id)!.RemindAt));
    }

    [Fact]
    public async Task 이어_쓰면_맨_앞으로_오고_목록이면_항목으로_붙는다()
    {
        var at = _clock.Value.AddDays(1);
        var list = await _book.AddAsync("장보기\n- [x] 우유", at);
        var plain = await _book.AddAsync("회의");
        await _book.KeepDraftAsync(list.Id, "장보기 고치는 중");
        _clock.Value += TimeSpan.FromHours(1);
        await _book.JoinAsync(list.Id, " 달걀\r\n- [ ] 빵 ");
        await _book.JoinAsync(plain.Id, "자료", _clock.Value);
        var book = await Reopened();
        Assert.Equal(("장보기\n- [x] 우유\n- [ ] 달걀\n- [ ] 빵", _clock.Value, (DateTimeOffset?)at), (book.Find(list.Id)!.Body, book.Find(list.Id)!.Updated, book.Find(list.Id)!.RemindAt));
        Assert.Equal("장보기 고치는 중\n달걀\n- [ ] 빵", book.DraftOf(list.Id));
        Assert.Equal(("회의\n자료", (DateTimeOffset?)_clock.Value), (book.Find(plain.Id)!.Body, book.Find(plain.Id)!.RemindAt));
    }

    [Fact]
    public async Task 키워드를_고쳐도_자리는_그대로이고_맨_앞으로는_시각만_바꾼다()
    {
        var n = await _book.AddAsync("장보기 목록");
        _clock.Value += TimeSpan.FromHours(1);
        await _book.AddKeywordAsync(n.Id, "마트");
        await _book.RemoveKeywordAsync(n.Id, "목록");
        var back = (await Reopened()).Find(n.Id)!;
        Assert.Equal((n.Updated, "장보기,마트"), (back.Updated, string.Join(",", NoteKeywords.Of(back))));
        await _book.BringToFrontAsync(n.Id);
        Assert.Equal((_clock.Value, n.Body), (_book.Find(n.Id)!.Updated, _book.Find(n.Id)!.Body));
    }

    [Fact]
    public async Task 보드에서_저장해도_메모_칸에_쓰다_만_글은_남는다()
    {
        await _book.KeepDraftAsync(null, "쓰다 만 글");
        await _book.AddAsync("보드에서", fromDraft: false);
        Assert.Equal("쓰다 만 글", (await Reopened()).NewDraft?.Body);
    }

    [Fact]
    public async Task 겹쳐_불러도_앞의_변경을_잃지_않는다()
    {
        var n = await _book.AddAsync("글");
        await Task.WhenAll(_book.ToggleBookmarkAsync(n.Id), _book.SetAlarmAsync(n.Id, _clock.Value), _book.EditAsync(n.Id, "새 글", _clock.Value));
        var back = (await Reopened()).Find(n.Id)!;
        Assert.Equal((true, "새 글", (DateTimeOffset?)_clock.Value), (back.Bookmarked, back.Body, back.RemindAt));
    }

    [Fact]
    public async Task 휴지통으로_옮기면_알람이_울리지_않고_되살릴_수_있다()
    {
        var n = await _book.AddAsync("글", _clock.Value);
        Assert.Equal(n.Id, Assert.Single(_book.DueAlarms()).Id);
        await _book.TrashAsync(n.Id);
        Assert.Empty(_book.DueAlarms());
        Assert.True(_book.IsEmpty);
        await _book.RestoreAsync(n.Id);
        Assert.Single((await Reopened()).DueAlarms());
    }

    [Fact]
    public async Task 알람은_이른_것부터이고_다음_알람은_아직_오지_않은_것이다()
    {
        await _book.AddAsync("나중", _clock.Value.AddHours(3));
        await _book.AddAsync("다음", _clock.Value.AddHours(1));
        await _book.AddAsync("지남", _clock.Value.AddHours(-1));
        Assert.Equal("다음", _book.NextAlarm()!.Body);
        Assert.Equal("지남", Assert.Single(_book.DueAlarms()).Body);
        _clock.Value += TimeSpan.FromHours(3);
        Assert.Equal(["지남", "다음", "나중"], _book.DueAlarms().Select(n => n.Body));
        Assert.Null(_book.NextAlarm());
    }

    [Fact]
    public async Task 쓰다_만_새_메모는_남아_있다가_저장하면_사라진다()
    {
        await _book.KeepDraftAsync(null, "쓰다 만");
        await _book.KeepDraftAsync(null, "쓰다 만 글");
        var again = await Reopened();
        Assert.Equal("쓰다 만 글", again.NewDraft!.Body);
        Assert.Empty(again.All);   // 보드에는 보이지 않는다
        await again.AddAsync("다 쓴 글");
        Assert.Null(again.NewDraft);
        Assert.Null((await Reopened()).NewDraft);
        await again.KeepDraftAsync(null, "또");
        await again.KeepDraftAsync(null, " ");
        Assert.Null((await Reopened()).NewDraft);
    }

    [Fact]
    public async Task 고치다_만_글은_북마크해도_남고_저장본과_같아지면_지운다()
    {
        var n = await _book.AddAsync("글");
        await _book.KeepDraftAsync(n.Id, "고치는 중");
        await _book.ToggleBookmarkAsync(n.Id);
        var again = await Reopened();
        Assert.Equal(("글", "고치는 중"), (again.Find(n.Id)!.Body, again.DraftOf(n.Id)));
        Assert.Null(again.NewDraft);
        await again.KeepDraftAsync(n.Id, "글");
        Assert.Null((await Reopened()).DraftOf(n.Id));
    }

    [Fact]
    public async Task 저장하지_못하면_알리고_목록은_그대로다()
    {
        var n = await _book.AddAsync("글");
        Directory.Delete(Paths.Notes, recursive: true);
        File.WriteAllText(Paths.Notes, "폴더 자리에 파일");
        await Assert.ThrowsAnyAsync<IOException>(() => _book.EditAsync(n.Id, "새 글", null));
        await Assert.ThrowsAnyAsync<IOException>(() => _book.AddAsync("또"));
        Assert.Equal("글", Assert.Single(_book.All).Body);
    }
}

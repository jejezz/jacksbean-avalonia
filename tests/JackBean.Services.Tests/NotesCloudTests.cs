using JackBean.Domain.Notes;
using JackBean.Domain.Settings;
using JackBean.Services.GitHub;
using JackBean.Services.Google;
using JackBean.Services.Notes;

namespace JackBean.Services.Tests;

/// <summary>로그인·메모 목록·동기화를 이은 것. 로그인 자체(브라우저)는 <see cref="GoogleAuth"/> 의 시험이 본다.</summary>
public sealed class NotesCloudTests : IDisposable
{
    private sealed class Pc : IDisposable
    {
        private readonly string _home = Directory.CreateTempSubdirectory("jb-cloud-").FullName;
        public readonly SettingsController Settings = new(new Memory());
        public readonly NoteBook Book;
        public readonly NotesCloud Cloud;
        public readonly NoteStore Store;

        public Pc(FakeNotesDrive drive, bool signedIn = true)
        {
            var (paths, gate, tokens) = (NotesPaths.In(Path.Combine(_home, "JacksBean")), new NoteGate(), new MemoryTokenStore());
            if (signedIn)
            {
                tokens.Write("refresh");
                Settings.Update(s => s with { MemoSyncAccount = "me" });
            }
            Store = new NoteStore(paths, gate);
            Book = new NoteBook(Store);
            Cloud = new NotesCloud(Settings, tokens, paths, gate, Book, new GoogleClient("id", "secret"), "0.12.0", drive);
        }

        public string NotesHub => Path.Combine(_home, "Notes2Hub");
        public async Task Ok() => Assert.Null((await Cloud.SyncAsync()).Error);

        public void Dispose()
        {
            Cloud.Dispose();
            Settings.Dispose();
            Directory.Delete(_home, recursive: true);
        }
    }

    private sealed class Memory : ISettingsRepository
    {
        private AppSettings _value = new();
        public AppSettings Load() => _value;
        public void Save(AppSettings settings) => _value = settings;
    }

    private readonly FakeNotesDrive _drive = new();
    private readonly Pc _a, _b;

    public NotesCloudTests() => (_a, _b) = (new Pc(_drive), new Pc(_drive));
    public void Dispose() { _a.Dispose(); _b.Dispose(); }

    private async Task<Note> Shared(string body)
    {
        var n = await _a.Book.AddAsync(body);
        await _a.Ok();
        await _b.Ok();
        return n;
    }

    [Fact]
    public async Task 받은_메모가_목록에_바로_보이고_지운_것은_사라진다()
    {
        var n = await Shared("장보기");
        Assert.Equal("장보기", _b.Book.Find(n.Id)!.Body);
        Assert.NotNull(_b.Settings.Value.MemoSyncLastAt);
        await _b.Book.EditAsync(n.Id, "장보기 둘", null);
        Assert.Equal((0, 1), (await _a.Cloud.PendingAsync(), await _b.Cloud.PendingAsync()));
        await _b.Ok();
        await _a.Ok();
        Assert.Equal("장보기 둘", _a.Book.Find(n.Id)!.Body);
        await _a.Store.DeleteAsync(n.Id);
        await _a.Ok();
        await _b.Ok();
        Assert.Null(_b.Book.Find(n.Id));
    }

    [Fact]
    public async Task 화면의_옛_글로_북마크해도_방금_받은_글을_덮지_않는다()
    {
        var n = await Shared("글");
        await _a.Store.SaveAsync(n with { Body = "받은 글" });   // 동기화가 파일을 바꿨고 목록은 아직 옛 글이다
        await _a.Book.ToggleBookmarkAsync(n.Id);
        Assert.Equal(("받은 글", true), (_a.Book.Find(n.Id)!.Body, _a.Book.Find(n.Id)!.Bookmarked));
    }

    [Fact]
    public async Task 고치는_사이에_다른_글을_받으면_충돌_사본으로_남긴다()
    {
        var n = await Shared("글");
        await _a.Store.SaveAsync(n with { Body = "받은 글" });
        await _a.Book.EditAsync(n.Id, "내가 고친 글", null, n);
        Assert.Equal("내가 고친 글", _a.Book.Find(n.Id)!.Body);
        var copy = Assert.Single(_a.Book.All, x => x.Id != n.Id);
        Assert.StartsWith("받은 글", copy.Body);
        Assert.True(copy.IsConflictCopy);
    }

    [Fact]
    public async Task 고치는_사이에_받아도_알람만_바꿨으면_받은_글을_둔다()
    {
        var n = await Shared("글");
        var at = DateTimeOffset.Now.AddHours(1);
        await _a.Store.SaveAsync(n with { Body = "받은 글" });
        await _a.Book.EditAsync(n.Id, "글", at, n);
        Assert.Equal(("받은 글", (DateTimeOffset?)at), (Assert.Single(_a.Book.All).Body, _a.Book.Find(n.Id)!.RemindAt));
    }

    [Fact]
    public async Task 고치는_사이에_지워졌으면_저장한_글은_살고_이어_쓰기는_알린다()
    {
        var n = await Shared("글");
        await _a.Store.DeleteAsync(n.Id);
        await Assert.ThrowsAsync<IOException>(() => _a.Book.JoinAsync(n.Id, "더"));
        Assert.Null(_a.Book.Find(n.Id));
        await _a.Book.EditAsync(n.Id, "고친 글", null, n);
        Assert.Equal("고친 글", (await _a.Store.LoadAllAsync()).Single().Body);
    }

    [Fact]
    public async Task 로그아웃해도_이_PC_의_메모는_지워지지_않는다()
    {
        var n = await Shared("글");
        _a.Cloud.SignOut();
        Assert.False(_a.Cloud.LoggedIn);
        Assert.Equal(0, await _a.Cloud.PendingAsync());
        Assert.True((await _a.Cloud.SyncAsync()).AuthFailed);
        Assert.NotNull(_a.Book.Find(n.Id));
    }

    [Fact]
    public async Task 연결이_끊기면_메모는_그대로이고_다음에_이어서_올린다()
    {
        await _a.Book.AddAsync("글");
        _drive.Offline = true;
        var r = await _a.Cloud.SyncAsync();
        Assert.True(r.Offline);
        Assert.False(_a.Cloud.NeedsReauth);
        Assert.Null(_a.Settings.Value.MemoSyncLastAt);
        _drive.Offline = false;
        await _a.Ok();
        Assert.Single(_drive.Notes);
    }

    [Fact]
    public async Task 이_PC_의_Notes2Hub_메모를_가져오면_목록에_보인다()
    {
        Assert.False(_a.Cloud.CanImport);
        await new NoteStore(new NotesPaths(_a.NotesHub), new NoteGate()).SaveAsync(new Note { Id = "n1", Created = DateTimeOffset.Now, Updated = DateTimeOffset.Now, Body = "옛 메모" });
        Assert.True(_a.Cloud.CanImport);
        Assert.Equal(1, (await _a.Cloud.ImportAsync()).Notes);
        Assert.Equal("옛 메모", _a.Book.Find("n1")!.Body);
        Assert.False(_a.Cloud.CanImport);
    }
}

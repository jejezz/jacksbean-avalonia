using JackBean.Domain.Notes;
using JackBean.Domain.Pet;
using JackBean.Domain.Window;

namespace JackBean.Domain.Tests;

public sealed class NoteBoardTests
{
    private static DateTimeOffset Local(int day, int hour, int minute = 0) => new(new DateTime(2026, 10, day, hour, minute, 0, DateTimeKind.Local));
    private static readonly DateTimeOffset Now = Local(14, 10);

    private static Note N(string id, DateTimeOffset updated, string body = "글") => new() { Id = id, Created = updated, Updated = updated, Body = body };

    [Fact]
    public void 북마크가_맨_위이고_나머지는_고친_날로_묶는다()
    {
        Note[] notes =
        [
            N("old", Local(7, 10)), N("week", Local(8, 23)), N("yesterday", Local(13, 0)), N("today", Local(14, 0)), N("newer", Local(14, 9)),
            N("future", Local(15, 9)), N("marked", Local(1, 1)) with { Bookmarked = true }, N("gone", Now) with { DeletedAt = Now },
        ];
        Assert.Equal(["Bookmarks:marked", "Today:future,newer,today", "Yesterday:yesterday", "ThisWeek:week", "Earlier:old"],
            NoteBoard.Arrange(notes, "", Now).Select(g => $"{g.Group}:{string.Join(',', g.Notes.Select(n => n.Id))}"));
    }

    [Fact]
    public void 찾으면_맞는_것만_남고_빈_묶음은_없다()
    {
        Note[] notes = [N("a", Now, "장보기\n우유"), N("b", Local(1, 1), "회의")];
        var found = Assert.Single(NoteBoard.Arrange(notes, " 우유 ", Now));
        Assert.Equal("a", Assert.Single(found.Notes).Id);
        Assert.Empty(NoteBoard.Arrange(notes, "없는 말", Now));
    }

    [Fact]
    public void 카드는_줄바꿈과_체크_표시를_살린다() =>
        Assert.Equal(["☑ 운동", "☐ 책 읽기"], N("a", Now, "# 목표\n\n- [x] 운동\n![그림](../assets/a.png)\n- [ ] **책** 읽기\n- [ ] 셋째").Preview(2));

    [Fact]
    public void 알람은_저장하는_때부터_세고_지난_저녁은_고를_수_없다()
    {
        Assert.Equal([AlarmChoice.None, AlarmChoice.InAnHour, AlarmChoice.ThisEvening, AlarmChoice.TomorrowMorning], NoteAlarms.Choices(Now, false));
        Assert.Equal([AlarmChoice.Keep, AlarmChoice.None, AlarmChoice.InAnHour, AlarmChoice.TomorrowMorning], NoteAlarms.Choices(Local(14, 18), true));
        Assert.Equal(Local(14, 11), NoteAlarms.Resolve(AlarmChoice.InAnHour, Now, null));
        Assert.Equal(Local(14, 18), NoteAlarms.Resolve(AlarmChoice.ThisEvening, Now, null));
        Assert.Equal(Local(15, 9), NoteAlarms.Resolve(AlarmChoice.TomorrowMorning, Now, null));
        Assert.Equal(Local(20, 1), NoteAlarms.Resolve(AlarmChoice.Keep, Now, Local(20, 1)));
        Assert.Null(NoteAlarms.Resolve(AlarmChoice.None, Now, Local(20, 1)));
    }

    private static readonly RectD Work = new(0, 0, 1000, 800);

    [Theory]
    [InlineData(800, 700, 500, 560)]    // 오른쪽에 있으면 왼쪽에, 아래 끝을 맞춰
    [InlineData(100, 700, 200, 560)]    // 왼쪽에 있으면 오른쪽에
    [InlineData(800, 20, 500, 0)]       // 위로 넘치면 화면 안으로
    public void 메모_칸은_화면_가운데_쪽_옆에_선다(double left, double top, double x, double y) =>
        Assert.Equal((x, y), SidePlacement.Beside(new RectD(left, top, 100, 100), Work, 300, 240));

    [Fact]
    public void 자리가_모자라면_반대쪽이나_화면_안으로_민다()
    {
        Assert.Equal(600, SidePlacement.Beside(new RectD(500, 0, 100, 100), new RectD(300, 0, 700, 800), 300, 100).X);   // 가운데 왼쪽, 왼쪽은 모자람
        Assert.Equal(0, SidePlacement.Beside(new RectD(200, 0, 100, 100), new RectD(0, 0, 500, 800), 450, 100).X);
    }

    private static bool Rub(PetRub rub, double step, params double[] xs)
    {
        var t = 0.0;
        return xs.Select(x => rub.Move(x, t += step)).ToList().Contains(true);
    }

    [Fact]
    public void 좌우로_문지르면_쓰다듬기이고_지나가거나_느리거나_떨리는_것은_아니다()
    {
        Assert.True(Rub(new PetRub(), 0.1, 0, 20, 0, 20, 0));
        Assert.False(Rub(new PetRub(), 0.1, 0, 20, 40, 60, 80, 100));
        Assert.False(Rub(new PetRub(), 1, 0, 20, 0, 20, 0, 20, 0));
        Assert.False(Rub(new PetRub(), 0.1, 0, 10, 7, 10, 7, 10, 7, 10));
    }
}

using JackBean.Domain.Notes;
using JackBean.Domain.Theme;

namespace JackBean.Domain.Tests;

public sealed class NoteKeywordsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 1, 0, 0, TimeSpan.Zero);
    private static Note N(string body, string id = "a", int days = 0) => new() { Id = id, Created = Now, Updated = Now.AddDays(-days), Body = body };
    private static string K(Note n) => string.Join(",", NoteKeywords.Of(n));

    [Theory]
    [InlineData("여행 준비물", "여행,준비물")]
    [InlineData("치과 전화하기\n정기 검진 예약", "치과,전화,정기")]
    [InlineData("고양이 병원", "고양이,병원")]                         // "이"는 조사로 보지 않는다
    [InlineData("제주도에서 카페를 찾기", "제주도,카페,찾기")]
    [InlineData("다음 회의는 화요일로 옮깁니다", "회의,화요일로")]       // 흔한 말과 문장 끝은 뺀다
    [InlineData("장보기\n- [ ] 우유\n- [x] 달걀\n- [ ] 우유 하나 더", "장보기,우유,달걀")]   // 본문은 자주 나온 것부터
    [InlineData("# The Docker setup\nhttps://example.com/abc 포트 8080", "Docker,setup,포트")]
    [InlineData("3회 12 ㅋ", "")]
    [InlineData("", "")]
    public void 글에서_키워드를_뽑는다(string body, string expected) => Assert.Equal(expected, K(N(body)));

    [Fact]
    public void 더하고_뺀_것은_머리말에_남고_글을_고쳐도_지켜진다()
    {
        var n = NoteKeywords.Remove(NoteKeywords.Add(N("장보기 목록") with { Extra = ["color: red"] }, " #마트, 이마트 "), "목록");
        Assert.Equal("장보기,마트 이마트", K(n));
        Assert.Equal(["color: red", "keywords: 마트 이마트", "keywords_hidden: 목록"], n.Extra);
        var back = Note.Parse(n.Serialize(), "x", Now);
        Assert.Equal(n.Serialize(), back.Serialize());
        Assert.Equal("과일,장보기,마트 이마트", K(back with { Body = "과일 장보기 목록" }));   // 저절로 붙는 것만 따라 바뀐다
    }

    [Fact]
    public void 뺀_것을_다시_더하거나_더한_것을_빼면_적은_줄도_사라진다()
    {
        var n = N("장보기 목록");
        Assert.Empty(NoteKeywords.Add(NoteKeywords.Remove(n, "목록"), "목록").Extra);
        Assert.Empty(NoteKeywords.Remove(NoteKeywords.Add(n, "마트"), "마트").Extra);
        Assert.Same(n, NoteKeywords.Add(n, "장보기"));
        Assert.Same(n, NoteKeywords.Add(n, " , "));
        Assert.Equal("둘째,셋째", K(NoteKeywords.Remove(N("첫째 둘째 셋째 넷째"), "첫째")));   // 뺀 자리를 다른 말이 채우지 않는다
    }

    [Fact]
    public void 적는_동안_비슷한_메모를_찾는다()
    {
        Note[] notes =
        [
            N("여행 준비물\n충전기, 우산", "pack", 12), N("제주 여행 맛집", "jeju", 60), N("회의\n여행 이야기", "meet"), N("장보기\n우유", "shop", 4),
            N("여행 사진", "gone") with { DeletedAt = Now },
        ];
        string Find(string text) => string.Join(",", NoteKeywords.Similar(notes, text, 2).Select(n => n.Id));
        Assert.Equal("meet,pack", Find("여행 챙길 것"));   // 셋 다 키워드가 "여행" — 최근 것부터
        Assert.Equal("pack,meet", Find("여행이 즐거운 준비물"));
        Assert.Equal("", Find("마트 살 것"));
        Assert.Equal("shop", string.Join(",", NoteKeywords.Similar([NoteKeywords.Add(notes[3], "마트")], "마트 살 것", 2).Select(n => n.Id)));
        Assert.Equal("", Find("오늘 다음 메모"));
        Assert.Equal("", string.Join(",", NoteKeywords.Similar([N("가 나 다\n하나 둘째 셋째 넷째 우산")], "우산", 2).Select(n => n.Id)));   // 본문에 한 번 나온 것은 우연
    }

    [Fact]
    public void 찾기는_한_글자나_글_그대로도_찾고_키워드로_모은다()
    {
        Note[] notes = [N("장보기\n우유 둘", "shop", 4), N("회의 메모\n우유 회사", "meet", 1), N("여행", "trip")];
        string Ids(IEnumerable<Note> found) => string.Join(",", found.Select(n => n.Id));
        Assert.Equal("shop", Ids(NoteKeywords.Search(notes, "둘")));
        Assert.Equal("meet,shop", Ids(NoteKeywords.Search(notes, "우유")));
        Assert.Equal("shop,meet", Ids(NoteKeywords.Search(notes, "우유 장보기")));
        Assert.Empty(NoteKeywords.Search(notes, "없는말"));
        Assert.Empty(NoteKeywords.Search(notes, "  "));
        Assert.Equal("meet,shop", Ids(NoteKeywords.With(notes, "우유")));
        Assert.Equal([("우유", 2), ("여행", 1)], NoteKeywords.Top(notes, 2));
    }

    [Fact]
    public void 나이_색은_모든_색_구성에서_또렷하다()
    {
        foreach (var dark in new[] { false, true })
            for (var age = 0; age < AgeColors.Count; age++)
            {
                Assert.True(Contrast(AgeColors.Chip(age, dark), AgeColors.OnChip(dark)) >= 7);
                foreach (var palette in Enum.GetValues<ColorPalette>())
                    Assert.True(Contrast(AgeColors.Paw(age, dark), AppColors.For(palette, dark).Surface) >= 3, $"{palette} {dark} {age}");
            }
    }

    private static double Contrast(uint a, uint b)
    {
        static double Part(uint c) { var x = (c & 255) / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        static double Light(uint c) => 0.2126 * Part(c >> 16) + 0.7152 * Part(c >> 8) + 0.0722 * Part(c);
        var (x, y) = (Light(a), Light(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}

using System.Text.RegularExpressions;

namespace JackBean.Domain.Notes;

/// <summary>
/// 메모의 키워드와 비슷한 메모 찾기. 키워드는 글에서 저절로 뽑고(제목 먼저, 세 개까지), 사람이 더하거나 뺀 것만 메모 파일의 머리말에 적는다 —
/// 글을 고치면 저절로 붙는 것은 따라 바뀐다. 폰 앱은 이 두 줄을 모르지만 <see cref="Note.Extra"/> 로 그대로 지킨다.
/// 낱말이 같아야 찾는다(뜻이 비슷한 말은 모른다). 조사는 받침을 보고 확실한 것만 뗀다: "고양이"의 "이"는 떼지 않는다.
/// </summary>
public static partial class NoteKeywords
{
    private const string AddedKey = "keywords", HiddenKey = "keywords_hidden";
    private const int Auto = 3, MaxLength = 20;
    private static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

    private static readonly HashSet<string> Common = new(Same)
    {
        "메모", "오늘", "내일", "어제", "이번", "다음", "지난", "이번주", "다음주", "그리고", "그래서", "하지만", "정말", "아주", "매우", "너무", "조금", "많이", "다시", "모두", "함께", "위해", "대한", "대해",
        "있는", "없는", "하는", "되는", "같은", "있음", "없음", "해야", "하기", "할것", "이것", "그것", "저것", "여기", "거기", "우리", "나의", "내가", "경우", "때문", "정도", "사이", "이후", "이전", "까지", "부터",
        "the", "and", "for", "with", "from", "that", "this", "these", "those", "are", "was", "were", "will", "have", "has", "had", "not", "but", "you", "your", "our", "its", "to", "of", "in", "on", "at", "by", "is", "it", "be", "an", "or", "as", "my", "we", "me", "do", "if", "so", "up", "todo", "memo", "note", "about", "into",
    };

    private static readonly string[] Particles = ["에서는", "까지만", "에서", "으로", "에게", "까지", "부터", "하고", "처럼", "보다"];

    /// <summary>보드에 보일 키워드: 저절로 붙은 것에서 뺀 것을 지우고, 사람이 더한 것을 뒤에 붙인다.</summary>
    public static IReadOnlyList<string> Of(Note note)
    {
        var hidden = Read(note, HiddenKey);
        return [.. FromText(note).Where(k => !hidden.Contains(k, Same)).Concat(Read(note, AddedKey)).Distinct(Same)];
    }

    public static Note Add(Note note, string keyword)
    {
        var k = Clean(keyword);
        if (k.Length == 0 || Of(note).Contains(k, Same)) return note;
        var n = Write(note, HiddenKey, [.. Read(note, HiddenKey).Where(h => !Same.Equals(h, k))]);
        return Of(n).Contains(k, Same) ? n : Write(n, AddedKey, [.. Read(n, AddedKey), k]);
    }

    public static Note Remove(Note note, string keyword)
    {
        var n = Write(note, AddedKey, [.. Read(note, AddedKey).Where(a => !Same.Equals(a, keyword))]);
        return Of(n).Contains(keyword, Same) ? Write(n, HiddenKey, [.. Read(n, HiddenKey), Clean(keyword)]) : n;
    }

    /// <summary>여러 메모에 쓰인 것부터, 같으면 최근 메모의 것부터.</summary>
    public static IReadOnlyList<(string Keyword, int Count)> Top(IEnumerable<Note> notes, int max) =>
        [.. notes.Where(n => !n.IsTrashed).OrderByDescending(n => n.Updated).SelectMany(Of)
            .GroupBy(k => k, Same).OrderByDescending(g => g.Count()).Take(max).Select(g => (g.Key, g.Count()))];

    public static IReadOnlyList<Note> With(IEnumerable<Note> notes, string keyword) =>
        [.. notes.Where(n => !n.IsTrashed && Of(n).Contains(keyword, Same)).OrderByDescending(n => n.Updated)];

    /// <summary>찾기: 적은 말 그대로 들어 있거나 낱말이 하나라도 겹치는 메모, 많이 겹치는 것부터.</summary>
    public static IReadOnlyList<Note> Search(IEnumerable<Note> notes, string query)
    {
        var q = query.Trim();
        return q.Length == 0 ? [] : Ranked(notes, q, n => n.Matches(q) || Of(n).Any(k => k.Contains(q, StringComparison.OrdinalIgnoreCase)) ? 100 : 0, 1);
    }

    /// <summary>적는 동안 먼저 보여 줄 비슷한 메모. 본문의 낱말 하나만 겹친 것은 우연일 때가 많아 뺀다.</summary>
    public static IReadOnlyList<Note> Similar(IEnumerable<Note> notes, string text, int max) => [.. Ranked(notes, text, _ => 0, 2).Take(max)];

    private static List<Note> Ranked(IEnumerable<Note> notes, string text, Func<Note, int> bonus, int least)
    {
        var words = QueryWords(text);
        return [.. notes.Where(n => !n.IsTrashed).Select(n => (Note: n, Score: bonus(n) + Score(n, words))).Where(x => x.Score >= least)
            .OrderByDescending(x => x.Score).ThenByDescending(x => x.Note.Updated).Select(x => x.Note)];
    }

    private static int Score(Note note, List<string[]> words)
    {
        if (words.Count == 0) return 0;
        var head = note.Title + "\n" + string.Join('\n', Of(note));
        return words.Sum(forms => forms.Any(f => head.Contains(f, StringComparison.OrdinalIgnoreCase)) ? 3 : forms.Any(f => note.Body.Contains(f, StringComparison.OrdinalIgnoreCase)) ? 1 : 0);
    }

    /// <summary>찾을 낱말마다 그대로인 모양과 조사를 뗀 모양. 보이는 키워드와 달리 넉넉히 뗀다("여행이" → "여행").</summary>
    private static List<string[]> QueryWords(string text) =>
        [.. Tokens(text).Where(t => t.Length >= 2 && !Common.Contains(t)).Distinct(Same).Take(40).Select(t =>
        {
            var loose = t.Length >= 3 && "을를은는이가에의로도만과와".Contains(t[^1]) ? t[..^1] : t;
            return new[] { t, Trimmed(t), loose }.Where(f => f.Length >= 2 && !Common.Contains(f)).Distinct(Same).ToArray();
        })];

    private static IEnumerable<string> FromText(Note note)
    {
        var lines = note.PlainText().ToList();
        if (lines.Count == 0) return [];
        var title = Words(lines[0]).Distinct(Same);
        var body = lines.Skip(1).Take(200).SelectMany(Words).GroupBy(w => w, Same).OrderByDescending(g => g.Count()).Select(g => g.Key);
        return title.Concat(body).Distinct(Same).Take(Auto);
    }

    private static IEnumerable<string> Words(string line) =>
        Tokens(line).Where(t => !char.IsDigit(t[0]) && !Sentence().IsMatch(t)).Select(Trimmed).Where(t => t.Length is >= 2 and <= MaxLength && !Common.Contains(t));

    private static IEnumerable<string> Tokens(string text) => Token().Matches(Url().Replace(text, " ")).Select(m => m.Value);

    private static string Trimmed(string word)
    {
        if (!Hangul(word[^1])) return word;
        foreach (var p in Particles)
            if (word.Length > p.Length && word.EndsWith(p, StringComparison.Ordinal)) return word[..^p.Length];
        if (word.Length >= 4 && word.EndsWith("하기", StringComparison.Ordinal)) return word[..^2];
        if (word.Length < 3) return word;
        var closed = Hangul(word[^2]) && (word[^2] - '가') % 28 != 0;
        return word[^1] switch { '을' or '은' when closed => word[..^1], '를' or '는' when !closed => word[..^1], '에' => word[..^1], _ => word };
    }

    private static bool Hangul(char c) => c is >= '가' and <= '힣';

    private static string Clean(string keyword)
    {
        var k = Blank().Replace(keyword.Replace(',', ' '), " ").Trim().TrimStart('#').Trim();
        return k.Length <= MaxLength ? k : k[..MaxLength].Trim();
    }

    private static IReadOnlyList<string> Read(Note note, string key) =>
        note.Extra.FirstOrDefault(l => IsLine(l, key)) is { } line ? [.. line[(line.IndexOf(':') + 1)..].Split(',').Select(Clean).Where(k => k.Length > 0).Distinct(Same)] : [];

    private static Note Write(Note note, string key, IReadOnlyList<string> words)
    {
        if (Read(note, key).SequenceEqual(words)) return note;
        var rest = note.Extra.Where(l => !IsLine(l, key));
        return note with { Extra = words.Count == 0 ? [.. rest] : [.. rest, $"{key}: {string.Join(", ", words)}"] };
    }

    private static bool IsLine(string line, string key) => line.StartsWith(key, StringComparison.Ordinal) && line[key.Length..].TrimStart().StartsWith(':');

    [GeneratedRegex(@"https?://\S+")] private static partial Regex Url();
    [GeneratedRegex(@"[\p{L}\p{N}]+(?:[-.+#][\p{L}\p{N}]+)*")] private static partial Regex Token();
    [GeneratedRegex(@"(니다|세요|어요|아요|해요|했다|한다|된다|이다|있다|없다)$")] private static partial Regex Sentence();
    [GeneratedRegex(@"\s+")] private static partial Regex Blank();
}

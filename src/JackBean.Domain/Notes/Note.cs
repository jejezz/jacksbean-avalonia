using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace JackBean.Domain.Notes;

/// <summary>
/// 메모 1개 = 파일 1개(`notes/&lt;id&gt;.md`): YAML 비슷한 frontmatter + Markdown 본문. 제목은 따로 두지 않고 본문 첫 줄에서 뽑는다.
/// **폰 앱(notes2hub-flutter `lib/notes/note.dart`)과 같은 파일을 주고받는다** — 읽고 쓰는 결과가 글자 하나까지 같아야 한다.
/// 형식을 고치면 `tool/notes/gen_vectors.dart` 로 공용 시험 데이터(`tests/vectors/notes.json`)를 다시 만든다.
/// </summary>
public sealed partial record Note
{
    private static readonly HashSet<string> Known = ["id", "created", "updated", "bookmarked", "remind", "deleted"];

    public required string Id { get; init; }
    public required DateTimeOffset Created { get; init; }
    public required DateTimeOffset Updated { get; init; }
    public required string Body { get; init; }

    /// <summary>보드 맨 위에 모아 보인다. 바꿔도 <see cref="Updated"/> 는 그대로다.</summary>
    public bool Bookmarked { get; init; }

    /// <summary>휴지통으로 옮긴 시각. 파일은 그대로 있어서 휴지통 상태도 동기화된다.</summary>
    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>알람 시각. 확인하면 지운다.</summary>
    public DateTimeOffset? RemindAt { get; init; }

    /// <summary>이 판이 모르는 frontmatter 줄들. 저장할 때 그대로 되쓴다 — 더 새 앱이 넣은 항목을 지우지 않는다.</summary>
    public IReadOnlyList<string> Extra { get; init; } = [];

    public bool IsTrashed => DeletedAt != null;

    /// <summary>본문의 첫 글 줄(Markdown 표시를 뗀 것). 이미지만 있는 줄은 건너뛴다. 없으면 빈 문자열.</summary>
    public string Title => PlainLines().FirstOrDefault() ?? "";

    /// <summary>동기화 충돌로 만들어진 사본인가.</summary>
    public bool IsConflictCopy => ConflictMark().IsMatch(Title);

    /// <summary>카드용 발췌: 제목 다음 글 줄들을 이어 붙인 것.</summary>
    public string Excerpt(int max = 160)
    {
        var text = new StringBuilder();
        // 제목 자리는 표시만 있는 줄(예: `#`)이어도 첫 글 줄이 차지한다 — 폰 앱과 같다.
        foreach (var line in TextLines().Skip(1).Select(Plain).Where(l => l.Length > 0))
        {
            if (text.Length > 0) text.Append(' ');
            text.Append(line);
            if (text.Length >= max) break;
        }
        return text.Length <= max ? text.ToString() : text.ToString(0, max).TrimEnd() + "…";
    }

    /// <summary>보드 카드에 보일 제목 아래의 글 줄들. 줄바꿈과 체크 표시(☐ ☑)를 살린다.</summary>
    public IReadOnlyList<string> Preview(int lines) => [.. TextLines().Skip(1).Select(Plain).Where(l => l.Length > 0).Take(lines)];

    /// <summary>본문이 처음 참조하는 첨부 이미지의 파일 이름(카드 표지). 없으면 null.</summary>
    public string? CoverAsset => ImageRef().Match(Body) is { Success: true } m ? Uri.UnescapeDataString(m.Groups[1].Value) : null;

    public bool Matches(string query)
    {
        var q = query.Trim();
        return q.Length == 0 || Body.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    public string Serialize()
    {
        var s = new StringBuilder("---\n");
        s.Append("id: ").Append(Id).Append('\n');
        s.Append("created: ").Append(Iso(Created)).Append('\n');
        s.Append("updated: ").Append(Iso(Updated)).Append('\n');
        if (Bookmarked) s.Append("bookmarked: true\n");
        if (RemindAt is { } remind) s.Append("remind: ").Append(Iso(remind)).Append('\n');
        if (DeletedAt is { } deleted) s.Append("deleted: ").Append(Iso(deleted)).Append('\n');
        foreach (var line in Extra) s.Append(line).Append('\n');
        return s.Append("---\n").Append(Body).ToString();
    }

    /// <param name="fallbackId">frontmatter 가 없는 보통 Markdown 파일이면 쓸 ID(파일 이름).</param>
    /// <param name="fallbackTime">그때 쓸 시각(파일을 고친 시각).</param>
    public static Note Parse(string raw, string fallbackId, DateTimeOffset fallbackTime)
    {
        var text = raw.Replace("\r\n", "\n");
        var end = text.StartsWith("---\n", StringComparison.Ordinal) ? text.IndexOf("\n---\n", 3, StringComparison.Ordinal) : -1;
        if (end < 0) return new Note { Id = fallbackId, Created = fallbackTime, Updated = fallbackTime, Body = text };

        var meta = new Dictionary<string, string>();
        var extra = new List<string>();
        foreach (var line in end < 4 ? [] : text[4..end].Split('\n'))
        {
            var colon = line.IndexOf(':');
            var key = colon > 0 ? line[..colon].Trim() : "";
            if (Known.Contains(key) && !line.StartsWith(' ')) meta[key] = line[(colon + 1)..].Trim();
            else if (line.Trim().Length > 0) extra.Add(line);
        }
        var created = Time(meta.GetValueOrDefault("created")) ?? fallbackTime;
        return new Note
        {
            Id = meta.GetValueOrDefault("id") is { Length: > 0 } id ? id : fallbackId,
            Created = created,
            Updated = Time(meta.GetValueOrDefault("updated")) ?? created,
            Body = text[(end + 5)..],
            Bookmarked = meta.GetValueOrDefault("bookmarked") == "true",
            DeletedAt = Time(meta.GetValueOrDefault("deleted")),
            RemindAt = Time(meta.GetValueOrDefault("remind")),
            Extra = extra,
        };
    }

    /// <summary>충돌로 밀려난 쪽의 사본. 첫 줄에 "(충돌 …)"을 붙여 목록에서 바로 구별되게 한다. 북마크·알람·휴지통은 따라가지 않는다.</summary>
    public Note ConflictCopy(string newId, string label, DateTimeOffset now)
    {
        var lines = Body.Split('\n').ToList();
        var first = lines.FindIndex(l => l.Trim().Length > 0);
        var mark = $"(충돌 {label})";
        if (first < 0) lines = [mark];
        else lines[first] = $"{lines[first].TrimEnd()} {mark}";
        return new Note { Id = newId, Created = Created, Updated = now, Body = string.Join('\n', lines), Extra = Extra };
    }

    /// <summary>표시를 뗀 글 줄들, 첫 줄이 제목. 체크 표시(☐ ☑)는 남는다.</summary>
    internal IEnumerable<string> PlainText() => PlainLines();

    private IEnumerable<string> TextLines() =>
        Body.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !ImageLine().IsMatch(l));

    private IEnumerable<string> PlainLines() => TextLines().Select(Plain).Where(l => l.Length > 0);

    private static string Plain(string line)
    {
        line = Heading().Replace(line, "", 1);
        line = Checkbox().Replace(line, m => m.Groups[1].Value == " " ? "☐ " : "☑ ", 1);
        line = WikiLink().Replace(line, "$1");
        line = Link().Replace(line, "$1");
        return Emphasis().Replace(line, "").Trim();
    }

    /// <summary>Dart 의 `toIso8601String()` 과 같은 모양: 밀리초 세 자리, 마이크로초가 있으면 여섯 자리.</summary>
    private static string Iso(DateTimeOffset t)
    {
        var utc = t.UtcDateTime;
        return utc.ToString(utc.Ticks / 10 % 1000 == 0 ? "yyyy-MM-dd'T'HH:mm:ss.fff'Z'" : "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
    }

    private static DateTimeOffset? Time(string? text) =>
        text != null && IsoDate().IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t) ? t : null;

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}([ T]|$)")] private static partial Regex IsoDate();
    [GeneratedRegex(@"^\s*!\[[^\]]*\]\([^)]*\)\s*$")] private static partial Regex ImageLine();
    [GeneratedRegex(@"!\[[^\]]*\]\(\.\./assets/([^)\s]+)\)")] private static partial Regex ImageRef();
    [GeneratedRegex(@"^#{1,6}\s*")] private static partial Regex Heading();
    [GeneratedRegex(@"^[-*+]\s+\[([ xX])\]\s+")] private static partial Regex Checkbox();
    [GeneratedRegex(@"\[\[([^\[\]]+)\]\]")] private static partial Regex WikiLink();
    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")] private static partial Regex Link();
    [GeneratedRegex(@"[*_`~]")] private static partial Regex Emphasis();
    [GeneratedRegex(@"\(충돌 [^)]*\)$")] private static partial Regex ConflictMark();
}

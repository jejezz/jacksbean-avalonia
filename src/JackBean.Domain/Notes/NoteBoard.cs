namespace JackBean.Domain.Notes;

/// <summary>보드의 묶음. 폰 앱의 보드와 같은 순서·같은 경계다.</summary>
public enum NoteGroup { Bookmarks, Today, Yesterday, ThisWeek, Earlier }

public static class NoteBoard
{
    /// <summary>보드에 보일 메모를 묶는다: 북마크가 맨 위, 나머지는 고친 날로. 휴지통은 빼고, 묶음 안은 최근에 고친 순. 빈 묶음은 없다.</summary>
    public static IReadOnlyList<(NoteGroup Group, IReadOnlyList<Note> Notes)> Arrange(IEnumerable<Note> notes, string query, DateTimeOffset now) =>
        [.. notes.Where(n => !n.IsTrashed && n.Matches(query))
            .OrderByDescending(n => n.Updated)
            .GroupBy(n => GroupOf(n, now))
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<Note>)[.. g]))];

    public static NoteGroup GroupOf(Note note, DateTimeOffset now)
    {
        if (note.Bookmarked) return NoteGroup.Bookmarks;
        return (now.LocalDateTime.Date - note.Updated.LocalDateTime.Date).Days switch
        {
            <= 0 => NoteGroup.Today,   // 시계가 앞선 기기에서 온 메모도 오늘로
            1 => NoteGroup.Yesterday,
            < 7 => NoteGroup.ThisWeek,
            _ => NoteGroup.Earlier,
        };
    }
}

/// <summary>메모 칸에서 고르는 알람. <see cref="Keep"/> 은 이미 맞춰 둔 알람을 그대로 둔다(고칠 때만).</summary>
public enum AlarmChoice { Keep, None, InAnHour, ThisEvening, TomorrowMorning }

public static class NoteAlarms
{
    public static readonly TimeSpan Snooze = TimeSpan.FromMinutes(10);

    /// <summary>지금 고를 수 있는 것. 오후 6시가 지났으면 "오늘 오후 6시"는 없다.</summary>
    public static IReadOnlyList<AlarmChoice> Choices(DateTimeOffset now, bool hasAlarm) =>
    [
        .. hasAlarm ? [AlarmChoice.Keep] : Array.Empty<AlarmChoice>(),
        AlarmChoice.None,
        AlarmChoice.InAnHour,
        .. Evening(now) > now ? [AlarmChoice.ThisEvening] : Array.Empty<AlarmChoice>(),
        AlarmChoice.TomorrowMorning,
    ];

    /// <summary>고른 알람의 시각. "1시간 뒤"는 고른 때가 아니라 저장하는 때(<paramref name="now"/>)부터 센다.</summary>
    public static DateTimeOffset? Resolve(AlarmChoice choice, DateTimeOffset now, DateTimeOffset? current) => choice switch
    {
        AlarmChoice.Keep => current,
        AlarmChoice.InAnHour => now.AddHours(1),
        AlarmChoice.ThisEvening => Evening(now),
        AlarmChoice.TomorrowMorning => At(now, 1, 9),
        _ => null,
    };

    private static DateTimeOffset Evening(DateTimeOffset now) => At(now, 0, 18);

    private static DateTimeOffset At(DateTimeOffset now, int days, int hour) =>
        new(DateTime.SpecifyKind(now.LocalDateTime.Date.AddDays(days).AddHours(hour), DateTimeKind.Local));
}

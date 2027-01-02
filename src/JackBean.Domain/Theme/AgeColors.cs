namespace JackBean.Domain.Theme;

/// <summary>
/// 메모의 나이 색(발자국과 키워드 칩): 오늘 · 일주일 안 · 한 달 안 · 일 년 안 · 그 전. 뜻이 있는 색이라 색 구성을 따르지 않고 밝기만 따른다.
/// 칩의 글자 대비는 7 이상이다(시험이 지킨다).
/// </summary>
public static class AgeColors
{
    public const int Count = 5;
    private static readonly uint[] Light = [0xFFA3261C, 0xFF854800, 0xFF1B6130, 0xFF1A56A8, 0xFF5B3A9E];
    private static readonly uint[] Dark = [0xFFFF7B6F, 0xFFFFB020, 0xFF4CC764, 0xFF5AA2FF, 0xFFB08CFF];

    public static uint Fill(int age, bool dark) => (dark ? Dark : Light)[age];

    /// <summary>나이 색 위의 글자.</summary>
    public static uint On(bool dark) => dark ? 0xFF000000 : 0xFFFFFFFF;
}

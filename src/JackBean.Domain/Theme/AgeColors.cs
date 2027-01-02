namespace JackBean.Domain.Theme;

/// <summary>
/// 메모의 나이 색: 오늘 · 일주일 안 · 한 달 안 · 일 년 안 · 그 전. 뜻이 있는 색이라 색 구성을 따르지 않고 밝기만 따른다.
/// 눈이 편하게 키워드 칩의 바탕은 옅고(어두운 화면에서는 가라앉은 색) 발자국은 중간 톤이다. 대신 칩의 글자는 늘 짙어서
/// 대비가 7 이상, 발자국은 카드와 3 이상이다(시험이 지킨다).
/// </summary>
public static class AgeColors
{
    public const int Count = 5;
    private static readonly uint[] LightChip = [0xFFF8D5CF, 0xFFF6E0B5, 0xFFCFE8D0, 0xFFD0E1F7, 0xFFE0D6F3];
    private static readonly uint[] DarkChip = [0xFF63342F, 0xFF59441D, 0xFF2B4E35, 0xFF2D486D, 0xFF483C6C];
    private static readonly uint[] LightPaw = [0xFFD4776C, 0xFFBE842E, 0xFF5A9C68, 0xFF5B8FCD, 0xFF8F79C6];
    private static readonly uint[] DarkPaw = [0xFFDD8F86, 0xFFD3A85E, 0xFF7FB98A, 0xFF85ADDB, 0xFFAB98DA];

    public static uint Chip(int age, bool dark) => (dark ? DarkChip : LightChip)[age];

    /// <summary>칩 위의 글자.</summary>
    public static uint OnChip(bool dark) => dark ? 0xFFF5F7FB : 0xFF1A2030;

    public static uint Paw(int age, bool dark) => (dark ? DarkPaw : LightPaw)[age];
}

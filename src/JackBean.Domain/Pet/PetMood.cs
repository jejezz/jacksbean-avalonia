namespace JackBean.Domain.Pet;

/// <summary>컴퓨터의 지금 상태. <paramref name="Cpu"/> 0~1, <paramref name="Battery"/> 0~1(배터리가 없으면 null).</summary>
public readonly record struct PetVitals(double Cpu, double? Battery, bool Charging);

/// <summary>펫의 기분 — 컴퓨터 상태를 따라가고, 무엇을 얼마나 빨리 할지를 정한다.</summary>
public enum PetMood
{
    Normal,
    /// <summary>CPU 가 바쁘다: 땀을 흘리며 뛰어다닌다.</summary>
    Hot,
    /// <summary>배터리가 얼마 없다: 싹이 시들고 주로 잔다.</summary>
    Tired,
    /// <summary>충전 중: 신나서 자주 뛰어오른다.</summary>
    Charging,
}

public static class PetMoods
{
    public const double HotOn = 0.70, HotOff = 0.50, TiredOn = 0.20, TiredOff = 0.25;

    /// <summary>다음 기분. 경계에서 오락가락하지 않게 켜지는 값과 꺼지는 값을 다르게 둔다. 배터리 부족 → CPU → 충전 순으로 본다.</summary>
    public static PetMood Next(PetMood current, PetVitals v)
    {
        if (!v.Charging && v.Battery is { } b && b <= (current == PetMood.Tired ? TiredOff : TiredOn)) return PetMood.Tired;
        if (v.Cpu >= (current == PetMood.Hot ? HotOff : HotOn)) return PetMood.Hot;
        return v.Charging ? PetMood.Charging : PetMood.Normal;
    }
}

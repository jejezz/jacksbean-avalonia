namespace JackBean.Domain.Pet;

/// <summary>화면 펫의 모습. 한 번에 하나만 나오고 설정이나 펫 메뉴에서 바꾼다.</summary>
public enum PetKind { Bean, Cat, Bicolor, Dog, Poodle }

/// <summary>
/// 종류마다 다른 성격: 평소 기분일 때 무엇을 얼마나 하는지(나머지 확률은 자기)와 걷는 빠르기의 배율.
/// 컴퓨터 상태를 따르는 기분(<see cref="PetMood"/>)은 종류와 관계없이 같은 뜻이어야 해서 바꾸지 않는다.
/// </summary>
public readonly record struct PetNature(double Walk, double Jump, double Sit, double Pace)
{
    public static PetNature Of(PetKind kind) => kind switch
    {
        PetKind.Cat or PetKind.Bicolor => new(0.25, 0.27, 0.26, 0.9),    // 높은 곳을 좋아하고 잘 잔다
        PetKind.Dog or PetKind.Poodle => new(0.62, 0.14, 0.18, 1.5),    // 부지런히 돌아다닌다
        _ => new(0.45, 0.20, 0.28, 1),
    };
}

using System.Text.Json.Serialization;
using JackBean.Domain.Window;

namespace JackBean.Domain.Pet;

/// <summary>가만히 있는 펫의 자리: 몸의 가로 가운데와 발바닥(창 위치와 같은 데스크톱 좌표).</summary>
public sealed record PetSpot([property: JsonPropertyName("x")] double X, [property: JsonPropertyName("y")] double Y)
{
    [JsonIgnore]
    public bool IsValid => double.IsFinite(X) && double.IsFinite(Y);

    /// <summary>가장 가까운 모니터의 작업 영역 안으로 끌어들인다(모니터를 뺐거나 화면 밖에 놓았을 때). 키 <paramref name="height"/> 만큼은 위에서 띄운다.</summary>
    public PetSpot Fit(IReadOnlyList<RectD> workAreas, double height)
    {
        PetSpot? best = null;
        var nearest = double.MaxValue;
        foreach (var w in workAreas)
        {
            var spot = new PetSpot(Math.Clamp(X, w.Left, w.Right), Math.Clamp(Y, Math.Min(w.Top + height, w.Bottom), w.Bottom));
            var distance = Math.Pow(spot.X - X, 2) + Math.Pow(spot.Y - Y, 2);
            if (distance < nearest) (best, nearest) = (spot, distance);
        }
        return best ?? this;
    }
}

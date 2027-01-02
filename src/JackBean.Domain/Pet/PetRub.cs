namespace JackBean.Domain.Pet;

/// <summary>펫 위에서 커서를 좌우로 문지르는 것(쓰다듬기)을 알아본다. 그냥 지나가는 커서는 방향이 바뀌지 않아 걸리지 않는다.</summary>
public sealed class PetRub
{
    private const double Stroke = 8, Within = 1.2;
    private const int Turns = 3;

    private readonly Queue<double> _turns = new();
    private double _edge;       // 지금 방향으로 가장 멀리 간 곳
    private int _direction;     // 아직 모르면 0
    private bool _started;

    /// <param name="x">커서의 가로 자리(DIP).</param>
    /// <returns>방금 쓰다듬었다.</returns>
    public bool Move(double x, double seconds)
    {
        if (!_started) { _started = true; _edge = x; return false; }
        var moved = x - _edge;
        if (_direction == 0)
        {
            if (Math.Abs(moved) >= Stroke) { _direction = Math.Sign(moved); _edge = x; }
            return false;
        }
        if (moved * _direction >= 0) { _edge = x; return false; }
        if (Math.Abs(moved) < Stroke) return false;   // 손떨림
        _direction = -_direction;
        _edge = x;
        _turns.Enqueue(seconds);
        while (_turns.Count > 0 && seconds - _turns.Peek() > Within) _turns.Dequeue();
        if (_turns.Count < Turns) return false;
        Reset();
        return true;
    }

    /// <summary>커서가 벗어났거나 눌렀다.</summary>
    public void Reset()
    {
        _turns.Clear();
        _direction = 0;
        _started = false;
    }
}

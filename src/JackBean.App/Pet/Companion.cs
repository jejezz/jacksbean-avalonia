using Avalonia.Controls;
using Avalonia.Threading;
using JackBean.App.Windows;
using JackBean.Domain.Dock;
using JackBean.Services.DragWatch;

namespace JackBean.App.Pet;

/// <summary>
/// 화면에 나와 있는 하나를 맡는다: 설정 <c>pet_enabled</c> 에 따라 펫(콩·고양이·강아지 중 고른 것, <see cref="PetWindow"/>)이거나 한자리의 독(<see cref="DockWindow"/>).
/// 둘이 함께 보이는 일은 없다. 펫에 파일을 놓으면 독이 그 자리에 잠깐 나와 결과·앱 고르기를 맡고, 끝나면 펫이 돌아온다.
/// </summary>
internal sealed class Companion(DockWindow dock)
{
    private PetWindow? _pet;

    /// <summary>사용자가 숨겼다(트레이·단축키·메뉴). 저장하지 않는다 — 다음 실행에는 다시 보인다.</summary>
    public bool IsHidden { get; private set; }

    public event Action? Changed;

    /// <summary>알림·정보 창이 옆에 설 창.</summary>
    public Window Anchor => _pet is { IsVisible: true } ? _pet : dock;

    public void Start()
    {
        dock.GuestEnded += Apply;
        App.Settings.Changed += _ => Dispatcher.UIThread.Post(Apply);
        Apply();
    }

    public void Toggle()
    {
        IsHidden = !IsHidden;
        if (IsHidden) dock.EndGuest();
        Apply();
    }

    public void EnsureVisible()
    {
        IsHidden = false;
        Apply();
    }

    public void OnOutsideDrag(DragSignal signal)
    {
        dock.OnOutsideDrag(signal);   // 숨어 있으면 스스로 무시한다
        if (_pet is { IsVisible: true }) _pet.ExpectDrop(signal == DragSignal.Started);
    }

    private void Apply()
    {
        var roam = App.Settings.Value.PetEnabled;
        if (dock.IsGuest)
        {
            if (roam && !IsHidden) return;   // 독이 펫 대신 일하는 중 — 끝나면 GuestEnded 로 다시 온다
            dock.EndGuest();                 // 이것이 Apply 를 다시 부른다
            return;
        }
        if (roam && !IsHidden)
        {
            dock.Conceal();
            _pet ??= new PetWindow(Serve);
            _pet.Become(App.Settings.Value.PetKind);
            _pet.Pin(App.Settings.Value);
            _pet.Appear();
        }
        else
        {
            _pet?.Vanish();
            if (IsHidden) dock.Conceal(); else dock.Reveal();
        }
        Changed?.Invoke();
    }

    /// <summary>펫을 숨기고 그 자리에서 독이 받은 파일을 처리한다.</summary>
    internal void Serve(DockPosition at, IReadOnlyList<string> paths)
    {
        _pet?.Vanish();
        dock.ServeGuest(at, paths);
    }
}

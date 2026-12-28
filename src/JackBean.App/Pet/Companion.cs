using Avalonia.Controls;
using Avalonia.Threading;
using JackBean.App.Windows;
using JackBean.Domain.Dock;
using JackBean.Domain.Pet;
using JackBean.Services.DragWatch;

namespace JackBean.App.Pet;

/// <summary>
/// 화면에 나와 있는 콩과 친구들을 맡는다: 설정 <c>pet_enabled</c> 에 따라 돌아다니는 펫(<see cref="PetWindow"/>)이거나 한자리의 독(<see cref="DockWindow"/>).
/// 고양이·강아지(<c>pet_cat</c>·<c>pet_dog</c>)는 콩이 돌아다닐 때만 함께 나온다.
/// 어느 펫에 파일을 놓든 그 펫이 숨고 독이 그 자리에 잠깐 나와 결과·앱 고르기를 맡고, 끝나면 돌아온다. 나머지는 그동안에도 논다.
/// </summary>
internal sealed class Companion(DockWindow dock)
{
    private readonly PetSenses _senses = new();
    private readonly Dictionary<PetKind, PetWindow> _pets = [];

    /// <summary>독이 대신 일하고 있는 펫 — 그동안 이 펫만 나오지 않는다.</summary>
    private PetWindow? _served;

    /// <summary>사용자가 숨겼다(트레이·단축키·메뉴). 저장하지 않는다 — 다음 실행에는 다시 보인다.</summary>
    public bool IsHidden { get; private set; }

    public event Action? Changed;

    /// <summary>알림·정보 창이 옆에 설 창.</summary>
    public Window Anchor => !dock.IsGuest && _pets.TryGetValue(PetKind.Bean, out var bean) && bean.IsVisible ? bean : dock;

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
        foreach (var pet in _pets.Values)
            if (pet.IsVisible) pet.ExpectDrop(signal == DragSignal.Started);
    }

    private void Apply()
    {
        var roam = App.Settings.Value.PetEnabled;
        if (dock.IsGuest)
        {
            if (roam && !IsHidden) { ShowPets(); return; }   // 독이 한 펫 대신 일하는 중 — 끝나면 GuestEnded 로 다시 온다
            dock.EndGuest();                 // 이것이 Apply 를 다시 부른다
            return;
        }
        _served = null;
        if (roam && !IsHidden)
        {
            dock.Conceal();
            ShowPets();
        }
        else
        {
            foreach (var pet in _pets.Values) pet.Vanish();
            if (IsHidden) dock.Conceal(); else dock.Reveal();
        }
        Changed?.Invoke();
    }

    private void ShowPets()
    {
        foreach (var kind in Enum.GetValues<PetKind>())
            if (!IsWanted(kind)) { if (_pets.TryGetValue(kind, out var pet)) pet.Vanish(); }
            else if (PetOf(kind) is var wanted && wanted != _served) wanted.Appear();
    }

    private static bool IsWanted(PetKind kind) => kind switch
    {
        PetKind.Cat => App.Settings.Value.PetCat,
        PetKind.Dog => App.Settings.Value.PetDog,
        _ => true,
    };

    internal PetWindow PetOf(PetKind kind)
    {
        if (!_pets.TryGetValue(kind, out var pet)) _pets[kind] = pet = new PetWindow(kind, _senses, Serve);
        return pet;
    }

    /// <summary>파일을 받은 펫을 숨기고 그 자리에서 독이 처리한다.</summary>
    internal void Serve(PetWindow pet, DockPosition at, IReadOnlyList<string> paths)
    {
        dock.EndGuest();   // 다른 펫 대신 일하던 중이면 그 자리를 먼저 돌려준다
        _served = pet;
        pet.Vanish();
        dock.ServeGuest(at, paths);
    }
}

// 화면을 돌아다니는 펫(콩·고양이·강아지 중 하나). 화면 전체를 덮는 투명 창 대신 펫만 한 작은 창을 옮긴다 — 덮개 창은 아래 앱의 클릭을 가로막고 전체를 다시 그려야 한다.
// 움직임은 PetBrain, 그림은 PetSprite. 여기는 둘을 창 위치·마우스·OS 상태와 잇기만 한다.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using JackBean.App.Notes;
using JackBean.App.Views;
using JackBean.Domain;
using JackBean.Domain.Dock;
using JackBean.Domain.Pet;
using JackBean.Domain.Settings;
using JackBean.Domain.Window;
using JackBean.Services.Pet;

namespace JackBean.App.Pet;

internal sealed class PetWindow : Window
{
    /// <summary>앉을 자리를 고를 때 보는 펫의 키(DIP) — 창 크기보다 작다.</summary>
    private const double BodySize = 58;
    private const double DockSize = 84;
    private const double DragThreshold = 4;
    private static readonly TimeSpan LivelyFrame = TimeSpan.FromMilliseconds(33), CalmFrame = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan WindowsEvery = TimeSpan.FromMilliseconds(250), VitalsEvery = TimeSpan.FromSeconds(2);

    private readonly Action<DockPosition, IReadOnlyList<string>> _serve;
    private readonly PetBrain _brain = new(new Random());
    private readonly PetSprite _sprite = new();
    private readonly DispatcherTimer _timer = new() { Interval = LivelyFrame };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly IDesktopWindows _windows = DesktopWindowSources.Create();
    private readonly SystemVitals _vitals = new();
    private TimeSpan _last, _windowsAt = TimeSpan.MinValue, _vitalsAt = TimeSpan.MinValue;
    private bool _reading, _placed;
    private int _talking;   // 붙어 있는 말풍선·메모 칸의 수

    private readonly MenuItem _memo = new(), _board = new(), _home = new(), _settings = new(), _about = new(), _change = new(), _pin = new(), _roam = new() { ToggleType = MenuItemToggleType.Radio }, _stay = new(), _hide = new(), _quit = new();

    private readonly Dictionary<int, MenuItem> _pinTimes = AppSettings.PetPinChoices.ToDictionary(m => m, _ => new MenuItem { ToggleType = MenuItemToggleType.Radio });
    private readonly Dictionary<PetKind, MenuItem> _kinds = Enum.GetValues<PetKind>().ToDictionary(k => k, _ => new MenuItem { ToggleType = MenuItemToggleType.Radio });

    // 누르는 중: 잡은 곳(화면 좌표)과 그때 발에서 떨어진 거리. 조금이라도 끌면 집어 든 것이고, 그대로 떼면 누른 것이다.
    private PixelPoint? _pressed;
    private Vector _grip;
    private bool _grabbed;
    private int _clicks;
    /// <summary>한 번 누르면 메모 칸 — 두 번 누르기(메모 보드)일 수 있어 잠깐 기다린다.</summary>
    private readonly DispatcherTimer _click = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly PetRub _rub = new();
    private readonly Queue<(TimeSpan At, PixelPoint Point)> _trail = new();

    /// <param name="serve">파일을 받았다: 독이 설 자리와 경로.</param>
    public PetWindow(Action<DockPosition, IReadOnlyList<string>> serve)
    {
        _serve = serve;
        Title = AppIdentity.DisplayName;
        Width = Height = PetSprite.Canvas;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = _sprite;

        _timer.Tick += (_, _) => Tick();
        _sprite.PointerPressed += OnPressed;
        _sprite.PointerMoved += OnMoved;
        _sprite.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) LetGo(clicked: true); };
        _sprite.PointerCaptureLost += (_, _) => LetGo();
        _sprite.PointerExited += (_, _) => _rub.Reset();
        _click.Tick += (_, _) =>
        {
            _click.Stop();
            QuickMemoWindow.Toggle();
            if (_brain.Action != PetAction.Happy) _brain.Pet();   // 공중에서 눌렸으면 이제 멈췄으니 좋아한다
        };

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, (_, _) => _brain.OfferFood(true));
        AddHandler(DragDrop.DragOverEvent, (_, e) => { e.DragEffects = DragDropEffects.Copy; _brain.OfferFood(true); });
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => _brain.OfferFood(false));
        AddHandler(DragDrop.DropEvent, OnDrop);

        ContextMenu = new ContextMenu { ItemsSource = new[] { _memo, _board, _change, _pin, _home, _settings, _about, _stay, _hide, _quit } };
        _change.ItemsSource = _kinds.Values;
        foreach (var (kind, item) in _kinds) item.Click += (_, _) => App.Settings.Update(x => x with { PetKind = kind });
        _pin.ItemsSource = _pinTimes.Values.Append(_roam);
        foreach (var (minutes, item) in _pinTimes) item.Click += (_, _) => App.Settings.Update(x => x.PinPet(minutes, DateTimeOffset.Now));
        _roam.Click += (_, _) => App.Settings.Update(x => x.UnpinPet());
        _memo.Click += (_, _) => QuickMemoWindow.Open();
        _board.Click += (_, _) => NoteBoardWindow.Open();
        _home.Click += (_, _) => App.OpenHome();
        _settings.Click += (_, _) => SettingsWindow.Open(this);
        _about.Click += (_, _) => Dialogs.AboutDialog.Open(this);
        _stay.Click += (_, _) => App.Settings.Update(x => x with { PetEnabled = false });
        _hide.Click += (_, _) => App.ToggleDock();
        _quit.Click += (_, _) => App.Quit();
        Strings.Changed += () => Dispatcher.UIThread.Post(UpdateMenuText);
        UpdateMenuText();
    }

    private void UpdateMenuText()
    {
        var s = Strings.Current;
        _change.Header = s.PetMenuChange;
        _kinds[PetKind.Bean].Header = s.PetBean;
        _kinds[PetKind.Cat].Header = s.PetCat;
        _kinds[PetKind.Bicolor].Header = s.PetBicolor;
        _kinds[PetKind.Dog].Header = s.PetDog;
        _kinds[PetKind.Poodle].Header = s.PetPoodle;
        _pin.Header = s.PetMenuPin;
        foreach (var (minutes, item) in _pinTimes) item.Header = s.PetPinTime(minutes);
        _roam.Header = s.DockMenuUsePet;
        _memo.Header = s.BoardNew;
        _board.Header = s.BoardTitle;
        _home.Header = s.DockMenuOpenWindow;
        _settings.Header = s.SettingsTooltip;
        _about.Header = s.AboutTooltip;
        _stay.Header = s.PetMenuUseDock;
        _hide.Header = s.TrayHidePet;
        _quit.Header = s.DockMenuQuit;
    }

    /// <summary>있던 자리에서 모습과 성격만 바꾼다. 나와 있었으면 반가워한다.</summary>
    public void Become(PetKind kind)
    {
        foreach (var (k, item) in _kinds) item.IsChecked = k == kind;
        if (_brain.Kind == kind) return;
        _brain.Kind = _sprite.Kind = kind;
        if (IsVisible) _brain.Pet();
    }

    /// <summary>놓인 자리에 가만히 있게 하거나 다시 돌아다니게 한다. 정해 둔 자리가 없으면 지금 있는 자리를 적어 둔다.</summary>
    public void Pin(AppSettings settings)
    {
        var (pinned, spot) = (settings.PetPinned, settings.PetSpot);
        foreach (var (minutes, item) in _pinTimes) item.IsChecked = pinned && minutes == settings.PetPinMinutes;
        _roam.IsChecked = !pinned;
        PlaceFirst();
        _brain.Pin(pinned || _talking > 0);
        if (!pinned || _grabbed) return;   // 끄는 중이면 놓을 때 적는다
        if (spot is null) KeepSpot(); else StandAt(spot);
    }

    /// <summary>말풍선을 띄워도 되는 때 — 뛰거나 떨어지거나 들려 있지 않고, 메뉴나 대화상자가 붙어 있지 않다.</summary>
    public bool CanTalk => IsVisible && !_grabbed && ContextMenu?.IsOpen != true && OwnedWindows.Count == 0
        && _brain.Action is not (PetAction.Jump or PetAction.Fall or PetAction.Held or PetAction.Eat);

    /// <summary>머리 위에 말풍선이나 옆에 메모 칸이 떠 있는 동안(둘이 겹치기도 한다) 제자리에 머문다. 사용자가 고른 "가만히 있기" 설정은 건드리지 않는다.</summary>
    public void Talk(bool talking)
    {
        _talking += talking ? 1 : -1;
        _brain.Pin(_talking > 0 || App.Settings.Value.PetPinned);
    }

    public PetAction Action => _brain.Action;

    /// <summary>쓰다듬었거나 메모를 맡겼다 — 기뻐한다.</summary>
    public void BePetted() => _brain.Pet();

    private void KeepSpot()
    {
        var spot = FitToScreen(new PetSpot(_brain.X, _brain.Y));
        StandAt(spot);
        App.Settings.Update(x => x.PetPinned ? x with { PetSpot = spot } : x);
    }

    private void StandAt(PetSpot spot)
    {
        spot = FitToScreen(spot);
        _brain.PlaceAt(spot.X, spot.Y);
        MoveToBrain();
    }

    private PetSpot FitToScreen(PetSpot spot) => spot.Fit(WorkAreas(), BodySize * DesktopScaling);

    /// <summary>처음에는 주 모니터 위쪽에서 떨어진다.</summary>
    private void PlaceFirst()
    {
        if (_placed || Screens.Primary is not { } screen) return;
        _placed = true;
        var work = screen.WorkingArea;
        _brain.SetLedges(PetTerrain.Build([], WorkAreas(), BodySize * DesktopScaling));
        _brain.PlaceAt(work.X + work.Width * 0.75, work.Y + work.Height * 0.25);
        MoveToBrain();
    }

    public void Appear()
    {
        if (IsVisible) return;
        PlaceFirst();
        Show();
        MoveToBrain();
        _last = _clock.Elapsed;
        _timer.Start();
    }

    public void Vanish()
    {
        _timer.Stop();
        _click.Stop();
        LetGo();
        _brain.OfferFood(false);
        Hide();
    }

    /// <summary>다른 앱에서 파일을 끌기 시작했다(Windows) — 놓기 쉽게 멈춰서 기다린다.</summary>
    public void ExpectDrop(bool expected) => _brain.OfferFood(expected);

    // ── 한 프레임 ───────────────────────────────────────────────────────────────────

    private void Tick()
    {
        var now = _clock.Elapsed;
        var dt = Math.Min((now - _last).TotalSeconds, 0.1);   // 잠들었다 깨어나도 한 번에 멀리 가지 않게
        _last = now;
        ReadDesktop(now);
        if (!_grabbed && App.Settings.Value.PetPinExpired(DateTimeOffset.Now)) App.Settings.Update(x => x.UnpinPet());
        // 메뉴나 정보 창이 붙어 있는 동안은 가만히 있는다(붙은 창이 끌려다닌다).
        if (ContextMenu?.IsOpen != true && OwnedWindows.Count == 0)
        {
            _brain.Scale = DesktopScaling;
            _brain.Step(dt);
            if (!_grabbed) MoveToBrain();
        }
        _sprite.Show(_brain.Action, _brain.Mood, _brain.Facing, _brain.OnWindow, now.TotalSeconds);
        var interval = _brain.IsLively ? LivelyFrame : CalmFrame;
        if (_timer.Interval != interval) _timer.Interval = interval;
    }

    private void MoveToBrain()
    {
        var scale = DesktopScaling;
        var p = new PixelPoint((int)Math.Round(_brain.X - PetSprite.Canvas / 2 * scale), (int)Math.Round(_brain.Y - PetSprite.FootY * scale));
        if (Position != p) Position = p;
    }

    private List<RectD> WorkAreas() =>
        [.. Screens.All.Select(s => new RectD(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height))];

    /// <summary>창 목록과 CPU·배터리를 UI 스레드 밖에서 읽는다. 앞의 읽기가 끝나기 전에는 또 읽지 않는다.</summary>
    private async void ReadDesktop(TimeSpan now)
    {
        if (_reading || (_windowsAt != TimeSpan.MinValue && now - _windowsAt < WindowsEvery)) return;
        _reading = true;
        _windowsAt = now;
        var readVitals = _vitalsAt == TimeSpan.MinValue || now - _vitalsAt >= VitalsEvery;
        if (readVitals) _vitalsAt = now;
        var areas = WorkAreas();
        var size = BodySize * DesktopScaling;
        try
        {
            var (ledges, vitals) = await Task.Run(() =>
                (PetTerrain.Build(_windows.Read(), areas, size), readVitals ? _vitals.Read() : (PetVitals?)null));
            _brain.SetLedges(ledges);
            // 모니터가 빠지면 남은 화면으로, 다시 꽂으면 정해 둔 자리로.
            if (App.Settings.Value.PetPinned && !_grabbed && App.Settings.Value.PetSpot is { } spot) StandAt(spot);
            if (vitals is { } v) _brain.Observe(v);
        }
        finally { _reading = false; }
    }

    // ── 마우스 ──────────────────────────────────────────────────────────────────────

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var at = this.PointToScreen(e.GetPosition(this));
        _clicks = e.ClickCount;
        _rub.Reset();
        _pressed = at;
        _grip = new Vector(_brain.X - at.X, _brain.Y - at.Y);
        _trail.Clear();
        e.Pointer.Capture(_sprite);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var at = this.PointToScreen(e.GetPosition(this));
        if (_pressed is not { } start)
        {
            if (_rub.Move(at.X / DesktopScaling, _clock.Elapsed.TotalSeconds)) _brain.Pet();   // 화면 좌표라 펫이 걸어가도 커서의 움직임만 센다
            return;
        }
        if (!_grabbed)
        {
            var moved = at - start;
            if (Math.Abs(moved.X) + Math.Abs(moved.Y) < DragThreshold * DesktopScaling) return;
            _grabbed = true;
            _brain.Grab();
        }
        _brain.MoveTo(at.X + _grip.X, at.Y + _grip.Y);
        MoveToBrain();
        _trail.Enqueue((_clock.Elapsed, at));
        while (_trail.Count > 0 && _clock.Elapsed - _trail.Peek().At > TimeSpan.FromMilliseconds(100)) _trail.Dequeue();
    }

    private void LetGo(bool clicked = false)
    {
        if (_pressed is null) return;
        _pressed = null;
        if (!_grabbed)
        {
            if (!clicked) return;
            _brain.Pet();   // 무엇을 열든 누르면 바로 좋아한다
            _click.Stop();
            if (_clicks == 1) _click.Start();
            else if (_clicks == 2) NoteBoardWindow.Open();
            return;
        }
        _grabbed = false;
        // 마지막 0.1초의 움직임으로 던진다. 멈췄다가 놓으면 그대로 떨어진다.
        while (_trail.Count > 0 && _clock.Elapsed - _trail.Peek().At > TimeSpan.FromMilliseconds(100)) _trail.Dequeue();
        var (vx, vy) = (0.0, 0.0);
        if (_trail.Count >= 2)
        {
            var (first, last) = (_trail.Peek(), _trail.Last());
            var seconds = Math.Max((last.At - first.At).TotalSeconds, 0.02);
            (vx, vy) = ((last.Point.X - first.Point.X) / seconds, (last.Point.Y - first.Point.Y) / seconds);
        }
        _brain.Release(vx, vy);
        if (_brain.Pinned) KeepSpot();
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        _brain.OfferFood(false);
        var paths = (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count == 0) return;
        var scale = DesktopScaling;
        var at = new DockPosition(_brain.X + DockSize / 2 * scale, _brain.Y - DockSize * scale, scale);
        Dispatcher.UIThread.Post(() => _serve(at, paths));   // 드롭 처리가 끝난 뒤에 이 창을 숨긴다
    }
}

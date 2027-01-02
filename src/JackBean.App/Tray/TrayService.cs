using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using JackBean.App.Notifications;
using JackBean.App.Views;
using JackBean.App.Pet;
using JackBean.Domain;
using JackBean.Services.Hotkeys;

namespace JackBean.App.Tray;

/// <summary>
/// 알림 영역(트레이, macOS 는 메뉴 막대) 아이콘. 독이 항상 떠 있는 앱이라 숨겼을 때도 되찾을 수 있는 곳이 필요하다.
/// 아이콘을 누르면 독을 숨기거나 보이고, 메뉴에는 독 숨기기·보이기 / 홈 창 / 설정 / 정보 / 종료가 있다.
/// </summary>
internal sealed class TrayService : IDisposable
{
    private readonly Companion _companion;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _toggle = new();
    private readonly NativeMenuItem _memo = new();
    private readonly NativeMenuItem _board = new();
    private readonly NativeMenuItem _home = new();
    private readonly NativeMenuItem _settings = new();
    private readonly NativeMenuItem _about = new();
    private readonly NativeMenuItem _tip = new();
    private readonly NativeMenuItem _quit = new();

    public TrayService(Application app, Companion companion)
    {
        _companion = companion;
        // 작게 보이는 곳이라 발자국만 쓴다. macOS 는 모양만 주고 색은 메뉴 막대의 밝기에 맞춰 OS 가 정한다(템플릿 그림).
        using var png = AssetLoader.Open(new Uri($"avares://JacksBean/Assets/{(OperatingSystem.IsMacOS() ? "tray_icon_mac" : "tray_icon")}.png"));
        _icon = new TrayIcon { Icon = new WindowIcon(png), ToolTipText = AppIdentity.DisplayName, IsVisible = true };
        if (OperatingSystem.IsMacOS()) MacOSProperties.SetIsTemplateIcon(_icon, true);
        _icon.Menu = new NativeMenu { _toggle, new NativeMenuItemSeparator(), _memo, _board, _home, _settings, _about, _tip, new NativeMenuItemSeparator(), _quit };
        _icon.Clicked += (_, _) => Dispatcher.UIThread.Post(App.ToggleDock);

        _toggle.Click += (_, _) => App.ToggleDock();
        _memo.Click += (_, _) => Notes.QuickMemoWindow.Open();
        _board.Click += (_, _) => Notes.NoteBoardWindow.Open();
        _home.Click += (_, _) => App.OpenHome();
        _settings.Click += (_, _) => SettingsWindow.Open(_companion.Anchor);
        _about.Click += (_, _) => Dialogs.AboutDialog.Open(_companion.Anchor);
        _tip.Click += (_, _) => App.ShowTip(atStartup: false);
        _quit.Click += (_, _) => App.Quit();

        TrayIcon.SetIcons(app, new TrayIcons { _icon });
        _companion.Changed += UpdateText;
        Strings.Changed += () => Dispatcher.UIThread.Post(UpdateText);
        UpdateText();
    }

    private void UpdateText()
    {
        var s = Strings.Current;
        _toggle.Header = (App.Settings.Value.PetEnabled, _companion.IsHidden) switch
        {
            (true, false) => s.TrayHidePet,
            (true, true) => s.TrayShowPet,
            (false, false) => s.TrayHideDock,
            _ => s.TrayShowDock,
        };
        _memo.Header = s.BoardNew;
        _board.Header = s.BoardTitle;
        _home.Header = s.DockMenuOpenWindow;
        _settings.Header = s.SettingsTooltip;
        _about.Header = s.AboutTooltip;
        _tip.Header = s.DockMenuShowTip;
        _quit.Header = s.DockMenuQuit;
    }

    public void Dispose() => _icon.Dispose();
}

/// <summary>
/// 전역 단축키(독 숨기기·보이기)를 설정에 맞춰 켜고 끈다. 이 OS 에서 쓸 수 없으면(<see cref="IsSupported"/> false) 아무것도 하지 않고
/// 설정 창도 그 항목을 숨긴다. 등록에 실패하면(다른 앱이 이미 쓰고 있음) 알리고 설정을 다시 끈다.
/// </summary>
internal sealed class HotkeyService : IDisposable
{
    private readonly IGlobalHotkey _hotkey = GlobalHotkeys.Create();
    private bool _registered;

    public bool IsSupported => _hotkey.IsSupported;

    public static string Combo => HotkeyGesture.ToggleDock.Display(OperatingSystem.IsMacOS());

    public void Apply(bool enabled)
    {
        if (!IsSupported || enabled == _registered) return;
        if (!enabled)
        {
            _hotkey.Unregister();
            _registered = false;
            return;
        }
        if (_hotkey.Register(HotkeyGesture.ToggleDock, () => Dispatcher.UIThread.Post(App.ToggleDock), out var error))
        {
            _registered = true;
            return;
        }
        Snackbar.Error(Strings.Current.HotkeyFailed(Combo), error);
        App.Settings.Update(x => x with { GlobalHotkey = false });   // 켜지 못했으니 설정도 꺼 둔다(다시 켜 보게)
    }

    public void Dispose() => _hotkey.Dispose();
}

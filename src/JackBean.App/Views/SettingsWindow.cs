using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using JackBean.App.Tools;
using JackBean.App.Tray;
using JackBean.Domain;
using JackBean.Domain.Pet;
using JackBean.Domain.Settings;
using JackBean.Domain.Theme;
using JackBean.Services.CodeProfiles;

namespace JackBean.App.Views;

/// <summary>
/// 설정 창. 독립 윈도우다 (창 정책: 이 앱을 Avalonia로 옮기는 이유가 멀티 윈도우이고, 설정은 다른 창과 같이 띄워 두고
/// 바로 결과를 보는 편이 낫다). 앱에 하나만 열린다 — 이미 열려 있으면 앞으로 가져온다.
/// <para>
/// 구성은 규약(settings-screen.md)을 따른다: 왼쪽 구역 목록(좁으면 위쪽 탭) + 오른쪽 내용.
/// "외형" 구역은 모드 → 색 구성 → 글꼴 → 글자 크기 → 언어, "편집기" 구역은 F4로 여는 텍스트 편집기.
/// 바꾸는 즉시 적용되고(저장은 모아서) 열려 있는 모든 창이 같이 바뀐다. 문구가 언어마다 달라서 내용은 코드로 만들고,
/// 언어가 바뀌면 처음부터 다시 만든다.
/// </para>
/// </summary>
public sealed class SettingsWindow : Window
{
    const double WideBreakpoint = 700; // 이 폭 이상이면 왼쪽 구역 목록, 미만이면 위쪽 탭
    const double ControlHeight = 36;

    static SettingsWindow? _instance;

    /// <summary>설정 창을 연다. 이미 열려 있으면 앞으로 가져온다. <paramref name="origin"/>이 있는 모니터 가운데에 뜬다.</summary>
    public static void Open(Window origin)
    {
        if (_instance is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var window = new SettingsWindow();
        var screen = origin.Screens.ScreenFromWindow(origin) ?? origin.Screens.Primary;
        if (screen is not null)
        {
            var work = screen.WorkingArea;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = new PixelPoint(
                work.X + (int)((work.Width - window.Width * screen.Scaling) / 2),
                work.Y + (int)((work.Height - window.Height * screen.Scaling) / 2));
        }
        _instance = window;
        window.Show();
    }

    enum Section { Appearance, Memo, Behavior, Sync, Code }

    readonly Grid _root = new();
    readonly StackPanel _nav = new() { Spacing = 4 };
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    readonly Border _divider = new() { Width = 1 };
    readonly List<Action> _refreshers = [];
    Section _section = Section.Appearance;
    bool _memoReauth = App.NotesCloud.NeedsReauth;
    bool _wide = true;

    SettingsWindow()
    {
        Platform.TitleBarStyle.Attach(this, "AppBg");
        Width = 860;
        Height = 620;
        MinWidth = 420;
        MinHeight = 380;
        Title = Strings.Current.SettingsWindowTitle(AppIdentity.DisplayName);

        _divider.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppStroke"));
        _root.Children.Add(_nav);
        _root.Children.Add(_divider);
        _root.Children.Add(_scroll);
        Content = _root;

        Rebuild();
        ApplyLayout(Width);

        // 창 크기에 따라 구역 목록 위치를 바꾼다.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ClientSizeProperty) ApplyLayout(ClientSize.Width);
        };
        Strings.Changed += OnLanguageChanged;
        App.Settings.Changed += OnSettingsChanged;
        App.MemoSync.Changed += OnMemoSync;
        Closed += (_, _) =>
        {
            Strings.Changed -= OnLanguageChanged;
            App.Settings.Changed -= OnSettingsChanged;
            App.MemoSync.Changed -= OnMemoSync;
            _instance = null;
        };
    }

    void OnLanguageChanged() => Dispatcher.UIThread.Post(() =>
    {
        Title = Strings.Current.SettingsWindowTitle(AppIdentity.DisplayName);
        Rebuild();
    });

    void OnSettingsChanged(AppSettings _) => Dispatcher.UIThread.Post(() =>
    {
        foreach (var refresh in _refreshers) refresh();
    });

    // --- 배치 ---

    void ApplyLayout(double width)
    {
        _wide = width >= WideBreakpoint;
        _root.ColumnDefinitions.Clear();
        _root.RowDefinitions.Clear();
        if (_wide)
        {
            _root.ColumnDefinitions.Add(new ColumnDefinition(200, GridUnitType.Pixel));
            _root.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Pixel));
            _root.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            Grid.SetColumn(_nav, 0); Grid.SetRow(_nav, 0); Grid.SetColumnSpan(_nav, 1);
            Grid.SetColumn(_divider, 1); Grid.SetRow(_divider, 0); Grid.SetColumnSpan(_divider, 1);
            Grid.SetColumn(_scroll, 2); Grid.SetRow(_scroll, 0); Grid.SetColumnSpan(_scroll, 1);
            _divider.Width = 1; _divider.Height = double.NaN;
            _nav.Orientation = Orientation.Vertical;
            _nav.Margin = new Thickness(16, 24, 16, 16);
        }
        else
        {
            _root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Pixel));
            _root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
            Grid.SetColumn(_nav, 0); Grid.SetRow(_nav, 0); Grid.SetColumnSpan(_nav, 1);
            Grid.SetColumn(_divider, 0); Grid.SetRow(_divider, 1); Grid.SetColumnSpan(_divider, 1);
            Grid.SetColumn(_scroll, 0); Grid.SetRow(_scroll, 2); Grid.SetColumnSpan(_scroll, 1);
            _divider.Width = double.NaN; _divider.Height = 1;
            _nav.Orientation = Orientation.Horizontal;
            _nav.Margin = new Thickness(16, 12, 16, 8);
        }
        _scroll.Padding = _wide ? new Thickness(40, 32, 40, 32) : new Thickness(20, 16, 20, 24);
    }

    // --- 내용 ---

    void Rebuild()
    {
        _refreshers.Clear();
        _nav.Children.Clear();
        var s = Strings.Current;
        AddNavItem(Section.Appearance, s.SettingsSectionAppearance, "palette");
        AddNavItem(Section.Memo, s.SettingsSectionMemo, "note");
        if (HasBehaviorSettings) AddNavItem(Section.Behavior, s.SettingsSectionBehavior, "sliders");
        AddNavItem(Section.Sync, s.SettingsSectionSync, "cloud");   // 이 OS 에서 쓸 수 있는 동작 설정이 있을 때만
        if (OperatingSystem.IsWindows()) AddNavItem(Section.Code, s.SettingsCodeSection, "code");   // VS Code 프로필 도구는 아직 Windows 만

        var page = new StackPanel { Spacing = 8, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        if (_section == Section.Sync) BuildSync(page);
        else if (_section == Section.Code && OperatingSystem.IsWindows()) BuildCode(page);
        else if (_section == Section.Memo) BuildMemo(page);
        else if (_section == Section.Behavior && HasBehaviorSettings) BuildBehavior(page);
        else BuildAppearance(page);
        _scroll.Content = page;
        OnSettingsChanged(App.Settings.Value);
    }

    void AddNavItem(Section section, string label, string iconKey)
    {
        var button = new ToggleButton
        {
            Classes = { "nav" },
            IsChecked = _section == section,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        var icon = new Icons.DuoIcon { Icon = iconKey, Width = 20, Height = 20 };
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children = { icon, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } },
        };
        button.Click += (_, _) =>
        {
            _section = section;
            Rebuild();
        };
        _nav.Children.Add(button);
    }

    static TextBlock Heading(string text, bool first = false)
    {
        var block = new TextBlock { Text = text, FontWeight = FontWeight.Bold, Margin = new Thickness(0, first ? 0 : 20, 0, 4) };
        block.Bind(TextBlock.FontSizeProperty, Application.Current!.GetResourceObservable("FsMid"));
        return block;
    }

    /// <summary>확인용(--snapshot): "동작" 구역으로 넘어간다. 이 OS 에 그 구역이 없으면 아무것도 하지 않는다.</summary>
    internal void ShowBehavior()
    {
        if (!HasBehaviorSettings) return;
        _section = Section.Behavior;
        Rebuild();
    }

    /// <summary>
    /// "VS Code 프로필" 구역(Windows 만). 켜면 앱 목록에 `vscode-profile` 이 나타나 규칙에 연결할 수 있다. 실행 파일(`code.cmd`) 경로는
    /// 비워 두면 자동으로 찾는다 — 찾기·고르기·확인 버튼이 있다.
    /// </summary>
    void BuildCode(StackPanel page)
    {
        var s = Strings.Current;
        TextBlock Note(string text, bool danger = false)
        {
            var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
            note.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsSmall"));
            if (danger) note.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppDanger"));
            return note;
        }

        page.Children.Add(Heading(s.SettingsCodeSection, first: true));
        var toggle = new ToggleSwitch { IsChecked = App.Settings.Value.VsCodeProfileEnabled, OnContent = s.SettingsCodeToggle, OffContent = s.SettingsCodeToggle };
        toggle.IsCheckedChanged += (_, _) =>
        {
            var on = toggle.IsChecked == true;
            if (on == App.Settings.Value.VsCodeProfileEnabled) return;
            App.Settings.Update(x => x with { VsCodeProfileEnabled = on });
            App.NotifyPolicyChanged();   // 홈 창의 앱 목록을 다시 그린다(켜면 나타나고 끄면 사라진다)
        };
        _refreshers.Add(() => toggle.IsChecked = App.Settings.Value.VsCodeProfileEnabled);
        page.Children.Add(toggle);
        page.Children.Add(Note(s.SettingsCodeNote));

        page.Children.Add(Heading(s.SettingsCodePath));
        var box = new TextBox { Text = App.Settings.Value.VsCodePath ?? "", PlaceholderText = s.SettingsCodePathHint, Height = ControlHeight };
        box.Classes.Add("user");
        var status = Note("");
        void Save()
        {
            var text = (box.Text ?? "").Trim();
            var value = text.Length == 0 ? null : text;
            if (value != App.Settings.Value.VsCodePath) App.Settings.Update(x => x with { VsCodePath = value });
        }
        box.LostFocus += (_, _) => Save();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };

        var detect = new Button { Content = s.SettingsCodeDetect };
        detect.Click += (_, _) =>
        {
            status.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AppTextMid"));
            if (CodeLocator.Discover() is { } found)
            {
                box.Text = found;
                Save();
                status.Text = s.SettingsCodeDetected(found);
            }
            else status.Text = s.SettingsCodeNotFound;
        };
        var browse = new Button { Content = s.SettingsCodeBrowse };
        browse.Click += async (_, _) =>
        {
            var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false });
            if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
            {
                box.Text = path;
                Save();
            }
        };
        var check = new Button { Content = s.SettingsCodeCheck };
        check.Click += async (_, _) =>
        {
            Save();
            check.IsEnabled = false;
            try
            {
                var cli = new VsCodeCli(new SystemProcessRunner(), VsCodeProfileTool.ResolveCodePath(box.Text));
                var r = await cli.VersionAsync();
                status.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(r.Ok ? "AppTextMid" : "AppDanger"));
                status.Text = r.Ok ? s.SettingsCodeCheckOk(r.Value!) : s.SettingsCodeCheckFailed(r.Error!.Message);
            }
            finally { check.IsEnabled = true; }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), ColumnSpacing = 8 };
        var buttons = new Control[] { box, detect, browse, check };
        for (var i = 0; i < buttons.Length; i++) { Grid.SetColumn(buttons[i], i); row.Children.Add(buttons[i]); }
        page.Children.Add(row);
        page.Children.Add(status);

        // 사용자 규칙 파일(프로젝트 유형 추가·덮어쓰기): 없으면 빈 틀을 만들어 내장 텍스트 에디터로 연다. 분석할 때마다 다시 읽으므로 저장하면 바로 반영된다.
        page.Children.Add(Heading(s.SettingsCodeRules));
        var openRules = new Button { Content = s.SettingsCodeRulesOpen, HorizontalAlignment = HorizontalAlignment.Left };
        openRules.Click += async (_, _) =>
        {
            openRules.IsEnabled = false;
            try
            {
                var file = await new CodeProfileRulesStore(App.PolicyStore.Directory).EnsureUserFileAsync();
                if (!file.Ok) Notifications.Snackbar.Error(s.SettingsCodeRulesFailed(file.Error!.Message), file.Error.Message);
                else await App.Tools.OpenAsync(ToolRegistry.Scheme + "text-editor", file.Value!);
            }
            catch (Exception e)
            {
                Notifications.Snackbar.Error(s.SettingsCodeRulesFailed(e.Message), e.ToString());
            }
            finally { openRules.IsEnabled = true; }
        };
        page.Children.Add(openRules);
        page.Children.Add(Note(s.SettingsCodeRulesNote));
    }

    void BuildSync(StackPanel page)
    {
        var s = Strings.Current;
        TextBlock Small(string text, double opacity = 0.8)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity };
            t.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsSmall"));
            return t;
        }

        page.Children.Add(Heading(s.SyncTitle, first: true));
        page.Children.Add(new TextBlock { Text = s.SyncDescription, TextWrapping = TextWrapping.Wrap });

        var drive = App.Drive;
        if (!drive.Configured) page.Children.Add(Small(s.SyncNotConfigured));

        // GitHub 와 맞추던 PC 는 먼저 옮긴다(옮기면서 Google 에도 로그인한다).
        if (drive.NeedsMove)
        {
            var repo = App.Migration.Repo!;
            page.Children.Add(Heading(s.SyncMoveTitle));
            page.Children.Add(new TextBlock { Text = s.SyncMoveNote(repo), TextWrapping = TextWrapping.Wrap });
            var move = new Button { Content = App.SyncRunning ? s.SyncMoving : s.SyncMove, IsEnabled = drive.Configured && !App.SyncRunning };
            move.Classes.Add("accent");
            move.Click += async (_, _) =>
            {
                if ((!drive.LoggedIn || drive.NeedsReauth) && !await Dialogs.GoogleLoginDialog.ShowAsync(this)) { Rebuild(); return; }
                if (!App.Migration.LoggedIn && !await Dialogs.GitHubLoginDialog.ShowAsync(this)) { Rebuild(); return; }
                await App.MoveToDriveAsync();
            };
            var skip = new Button { Content = s.SyncSkip, IsEnabled = drive.Configured && !App.SyncRunning };
            skip.Click += async (_, _) =>
            {
                var choice = await Dialogs.MessageDialog.ShowAsync(this, s.SyncMoveTitle, s.SyncSkipConfirm(repo), [s.SyncSkip.TrimEnd('…'), s.CommonCancel], defaultIndex: 1, cancelIndex: 1);
                if (choice != 0) return;
                App.Migration.Skip();
                if (!drive.LoggedIn) await Dialogs.GoogleLoginDialog.ShowAsync(this);
                Rebuild();
            };
            page.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { move, skip } });
        }

        // 로그인
        if (drive.LoggedIn)
        {
            page.Children.Add(Heading(s.SyncSignIn));
            page.Children.Add(new TextBlock { Text = s.SyncSignedInAs(drive.Account!), TextWrapping = TextWrapping.Wrap });
            var signOut = new Button { Content = s.SyncSignOut, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !App.SyncRunning };
            signOut.Click += (_, _) => { drive.SignOut(); Rebuild(); };
            page.Children.Add(signOut);
            if (!drive.TokenPersistent) page.Children.Add(Small(s.SyncNoSecureStore));
        }
        if (drive.Configured && !drive.NeedsMove && (!drive.LoggedIn || drive.NeedsReauth))
        {
            if (drive.NeedsReauth)
            {
                var warn = new TextBlock { Text = s.SyncReauth, TextWrapping = TextWrapping.Wrap };
                warn.Classes.Add("failed");
                page.Children.Add(warn);
            }
            var signIn = new Button { Content = s.SyncSignIn, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
            signIn.Classes.Add("accent");
            signIn.Click += async (_, _) => { if (await Dialogs.GoogleLoginDialog.ShowAsync(this)) Rebuild(); };
            page.Children.Add(signIn);
        }

        // 동기화
        var syncButton = new Button { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
        syncButton.Classes.Add("accent");
        var status = Small("");
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        summary.Classes.Add("user");
        void Refresh()
        {
            syncButton.Content = App.SyncRunning ? s.SyncRunning : s.SyncNow;
            syncButton.IsEnabled = drive.CanSync && !App.SyncRunning;
            var last = App.Settings.Value.SyncLastAt;
            status.Text = last is { } at ? s.SyncLast(at.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture)) : s.SyncNever;
            summary.Text = App.LastSyncSummary ?? "";
            summary.IsVisible = summary.Text.Length > 0;
        }
        syncButton.Click += async (_, _) => await App.SyncNowAsync();
        Action onSync = () => Dispatcher.UIThread.Post(() => { if (_section == Section.Sync) Rebuild(); });   // 동기화가 끝나면 로그인 상태(만료 등)까지 다시 그린다
        App.SyncChanged += onSync;
        Closed += (_, _) => App.SyncChanged -= onSync;
        _refreshers.Add(Refresh);
        Refresh();
        if (!drive.NeedsMove) page.Children.Add(syncButton);   // 옮기기 전에는 누를 수 없는 버튼을 보이지 않는다
        page.Children.Add(status);
        page.Children.Add(summary);
        page.Children.Add(Small(s.SyncOsNote, 0.7));
    }

    static bool HasBehaviorSettings => true;   // 사용 팁 스위치는 어느 OS 에나 있다

    /// <summary>확인용(--snapshot): "동기화" 구역으로 넘어간다.</summary>
    /// <summary>확인용(--snapshot): "VS Code 프로필" 구역(Windows 만).</summary>
    internal void ShowCode()
    {
        if (!OperatingSystem.IsWindows()) return;
        _section = Section.Code;
        Rebuild();
    }

    /// <summary>"메모" 구역을 연다 — 메모 보드의 설정 단추.</summary>
    public static void OpenMemo(Window owner)
    {
        Open(owner);
        if (_instance is not { } window || window._section == Section.Memo) return;
        window._section = Section.Memo;
        window.Rebuild();
    }

    /// <summary>확인용(--snapshot): "메모" 구역을 다시 만들고 맨 아래(동기화)를 보인다.</summary>
    internal void ShowMemoSync()
    {
        _section = Section.Memo;
        Rebuild();
        Dispatcher.UIThread.Post(_scroll.ScrollToEnd, DispatcherPriority.Background);
    }

    internal void ShowSync()
    {
        _section = Section.Sync;
        Rebuild();
    }

    void BuildBehavior(StackPanel page)
    {
        var s = Strings.Current;
        var first = true;
        TextBlock Note(string text)
        {
            var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
            note.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsSmall"));
            return note;
        }

        page.Children.Add(Heading(s.SettingsPet, first: first));
        first = false;
        var pet = new ToggleSwitch { IsChecked = App.Settings.Value.PetEnabled, OnContent = s.SettingsPetToggle, OffContent = s.SettingsPetToggle };
        pet.IsCheckedChanged += (_, _) =>
        {
            var on = pet.IsChecked == true;
            if (on != App.Settings.Value.PetEnabled) App.Settings.Update(x => x with { PetEnabled = on });
        };
        _refreshers.Add(() => pet.IsChecked = App.Settings.Value.PetEnabled);   // 펫·독 메뉴에서 바꿔도 따라간다
        page.Children.Add(pet);
        var kinds = Segmented(
            [(s.PetBean, PetKind.Bean), (s.PetCat, PetKind.Cat), (s.PetBicolor, PetKind.Bicolor), (s.PetDog, PetKind.Dog), (s.PetPoodle, PetKind.Poodle)],
            () => App.Settings.Value.PetKind,
            v => App.Settings.Update(x => x with { PetKind = v }));
        kinds.IsEnabled = App.Settings.Value.PetEnabled;
        _refreshers.Add(() => kinds.IsEnabled = App.Settings.Value.PetEnabled);
        page.Children.Add(kinds);
        var pin = new ToggleSwitch { IsChecked = App.Settings.Value.PetPinned, IsEnabled = App.Settings.Value.PetEnabled, OnContent = s.SettingsPetPin, OffContent = s.SettingsPetPin };
        pin.IsCheckedChanged += (_, _) =>
        {
            var on = pin.IsChecked == true;
            if (on != App.Settings.Value.PetPinned) App.Settings.Update(x => on ? x.PinPet(x.PetPinMinutes, DateTimeOffset.Now) : x.UnpinPet());
        };
        _refreshers.Add(() => (pin.IsChecked, pin.IsEnabled) = (App.Settings.Value.PetPinned, App.Settings.Value.PetEnabled));
        page.Children.Add(pin);
        var pinTimes = Segmented(
            [.. AppSettings.PetPinChoices.Select(m => (s.PetPinTime(m), m))],
            () => App.Settings.Value.PetPinMinutes,
            v => App.Settings.Update(x => x.PinPet(v, DateTimeOffset.Now)));
        void EnablePinTimes() => pinTimes.IsEnabled = App.Settings.Value is { PetEnabled: true, PetPinned: true };
        EnablePinTimes();
        _refreshers.Add(EnablePinTimes);
        page.Children.Add(pinTimes);
        page.Children.Add(Note(s.SettingsPetNote));

        if (App.Startup.IsSupported)
        {
            page.Children.Add(Heading(s.SettingsStartup, first: first));
            var startup = new ToggleSwitch { IsChecked = App.Startup.IsEnabled(), OnContent = s.SettingsStartupToggle, OffContent = s.SettingsStartupToggle };
            var syncing = false;
            startup.IsCheckedChanged += (_, _) =>
            {
                if (syncing) return;
                var on = startup.IsChecked == true;
                if (App.Startup.SetEnabled(on, out var error)) return;
                Notifications.Snackbar.Error(Strings.Current.StartupFailed(error ?? ""));
                syncing = true;                                  // 바꾸지 못했으니 스위치를 원래대로 돌린다
                startup.IsChecked = App.Startup.IsEnabled();
                syncing = false;
            };
            page.Children.Add(startup);
            page.Children.Add(Note(s.SettingsStartupNote));
        }

        if (App.Hotkeys.IsSupported)
        {
            page.Children.Add(Heading(s.SettingsHotkey, first: first));
            first = false;
            var toggle = new ToggleSwitch { IsChecked = App.Settings.Value.GlobalHotkey, OnContent = s.SettingsHotkeyToggle(HotkeyService.Combo), OffContent = s.SettingsHotkeyToggle(HotkeyService.Combo) };
            toggle.IsCheckedChanged += (_, _) =>
            {
                var on = toggle.IsChecked == true;
                if (on != App.Settings.Value.GlobalHotkey) App.Settings.Update(x => x with { GlobalHotkey = on });
            };
            _refreshers.Add(() => toggle.IsChecked = App.Settings.Value.GlobalHotkey);   // 켜지 못해 설정이 다시 꺼지면 스위치도 따라간다
            page.Children.Add(toggle);
            page.Children.Add(Note(s.SettingsHotkeyNote));
        }

        page.Children.Add(Heading(s.SettingsTips, first: first));
        var tips = new ToggleSwitch { IsChecked = App.Settings.Value.StartupTips, OnContent = s.SettingsTipsToggle, OffContent = s.SettingsTipsToggle };
        tips.IsCheckedChanged += (_, _) =>
        {
            var on = tips.IsChecked == true;
            if (on != App.Settings.Value.StartupTips) App.Settings.Update(x => x with { StartupTips = on });
        };
        _refreshers.Add(() => tips.IsChecked = App.Settings.Value.StartupTips);   // 말풍선의 [다시 보지 않기]로 꺼도 따라간다
        page.Children.Add(tips);
        page.Children.Add(Note(s.SettingsTipsNote));

        page.Children.Add(Heading(s.SettingsRecent));
        var recent = new ToggleSwitch { IsChecked = App.Settings.Value.RecentHistory, OnContent = s.SettingsRecentToggle, OffContent = s.SettingsRecentToggle };
        recent.IsCheckedChanged += (_, _) =>
        {
            var on = recent.IsChecked == true;
            if (on != App.Settings.Value.RecentHistory) App.Settings.Update(x => x with { RecentHistory = on });
        };
        _refreshers.Add(() => recent.IsChecked = App.Settings.Value.RecentHistory);
        page.Children.Add(recent);
        page.Children.Add(Note(s.SettingsRecentNote));
    }

    void BuildAppearance(StackPanel page)
    {
        var s = Strings.Current;

        page.Children.Add(Heading(s.SettingsMode, first: true));
        page.Children.Add(Segmented(
            [(s.SettingsModeSystem, ThemeMode.System), (s.ThemeLight, ThemeMode.Light), (s.ThemeDark, ThemeMode.Dark)],
            () => App.Settings.Value.Theme,
            v => App.Settings.Update(x => x with { Theme = v })));

        page.Children.Add(Heading(s.SettingsPalette));
        page.Children.Add(PaletteChips());

        page.Children.Add(Heading(s.SettingsFont));
        page.Children.Add(FontPicker(() => App.Settings.Value.UiFontFamily, name => App.Settings.Update(x => x with { UiFontFamily = name }), s.FontDefaultOption(ThemeService.DefaultFontName), "AppFont", offerBundled: false));

        page.Children.Add(Heading(s.SettingsFontSize));
        page.Children.Add(ScaleSlider(() => App.Settings.Value.TextScale, v => App.Settings.Update(x => x.WithTextScale(v)), s.SettingsFontSizeHint));

        page.Children.Add(Heading(s.SettingsLanguage));
        page.Children.Add(Segmented<AppLocale?>(
            [(s.LanguageSystemShort, null), ("한국어", AppLocale.Korean), ("English", AppLocale.English)],
            () => App.Settings.Value.Locale,
            v => App.Settings.Update(x => x with { Locale = v })));
    }

    /// <summary>메모 내용과 적는 칸의 글꼴·크기. 아래 보기 글이 고른 대로 바로 바뀐다.</summary>
    void BuildMemo(StackPanel page)
    {
        var s = Strings.Current;
        page.Children.Add(Heading(s.SettingsMemoFont, first: true));
        page.Children.Add(FontPicker(() => App.Settings.Value.MemoFontFamily, name => App.Settings.Update(x => x with { MemoFontFamily = name }), s.FontSystemOption, "AppUserFont", offerBundled: true));
        page.Children.Add(Heading(s.SettingsMemoFontSize));
        page.Children.Add(ScaleSlider(() => App.Settings.Value.MemoTextScale, v => App.Settings.Update(x => x.WithMemoTextScale(v)), s.SettingsMemoFontSizeHint));

        var sample = new TextBlock { Text = s.SettingsMemoSample, TextWrapping = TextWrapping.Wrap, Classes = { "memo" } };
        sample.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsMemo"));
        var frame = new Border { Child = sample, Padding = new Thickness(14, 12), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 12, 0, 0), MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left };
        frame.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStroke"));
        page.Children.Add(frame);
        BuildMemoSync(page);
    }

    /// <summary>메모를 폰 앱과 같은 Google Drive 폴더에 맞춘다. 정책 동기화("동기화" 구역)와 로그인이 따로다.</summary>
    void BuildMemoSync(StackPanel page)
    {
        var s = Strings.Current;
        var (cloud, sync) = (App.NotesCloud, App.MemoSync);
        TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
        page.Children.Add(Heading(s.MemoSyncTitle));
        page.Children.Add(Text(cloud.Configured ? s.MemoSyncDescription : s.SyncNotConfigured));

        if (!cloud.LoggedIn && cloud.CanImport)
        {
            // 로그인하기 전에만: 이 앱에 무엇이든 생기면 가져올 수 없다.
            page.Children.Add(Text(s.MemoImportNote));
            var import = new Button { Classes = { "outlined" }, Content = s.MemoImport, HorizontalAlignment = HorizontalAlignment.Left };
            import.Click += async (_, _) =>
            {
                import.IsEnabled = false;
                try { Notifications.Snackbar.Info(s.MemoImported((await cloud.ImportAsync()).Notes)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Notifications.Snackbar.Error(s.MemoImportFailed(e.Message)); }
                Rebuild();
            };
            page.Children.Add(import);
        }
        if (!cloud.Configured) return;

        if (cloud.LoggedIn) page.Children.Add(Text(s.SyncSignedInAs(cloud.Account!)));
        if (cloud.LoggedIn && !cloud.TokenPersistent) page.Children.Add(Text(s.SyncNoSecureStore));
        if (cloud.NeedsReauth)
        {
            var warn = Text(s.SyncReauth);
            warn.Classes.Add("failed");
            page.Children.Add(warn);
        }
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        page.Children.Add(row);
        if (!cloud.LoggedIn || cloud.NeedsReauth)
        {
            var signIn = new Button { Classes = { "accent" }, Content = s.SyncSignIn };
            signIn.Click += async (_, _) =>
            {
                if (!await Dialogs.GoogleLoginDialog.ShowForMemosAsync(this)) return;
                sync.Reset();
                Rebuild();
                await sync.NowAsync();   // 로그인한 까닭이 메모를 맞추려는 것이다
            };
            row.Children.Add(signIn);
        }
        if (!cloud.LoggedIn) return;

        var now = new Button();
        if (!cloud.NeedsReauth) now.Classes.Add("accent");
        now.Click += async (_, _) => await sync.NowAsync();
        var signOut = new Button { Content = s.SyncSignOut };
        signOut.Click += (_, _) => { cloud.SignOut(); sync.Reset(); Rebuild(); };
        if (!cloud.NeedsReauth) row.Children.Add(now);
        row.Children.Add(signOut);
        var status = Text("");
        page.Children.Add(status);
        void Refresh()
        {
            now.Content = sync.Running ? s.SyncRunning : s.SyncNow;
            now.IsEnabled = signOut.IsEnabled = !sync.Running;
            status.Text = sync.Summary is { } last && !sync.Running ? (sync.Failed ? last : $"{sync.Status}\n{last}") : sync.Status;
        }
        _refreshers.Add(Refresh);
        Refresh();

        var auto = new ToggleSwitch { IsChecked = App.Settings.Value.MemoAutoSync, OnContent = s.MemoSyncAuto, OffContent = s.MemoSyncAuto };
        auto.IsCheckedChanged += (_, _) => { if (auto.IsChecked is { } on && on != App.Settings.Value.MemoAutoSync) App.Settings.Update(x => x with { MemoAutoSync = on }); };
        page.Children.Add(auto);
        page.Children.Add(Text(s.MemoSyncAutoHint));
    }

    /// <summary>메모 동기화의 상태만 고친다. 로그인이 풀렸을 때만 구역을 다시 만든다 — 글꼴을 고르는 중에 화면이 튀지 않게.</summary>
    void OnMemoSync()
    {
        if (_section != Section.Memo) return;
        if (App.NotesCloud.NeedsReauth != _memoReauth) { _memoReauth = App.NotesCloud.NeedsReauth; Rebuild(); }
        else foreach (var refresh in _refreshers.ToList()) refresh();
    }

    /// <summary>글자 크기 슬라이더 (80%~160%, 5% 단위). 끌 때마다 바로 적용되고 저장된다.</summary>
    Control ScaleSlider(Func<double> get, Action<double> set, string hintText)
    {
        var slider = new Slider
        {
            Minimum = TextScales.Min,
            Maximum = TextScales.Max,
            TickFrequency = TextScales.Step,
            IsSnapToTickEnabled = true,
            Width = 360,
            Value = get(),
        };
        var percent = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Width = 56, TextAlignment = TextAlignment.Right };
        void ShowPercent() => percent.Text = $"{Math.Round(slider.Value * 100):0}%";
        ShowPercent();
        slider.ValueChanged += (_, _) =>
        {
            ShowPercent();
            var scale = TextScales.Snap(slider.Value);
            if (scale != get()) set(scale);
        };
        var hint = new TextBlock { Text = hintText, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
        hint.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsSmall"));
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { slider, percent } },
                hint,
            },
        };
    }

    /// <summary>
    /// 여러 선택지 중 하나를 고르는 가로 버튼 묶음 (Flutter의 SegmentedButton): 바깥이 알약 모양으로 둥글고, 칸 사이에는 가는 구분선,
    /// 고른 칸은 주색으로 칠한다.
    /// </summary>
    Control Segmented<T>((string Label, T Value)[] options, Func<T> current, Action<T> pick)
    {
        var buttons = new List<(ToggleButton Button, T Value)>();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < options.Length; i++)
        {
            var (label, value) = options[i];
            if (i > 0)
            {
                var divider = new Border { Width = 1 };
                divider.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppStrokeStrong"));
                row.Children.Add(divider);
            }
            var button = new ToggleButton
            {
                Classes = { "seg" },
                Height = ControlHeight - 2,
                Content = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center },
            };
            UiScale.Enable(button);
            button.Click += (_, _) => pick(value);
            buttons.Add((button, value));
            row.Children.Add(button);
        }
        void Refresh()
        {
            var now = current();
            // 선택은 주색으로 칠해서 알린다 (체크 아이콘은 자리만 차지해서 뺐다).
            foreach (var (button, value) in buttons)
                button.IsChecked = EqualityComparer<T>.Default.Equals(value, now);
        }
        _refreshers.Add(Refresh);
        var frame = new Border { Classes = { "segframe" }, Child = row, HorizontalAlignment = HorizontalAlignment.Left };
        return frame;
    }

    Control PaletteChips()
    {
        var s = Strings.Current;
        var names = new Dictionary<ColorPalette, string>
        {
            [ColorPalette.Saturn] = s.PaletteSaturn, [ColorPalette.Teal] = s.PaletteTeal, [ColorPalette.Amber] = s.PaletteAmber,
            [ColorPalette.Rose] = s.PaletteRose, [ColorPalette.Slate] = s.PaletteSlate, [ColorPalette.HighContrast] = s.PaletteHighContrast,
        };
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        var chips = new List<(ToggleButton Chip, ColorPalette Value)>();
        foreach (var palette in Enum.GetValues<ColorPalette>())
        {
            var dark = ThemeService.IsDark(Application.Current!);
            var dot = new Avalonia.Controls.Shapes.Ellipse
            {
                Width = 14, Height = 14,
                Fill = new SolidColorBrush(Color.FromUInt32(dark ? palette.DarkPrimary() : palette.LightPrimary())),
            };
            var chip = new ToggleButton
            {
                Classes = { "chip" },
                Height = ControlHeight,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { dot, new TextBlock { Text = names[palette], VerticalAlignment = VerticalAlignment.Center } },
                },
            };
            UiScale.Enable(chip);
            chip.Click += (_, _) => App.Settings.Update(x => x with { Palette = palette });
            chips.Add((chip, palette));
            wrap.Children.Add(chip);
        }
        _refreshers.Add(() =>
        {
            foreach (var (chip, value) in chips) chip.IsChecked = value == App.Settings.Value.Palette;
        });
        return wrap;
    }

    /// <summary>
    /// 글꼴 고르기. 첫 항목은 기본 글꼴(고르면 null 을 적는다)이고, 메모는 번들 글꼴(Gowun Dodum)도 고를 수 있다. 그 아래에 시스템에 설치된 글꼴이 이름 순으로 나온다.
    /// 글꼴이 수백 개일 수 있어 위쪽에 검색 칸을 두고, 각 이름은 <b>자기 글꼴로</b> 그려서 어떤 모양인지 바로 보인다.
    /// </summary>
    Control FontPicker(Func<string?> get, Action<string?> set, string defaultLabel, string defaultResource, bool offerBundled)
    {
        var s = Strings.Current;
        var button = UiScale.Enable(new Button { Classes = { "picker" }, Height = ControlHeight, MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left });
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var arrow = new Icons.DuoIcon { Icon = "caret-down", Width = 14, Height = 14 };
        button.Content = new DockPanel { LastChildFill = true, Children = { arrow, label } };
        DockPanel.SetDock(arrow, Dock.Right);
        arrow.Margin = new Thickness(8, 0, 0, 0);

        var systemFonts = FontManager.Current.SystemFonts.Select(f => f.Name).Distinct()
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (offerBundled) { systemFonts.Remove(ThemeService.DefaultFontName); systemFonts.Insert(0, ThemeService.DefaultFontName); }
        FontFamily Family(string name) => name.Length == 0 ? Application.Current!.FindResource(defaultResource) as FontFamily ?? FontFamily.Default
            : name == ThemeService.DefaultFontName ? new FontFamily(ThemeService.DefaultFontUri) : new FontFamily(name);

        var search = new TextBox { PlaceholderText = s.FontSearchHint, Margin = new Thickness(0, 0, 0, 6) };
        var list = new ListBox { Height = 320, Width = 340, Classes = { "fonts" } };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((name, _) =>
        {
            // 목록이 스크롤되며 행을 재활용할 때 데이터가 비어 있는 채로 템플릿이 불린다. 그때는 빈 글자만 돌려준다.
            if (name is null) return new TextBlock();
            return new TextBlock { Text = name.Length == 0 ? defaultLabel : name, FontFamily = Family(name) };
        });
        void Fill()
        {
            var query = search.Text?.Trim() ?? "";
            var items = new List<string>();
            if (query.Length == 0) items.Add(""); // 첫 항목: 기본 글꼴
            items.AddRange(systemFonts.Where(n => n.Contains(query, StringComparison.CurrentCultureIgnoreCase)));
            list.ItemsSource = items;
        }
        Fill();
        search.TextChanged += (_, _) => Fill();

        var flyout = new Flyout { Content = new StackPanel { Children = { search, list } }, Placement = PlacementMode.BottomEdgeAlignedLeft };
        button.Flyout = flyout;
        list.SelectionChanged += (_, e) =>
        {
            if (e.AddedItems.Count == 0 || e.AddedItems[0] is not string picked) return;
            set(picked.Length == 0 ? null : picked);
            list.SelectedItem = null;
            flyout.Hide();
        };
        flyout.Closed += (_, _) => { search.Text = ""; Fill(); };
        flyout.Opened += (_, _) => search.Focus();

        _refreshers.Add(() =>
        {
            var name = get() is { } chosen && !string.IsNullOrWhiteSpace(chosen) && (offerBundled || chosen != ThemeService.DefaultFontName) ? chosen : "";
            // 고른 글꼴 이름도 그 글꼴로 보여 준다.
            label.Text = name.Length == 0 ? defaultLabel : name;
            label.FontFamily = Family(name);
        });
        return button;
    }
}

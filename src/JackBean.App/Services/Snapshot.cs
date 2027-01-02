using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JackBean.App.Tools;
using JackBean.App.Views;
using JackBean.App.Windows;
using JackBean.Domain.Settings;
using JackBean.Domain.Theme;
using JackBean.Services.CodeProfiles;

namespace JackBean.App;

/// <summary>
/// 확인용: `--snapshot &lt;폴더&gt;` 로 실행하면 모드·색 구성·글자 크기·언어를 바꿔 가며 홈·설정·정보 창을 PNG 로 저장하고 끝난다.
/// 화면 캡처 없이(가려지거나 다른 모니터에 걸리는 일 없이) 실행 중 설정 변경이 열린 창에 반영되는 것까지 눈으로 볼 수 있다.
/// 설정 파일을 바꾸므로 HOME 을 임시 폴더로 돌려서 실행한다.
/// </summary>
static class Snapshot
{
    public static async Task RunAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        if (Environment.GetCommandLineArgs().Contains("--notes"))   // 메모 화면만(빨리)
        {
            await Task.Delay(500);
            try { await Dispatcher.UIThread.InvokeAsync(() => NoteShotsAsync(dir)); }
            catch (Exception e) { await File.WriteAllTextAsync(Path.Combine(dir, "notes-error.txt"), e.ToString()); }   // 안 그러면 조용히 멈춰 있는다
            App.Quit();
            return;
        }
        var configs = new (string Name, ThemeMode Mode, ColorPalette Palette, double Scale, AppLocale? Lang)[]
        {
            ("dark-saturn-en", ThemeMode.Dark, ColorPalette.Saturn, 1.0, AppLocale.English),   // README 스크린샷(영어)
            ("light-saturn-en", ThemeMode.Light, ColorPalette.Saturn, 1.0, AppLocale.English),
            ("dark-saturn", ThemeMode.Dark, ColorPalette.Saturn, 1.0, AppLocale.Korean),
            ("light-saturn", ThemeMode.Light, ColorPalette.Saturn, 1.0, AppLocale.Korean),
            ("dark-rose-large-en", ThemeMode.Dark, ColorPalette.Rose, 1.3, AppLocale.English),
            ("light-teal-small", ThemeMode.Light, ColorPalette.Teal, 0.85, AppLocale.Korean),
            ("dark-contrast", ThemeMode.Dark, ColorPalette.HighContrast, 1.0, AppLocale.Korean),
            ("light-contrast", ThemeMode.Light, ColorPalette.HighContrast, 1.0, AppLocale.Korean),
        };
        // 창을 먼저 연 채로 설정을 바꿔서 "열린 창에 즉시 반영"도 함께 확인한다.
        App.OpenHome();
        var dock = App.Companion!.Anchor;
        foreach (var kind in Enum.GetValues<Domain.Pet.PetKind>())
            Pet.PetSprite.SavePoses(kind, Path.Combine(dir, $"pet-poses-{kind.ToString().ToLowerInvariant()}.png"));
        SettingsWindow.Open(dock);
        Dialogs.AboutDialog.Open(dock);
        // 규칙 편집 창은 파일 형식 구역으로 열고, 예시 규칙 몇 개를 미리 넣는다(임시 HOME 이라 실제 정책은 건드리지 않는다).
        await App.PolicyStore.LoadAsync();
        await App.PolicyStore.UpsertAppAsync(new Services.AppUpsert("viewer", "viewer.exe", ["{path}"]));
        await App.PolicyStore.UpsertRuleAsync(new Services.RuleEdit("image", Domain.Policy.RuleCondition.Extension(Domain.Policy.ExtensionGroups.Find("image")!.Extensions)!, ["viewer", "default"]));
        await App.PolicyStore.UpsertRuleAsync(new Services.RuleEdit("pdf", Domain.Policy.RuleCondition.Extension(["pdf"])!, ["default"]));
        App.NotifyPolicyChanged();
        AppsEditorWindow.Open(dock);
        RulesEditorWindow.Open(dock, RulesEditorSection.Files, "video");   // 홈 창에서 규칙 줄을 눌렀을 때처럼 그 규칙을 고른다
        Notifications.Snackbar.Error(Strings.Current.DockOpenFailed("D:/작업/보고서 최종.pdf 을(를) 실행하지 못했습니다 — 파일 형식과 연결된 앱이 없습니다"), "System.ComponentModel.Win32Exception: 지정된 파일을 찾을 수 없습니다");
        // 텍스트 에디터(구문 강조 포함): 예시 C# 파일을 연다.
        var sample = Path.Combine(dir, "Sample.cs");
        File.WriteAllText(sample, """
        using System;

        namespace Demo;

        /// <summary>Greets someone.</summary>
        public static class Greeter
        {
            public static string Hello(string name) => $"Hello, {name}!"; // 42
        }
        """);
        await App.Tools.OpenAsync("jackbean:text-editor", sample);
        foreach (var w in ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows.OfType<HomeWindow>()) w.Height = 1100;   // 카드가 다 보이게
        await Task.Delay(800);
        foreach (var c in configs)
        {
            App.Settings.Update(s => (s with { Theme = c.Mode, Palette = c.Palette, Locale = c.Lang }).WithTextScale(c.Scale));
            await Task.Delay(900);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                foreach (var w in ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows)
                    if (w is not DockWindow) Save(w, Path.Combine(dir, $"{c.Name}-{w.GetType().Name}.png"));
            });
        }
        // 설정 창의 "동작" 구역(전역 단축키 스위치)도 한 장 남긴다.
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var settingsWindow = ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows.OfType<SettingsWindow>().FirstOrDefault();
            if (settingsWindow == null) return;
            settingsWindow.ShowBehavior();
            await Task.Delay(500);
            Save(settingsWindow, Path.Combine(dir, "behavior-SettingsWindow.png"));
            App.Settings.Update(x => x with { PetEnabled = true, PetKind = Domain.Pet.PetKind.Cat });
            await Task.Delay(500);
            Save(settingsWindow, Path.Combine(dir, "behavior-pet-SettingsWindow.png"));
            App.Settings.Update(x => x with { PetEnabled = false, PetKind = Domain.Pet.PetKind.Bean });
            App.Settings.Update(x => x with { SyncRepo = "octo/jacksbean-policy", SyncLastAt = DateTimeOffset.Now.AddMinutes(-3) });
            settingsWindow.ShowCode();
            await Task.Delay(500);
            Save(settingsWindow, Path.Combine(dir, "code-SettingsWindow.png"));
            settingsWindow.ShowSync();
            await Task.Delay(500);
            Save(settingsWindow, Path.Combine(dir, "sync-SettingsWindow.png"));
            App.Settings.Update(x => x with { SyncRepo = null });
            settingsWindow.ShowSync();
            await Task.Delay(500);
            Save(settingsWindow, Path.Combine(dir, "sync-off-SettingsWindow.png"));
            // Google 로그인 창. 진짜 브라우저를 열지 않게, 값이 들어 있는 빌드에서는 찍지 않는다.
            if (!App.Drive.Configured)
            {
                _ = Dialogs.GoogleLoginDialog.ShowAsync(settingsWindow);
                await Task.Delay(600);
                var google = ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows.OfType<Dialogs.GoogleLoginDialog>().FirstOrDefault();
                if (google != null) { Save(google, Path.Combine(dir, "login-GoogleLoginDialog.png")); google.CloseFromState(); }
            }
            // 로그인 창(이 빌드에 Client ID 가 없으면 토큰 입력만 보인다).
            _ = Dialogs.GitHubLoginDialog.ShowAsync(settingsWindow);
            await Task.Delay(600);
            var login = ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows.OfType<Dialogs.GitHubLoginDialog>().FirstOrDefault();
            if (login != null) { Save(login, Path.Combine(dir, "login-GitHubLoginDialog.png")); login.CloseFromState(); }
        });
        await Dispatcher.UIThread.InvokeAsync(() => PetShotsAsync(dir));
        await Dispatcher.UIThread.InvokeAsync(() => NoteShotsAsync(dir));
        await CodeProfileShotsAsync(dir);
        App.Quit();
    }

    /// <summary>펫을 켜고, 폴더를 놓았을 때 화면 맨 아래에서 독의 앱 고르기로 바뀌었다가 펫으로 돌아오는지. 창 자리는 `pet.txt` 에 남긴다. 독은 사진으로 남기지 않는다 — RenderTargetBitmap 이 독의 글자를 두 배로 그려 실제와 다르다(화면은 정상).</summary>
    static async Task PetShotsAsync(string dir)
    {
        var companion = App.Companion!;
        var savedDock = App.Settings.Value.Dock;
        var log = new List<string>();
        void Note(string step)
        {
            var w = companion.Anchor;
            log.Add($"{step}: {w.GetType().Name} visible={w.IsVisible} at={w.Position} size={w.Bounds.Size} work={w.Screens.Primary?.WorkingArea}");
        }
        App.Settings.Update(x => x with { PetEnabled = true });
        await Task.Delay(2500);
        Note("roaming");
        Save(companion.Anchor, Path.Combine(dir, "pet-PetWindow.png"));
        foreach (var kind in Enum.GetValues<Domain.Pet.PetKind>().Where(k => k != Domain.Pet.PetKind.Bean))   // 같은 창이 그 자리에서 바뀐다
        {
            App.Settings.Update(x => x with { PetKind = kind });
            await Task.Delay(400);
            Note(kind.ToString());
            log.Add($"pet windows: {((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows.Count(w => w is Pet.PetWindow)}");
            Save(companion.Anchor, Path.Combine(dir, $"pet-PetWindow-{kind.ToString().ToLowerInvariant()}.png"));
        }
        await BubbleShotsAsync(dir, (Pet.PetWindow)companion.Anchor, log);
        App.Settings.Update(x => x.PinPet(0, DateTimeOffset.Now));   // 떨어지는 중이어도 그 자리에 멈춘다
        await Task.Delay(400);
        Note("pinned");
        var pinnedAt = companion.Anchor.Position;
        await Task.Delay(3000);
        log.Add($"pinned stays: {pinnedAt == companion.Anchor.Position}, saved: {App.Settings.Value.PetSpot}");
        var corner = new Domain.Pet.PetSpot(-99999, -99999);
        App.Settings.Update(x => x with { PetSpot = corner });   // 화면 밖의 자리(모니터를 뺐을 때)는 안으로
        await Task.Delay(400);
        Note("pinned offscreen");
        App.Settings.Update(x => x.PinPet(10, DateTimeOffset.Now.AddMinutes(-10).AddSeconds(1)));   // 1초 뒤 끝난다
        await Task.Delay(400);
        log.Add($"timed pin: {App.Settings.Value.PetPinned}");
        await Task.Delay(2000);
        Note($"time is up, pinned={App.Settings.Value.PetPinned}");
        var work = companion.Anchor.Screens.Primary!.WorkingArea;
        var scale = companion.Anchor.DesktopScaling;
        companion.Serve(new Domain.Dock.DockPosition(work.X + 300 * scale, work.Bottom - 84 * scale, scale), [dir]);   // 폴더: 앱이 여럿이라 고르게 한다
        await Task.Delay(1200);
        Note("choosing");
        ((DockWindow)companion.Anchor).EndGuest();
        await Task.Delay(700);
        Note("cancelled");
        companion.Serve(new Domain.Dock.DockPosition(work.X + 300 * scale, work.Bottom - 84 * scale, scale), [Path.Combine(dir, "Sample.cs")]);   // 바로 열린다
        await Task.Delay(1200);
        Note("opened");
        await Task.Delay(4500);
        Note("back");
        App.Settings.Update(x => x with { PetEnabled = false });
        await Task.Delay(300);
        Note("dock");
        log.Add($"dock position kept: {savedDock == App.Settings.Value.Dock}");
        await File.WriteAllLinesAsync(Path.Combine(dir, "pet.txt"), log);
    }

    /// <summary>확인용 실행이 진짜 Drive 에 닿지 않게 한다.</summary>
    internal sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => throw new HttpRequestException("snapshot");
    }

    /// <summary>메모 칸·보드·고치기 창과 알람 말풍선. 창 자리와 저장 결과는 `notes.txt` 에 남긴다. 메모는 임시 폴더에 적힌다.</summary>
    public static async Task NoteShotsAsync(string dir)
    {
        var log = new List<string>();
        var windows = ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows;
        T? Find<T>() where T : Window => windows.OfType<T>().FirstOrDefault();
        App.Settings.Update(x => x with { PetEnabled = true, PetKind = Domain.Pet.PetKind.Cat, Theme = ThemeMode.Light, Palette = ColorPalette.Saturn, Locale = AppLocale.Korean });
        await Task.Delay(1500);
        Notes.NoteBoardWindow.Open();
        await Task.Delay(500);
        Save(Find<Notes.NoteBoardWindow>()!, Path.Combine(dir, "notes-board-empty.png"));

        var book = App.Notes;
        foreach (var body in new[] { "이번 달 목표\n- [x] 운동 주 3회\n- [ ] 책 두 권 읽기\n- [ ] 사진 정리", "회의 메모\n다음 회의는 화요일로 옮김. 자료는 전날까지 공유하기.", "장보기\n- [ ] 우유\n- [ ] 달걀\n- [x] 고양이 간식", "아주 긴 제목은 카드에서 두 줄까지만 보이고 그 뒤는 말줄임표로 줄어듭니다 정말로 그렇게 되는지 봅니다" })
            await book.AddAsync(body);
        await book.AddAsync("치과 전화하기\n정기 검진 예약", book.Now.AddHours(3));
        await book.ToggleBookmarkAsync(book.All.First().Id);
        // 나이마다 하나씩: 저장소는 시각을 지금으로만 적으므로 파일로 만들어 두고 읽는다(여기는 늘 임시 폴더다).
        var seeds = new JackBean.Services.Notes.NoteStore(JackBean.Services.Notes.NotesPaths.In(App.PolicyStore.Directory), new JackBean.Services.Notes.NoteGate());
        foreach (var (days, body) in new[] { (1, "블로그 글감\n고양이가 창가에서 자는 이유, 비 오는 날 사진"), (4, "장보기 목록\n두부, 파, 사과"), (12, "여행 준비물\n충전기, 우산, 상비약, 세면도구"), (70, "제주 여행 맛집\n갈치조림, 고기국수"), (420, "공유기 설정\n관리 페이지 주소와 재시작 방법") })
            await seeds.SaveAsync(new Domain.Notes.Note { Id = Guid.NewGuid().ToString(), Created = book.Now.AddDays(-days), Updated = book.Now.AddDays(-days), Body = body, Bookmarked = days == 70 });
        await book.LoadAsync();

        var pet = (Pet.PetWindow)App.Companion!.Anchor;
        for (var i = 0; i < 50 && !pet.CanTalk; i++) await Task.Delay(200);
        foreach (var (name, spot) in new[] { ("bottom-right", new Domain.Pet.PetSpot(99999, 99999)), ("top-left", new Domain.Pet.PetSpot(-99999, -99999)) })
        {
            App.Settings.Update(x => x.PinPet(0, DateTimeOffset.Now) with { PetSpot = spot });
            await Task.Delay(500);
            Notes.QuickMemoWindow.Open();
            await Task.Delay(500);
            var panel = Find<Notes.QuickMemoWindow>()!;
            log.Add($"panel {name}: {panel.Position} size={panel.Bounds.Size} active={panel.IsActive} pet={pet.Position} work={pet.Screens.Primary?.WorkingArea}");
            Save(panel, Path.Combine(dir, $"notes-panel-{name}.png"));
            Notes.QuickMemoWindow.Toggle();
            await Task.Delay(200);
            log.Add($"panel closed: {!Notes.QuickMemoWindow.IsOpen}");
        }
        // 펫 누르기: 한 번 = 메모 칸 열고 닫기, 두 번 = 보드, 문지르기 = 쓰다듬기, 끌기 = 아무것도 열지 않음.
        var sprite = (Pet.PetSprite)pet.Content!;
        var mouse = new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), Avalonia.Input.PointerType.Mouse, true);
        var down = new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.LeftMouseButton, Avalonia.Input.PointerUpdateKind.LeftButtonPressed);
        var up = new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PointerUpdateKind.LeftButtonReleased);
        void Press(int clicks) => sprite.RaiseEvent(new Avalonia.Input.PointerPressedEventArgs(sprite, mouse, pet, new Point(48, 60), 0, down, default, clicks));
        void Release() => sprite.RaiseEvent(new Avalonia.Input.PointerReleasedEventArgs(sprite, mouse, pet, new Point(48, 60), 0, up, default, Avalonia.Input.MouseButton.Left));
        void MoveTo(double x, bool held) => sprite.RaiseEvent(new Avalonia.Input.PointerEventArgs(Avalonia.Input.InputElement.PointerMovedEvent, sprite, mouse, pet, new Point(x, 60), 0, held ? down : up, default));
        Find<Notes.NoteBoardWindow>()!.Close();
        for (var i = 0; i < 50 && pet.Action is Domain.Pet.PetAction.Fall or Domain.Pet.PetAction.Jump; i++) await Task.Delay(100);
        Press(1); Release();
        await Task.Delay(100);
        log.Add($"a click pleases the pet: {pet.Action}");
        var early = Notes.QuickMemoWindow.IsOpen;
        await Task.Delay(500);
        log.Add($"one click opens the panel: {Notes.QuickMemoWindow.IsOpen}, not at once: {!early}, still pleased={pet.Action}");
        await Task.Delay(1200);
        Press(1); Release();
        await Task.Delay(500);
        log.Add($"click again closes: {!Notes.QuickMemoWindow.IsOpen}, pleased={pet.Action}");
        Press(1); Release(); Press(2); Release();
        await Task.Delay(600);
        log.Add($"two clicks open the board only: board={Find<Notes.NoteBoardWindow>() != null} panel={Notes.QuickMemoWindow.IsOpen}");
        foreach (var had in new[] { "open", "closed" })   // 메모 칸의 [보드 열기]: 보드가 떠 있든 아니든 칸은 사라지고 적던 글은 남는다
        {
            if (had == "closed") Find<Notes.NoteBoardWindow>()!.Close();
            Notes.QuickMemoWindow.Open();
            await Task.Delay(400);
            var quick = Find<Notes.QuickMemoWindow>()!;
            quick.GetVisualDescendants().OfType<TextBox>().First().Text = "적다 만 글";
            var open = quick.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, Strings.Current.NoteOpenBoard));
            open.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(500);
            log.Add($"open board from the panel (board was {had}): board={Find<Notes.NoteBoardWindow>() != null} panel={Notes.QuickMemoWindow.IsOpen} draft={book.NewDraft?.Body}");
        }
        Notes.QuickMemoWindow.Open();
        await Task.Delay(400);
        Find<Notes.QuickMemoWindow>()!.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("tool")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(300);
        log.Add($"x closes the panel: {!Notes.QuickMemoWindow.IsOpen}, draft={book.NewDraft?.Body}");
        await book.KeepDraftAsync(null, "");
        Press(1); MoveTo(70, true); MoveTo(40, true); Release();
        await Task.Delay(500);
        log.Add($"dragging opens nothing: {!Notes.QuickMemoWindow.IsOpen}");
        pet.Talk(true);   // 가만히 세워 두고 문지른다
        await Task.Delay(300);
        var calm = pet.Action;
        foreach (var x in new[] { 30, 60, 30, 60, 30, 60 }) { MoveTo(x, false); await Task.Delay(40); }
        log.Add($"rubbing pets it: {calm} -> {pet.Action}, panel={Notes.QuickMemoWindow.IsOpen}");
        pet.Talk(false);
        App.Settings.Update(x => x.UnpinPet());

        // 진짜 키 입력으로 적고 저장한다.
        Notes.QuickMemoWindow.Open();
        await Task.Delay(400);
        var memo = Find<Notes.QuickMemoWindow>()!;
        var held = pet.Position;
        var box = memo.GetVisualDescendants().OfType<TextBox>().First();
        log.Add($"typing goes to the memo: {ReferenceEquals(memo.FocusManager?.GetFocusedElement(), box)} (다른 앱이 앞에 있으면 False)");
        void Key(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers mods = default) => box.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = key, KeyModifiers = mods, Source = box });
        var count = book.All.Count;
        Key(Avalonia.Input.Key.Enter);
        await Task.Delay(200);
        Save(memo, Path.Combine(dir, "notes-panel-error.png"));
        log.Add($"empty not saved: {book.All.Count == count}");
        box.Text = "한 줄";
        box.CaretIndex = 3;
        Key(Avalonia.Input.Key.Enter, Avalonia.Input.KeyModifiers.Shift);
        await Task.Delay(100);
        log.Add($"shift+enter keeps writing: {book.All.Count == count} lines={box.Text!.Split('\n').Length}");
        Key(Avalonia.Input.Key.Enter);
        await Task.Delay(500);
        log.Add($"enter saves: {book.All.Count == count + 1}, cleared={string.IsNullOrEmpty(box.Text)}, open={Notes.QuickMemoWindow.IsOpen}");
        if (Find<Pet.PetBubble>() is { } said) { log.Add($"said: {said.Position} size={said.Bounds.Size} panel={memo.Position} pet={pet.Position}"); Save(said, Path.Combine(dir, "notes-said.png")); }
        box.Text = "쓰다 만 글";
        await Task.Delay(5000);
        log.Add($"panel holds pet: {held == pet.Position}, bubble gone: {!Pet.PetBubble.IsShowing}");
        Key(Avalonia.Input.Key.Escape);
        await Task.Delay(300);
        log.Add($"escape closes: {!Notes.QuickMemoWindow.IsOpen}, draft={book.NewDraft?.Body}");
        Notes.QuickMemoWindow.Open();
        await Task.Delay(300);
        log.Add($"draft is back: {Find<Notes.QuickMemoWindow>()!.GetVisualDescendants().OfType<TextBox>().First().Text}");
        App.Companion.Toggle();
        await Task.Delay(300);
        log.Add($"hiding the pet closes the panel: {!Notes.QuickMemoWindow.IsOpen}");
        App.Companion.Toggle();

        var board = Find<Notes.NoteBoardWindow>()!;
        // 보드: 적는 동안 비슷한 메모 → 이어 쓰기, 새로 저장, 키워드로 모으기, 펼쳐서 키워드 고치기.
        var write = board.GetVisualDescendants().OfType<TextBox>().First();
        IEnumerable<Button> Buttons() => board.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible);
        async Task Click(Button b) { b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400); }
        Button Named(string text) => Buttons().First(b => b.Content as string == text);
        int Cards() => board.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("notecard"));
        var all = Cards();
        write.Text = "여행 챙길 것";
        await Task.Delay(500);
        Save(board, Path.Combine(dir, "notes-board-similar.png"));
        log.Add($"similar while writing: {Cards()} of {all}");
        var trip = book.All.First(n => n.Title == "여행 준비물");
        var joinTrip = board.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("notecard") && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "여행 준비물"))
            .GetVisualDescendants().OfType<Button>().First(b => b.Content as string == Strings.Current.NoteJoin);
        await Click(joinTrip);
        trip = book.Find(trip.Id)!;
        log.Add($"joined: {trip.Body.EndsWith("\n여행 챙길 것")}, front={book.All.MaxBy(n => n.Updated)!.Id == trip.Id}, cleared={write.Text == ""}, cards={Cards()} of {all}");
        write.Text = "화분 물 주기";
        await Click(Named(Strings.Current.NoteSaveNew));
        log.Add($"saved new: {book.All.Any(n => n.Body == "화분 물 주기")}, draft kept={book.NewDraft?.Body}");
        await Click(Buttons().First(b => b.Classes.Contains("top") && (b.Content as string)!.StartsWith("여행 ")));
        log.Add($"keyword picked: {Cards()} cards, on={Buttons().Count(b => b.Classes.Contains("on"))}");
        Save(board, Path.Combine(dir, "notes-board-keyword.png"));
        await Click(Buttons().First(b => b.Classes.Contains("on")));
        log.Add($"keyword cleared: {Cards()} cards");
        await Click(Buttons().First(b => b.Classes.Contains("notehead")));
        Save(board, Path.Combine(dir, "notes-board-open.png"));
        var opened = Buttons().First(b => b.Content is string t && t.EndsWith(" ×"));
        var gone = ((string)opened.Content!)[..^2];
        await Click(opened);
        log.Add($"keyword removed ({gone}): {!Buttons().Any(b => b.Content as string == gone + " ×")}");
        var adder = board.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText == Strings.Current.BoardAddKeyword);
        adder.Text = "주말";
        adder.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter, Source = adder });
        await Task.Delay(400);
        log.Add($"keyword added: {Buttons().Any(b => b.Content as string == "주말 ×")}, box cleared={adder.Text == ""}");
        await Click(Buttons().First(b => b.Classes.Contains("notehead")));
        log.Add($"folded: {!Buttons().Any(b => b.Content is string t && t.EndsWith(" ×"))}");
        // 메모 칸에서도 비슷한 메모에 이어 쓴다.
        Notes.QuickMemoWindow.Open();
        var small = Find<Notes.QuickMemoWindow>()!;
        small.GetVisualDescendants().OfType<TextBox>().First().Text = "장보기 두부 더";
        await Task.Delay(600);
        Save(small, Path.Combine(dir, "notes-panel-similar.png"));
        var total = book.All.Count;
        await Click(small.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == Strings.Current.NoteJoin));
        log.Add($"panel joined: same count={book.All.Count == total}, added={book.All.Any(n => n.Body.EndsWith("장보기 두부 더"))}, draft gone={book.NewDraft == null}");
        Notes.QuickMemoWindow.CloseIfOpen();
        // 메모 글꼴: 열린 창에 바로 반영되고, 이 PC 에 없는 글꼴이면 기본으로 돌아간다.
        SettingsWindow.OpenMemo(board);
        Notes.QuickMemoWindow.Open();
        await Task.Delay(400);
        var typed = Find<Notes.QuickMemoWindow>()!.GetVisualDescendants().OfType<TextBox>().First();
        var plain = (typed.FontFamily.ToString(), typed.FontSize);
        App.Settings.Update(x => (x with { MemoFontFamily = ThemeService.DefaultFontName }).WithMemoTextScale(1.4));
        await Task.Delay(600);
        log.Add($"memo font: {plain} -> {(typed.FontFamily.ToString(), typed.FontSize)}");
        Save(board, Path.Combine(dir, "notes-font-board.png"));
        Save(Find<Notes.QuickMemoWindow>()!, Path.Combine(dir, "notes-font-panel.png"));
        Save(Find<SettingsWindow>()!, Path.Combine(dir, "notes-font-settings.png"));
        App.Settings.Update(x => x with { MemoFontFamily = "No Such Font" });
        await Task.Delay(300);
        log.Add($"missing font falls back: {typed.FontFamily.ToString() == plain.Item1}");
        App.Settings.Update(x => (x with { MemoFontFamily = null }).WithMemoTextScale(1));
        Notes.QuickMemoWindow.Toggle();
        Find<SettingsWindow>()!.Close();
        // 단추를 누르면 발자국이 찍혔다가 사라진다.
        foreach (var (name, find) in new (string, Func<Button, bool>)[] { ("accent", b => b.Classes.Contains("accent")), ("tool", b => b.Classes.Contains("tool")), ("keyword", b => b.Classes.Contains("top")) })
        {
            var b = board.GetVisualDescendants().OfType<Button>().First(x => find(x) && x.IsEffectivelyVisible);
            var layer = Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(b)!;
            var before = layer.Children.Count;
            var spot = b.TranslatePoint(new Point(b.Bounds.Width * 0.3, b.Bounds.Height / 2), board)!.Value;
            b.RaiseEvent(new Avalonia.Input.PointerPressedEventArgs(b, mouse, board, spot, 0, down, default, 1));
            await Task.Delay(150);
            var during = layer.Children.Count;
            Save(board, Path.Combine(dir, $"notes-paw-{name}.png"));
            await Task.Delay(900);
            b.RaiseEvent(new Avalonia.Input.PointerReleasedEventArgs(b, mouse, board, new Point(-50, -50), 0, up, default, Avalonia.Input.MouseButton.Left));   // 밖에서 떼어 단추의 일은 하지 않는다
            log.Add($"paw on {name}: shown={during - before}, left behind={layer.Children.Count - before}");
        }
        // 동기화: 로그인 전 · 로그인 뒤 · 연결할 수 없을 때. 네트워크는 막혀 있다(NoNetwork).
        SettingsWindow.OpenMemo(board);
        var memoSettings = Find<SettingsWindow>()!;
        memoSettings.ShowMemoSync();
        await Task.Delay(400);
        Save(memoSettings, Path.Combine(dir, "notes-sync-out.png"));
        log.Add($"sync status signed out: {App.MemoSync.Status}");
        _ = Dialogs.GoogleLoginDialog.ShowForMemosAsync(memoSettings, start: false);
        await Task.Delay(400);
        Save(Find<Dialogs.GoogleLoginDialog>()!, Path.Combine(dir, "notes-sync-login.png"));
        Find<Dialogs.GoogleLoginDialog>()!.CloseFromState();
        App.Settings.Update(x => x with { MemoSyncAccount = "someone@example.com" });   // 로그인한 것처럼(토큰은 메모리의 가짜)
        App.MemoSync.Reset();
        memoSettings.ShowMemoSync();
        await Task.Delay(600);
        Save(memoSettings, Path.Combine(dir, "notes-sync-in.png"));
        log.Add($"sync status pending: {App.MemoSync.Status}");
        await App.MemoSync.NowAsync();
        await Task.Delay(400);
        Save(memoSettings, Path.Combine(dir, "notes-sync-failed.png"));
        Save(board, Path.Combine(dir, "notes-sync-board.png"));
        log.Add($"sync status offline: {App.MemoSync.Status}, memos kept={book.All.Count}");
        App.Settings.Update(x => x with { MemoSyncAccount = null });
        App.MemoSync.Reset();
        memoSettings.Close();
        foreach (var (name, mode, palette, scale, lang, width) in new[] { ("light", ThemeMode.Light, ColorPalette.Saturn, 1.0, AppLocale.Korean, 720.0), ("dark", ThemeMode.Dark, ColorPalette.Saturn, 1.0, AppLocale.Korean, 720.0), ("dark-large-en-narrow", ThemeMode.Dark, ColorPalette.Rose, 1.3, AppLocale.English, 480.0), ("light-contrast", ThemeMode.Light, ColorPalette.HighContrast, 1.0, AppLocale.Korean, 720.0) })
        {
            App.Settings.Update(x => (x with { Theme = mode, Palette = palette, Locale = lang }).WithTextScale(scale));
            board.Width = width;
            await Task.Delay(700);
            Save(board, Path.Combine(dir, $"notes-board-{name}.png"));
            var scroll = board.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Content is StackPanel);   // 오래된 메모의 색까지
            scroll.ScrollToEnd();
            await Task.Delay(200);
            Save(board, Path.Combine(dir, $"notes-board-{name}-end.png"));
            scroll.ScrollToHome();
            Notes.QuickMemoWindow.Open();
            await Task.Delay(400);
            Save(Find<Notes.QuickMemoWindow>()!, Path.Combine(dir, $"notes-panel-{name}.png"));
            Notes.QuickMemoWindow.CloseIfOpen();
            Notes.NoteEditDialog.Open(board, book.NextAlarm()!.Id);
            await Task.Delay(400);
            Save(Find<Notes.NoteEditDialog>()!, Path.Combine(dir, $"notes-edit-{name}.png"));
            Find<Notes.NoteEditDialog>()!.Close();
            await Task.Delay(200);
        }

        // 알람: 지난 시각으로 맞추면 바로 울린다. 미루면 10분 뒤로, 지우면 말풍선도 사라진다.
        App.Settings.Update(x => (x with { Theme = ThemeMode.Light, Palette = ColorPalette.Saturn, Locale = AppLocale.Korean }).WithTextScale(1));
        for (var i = 0; i < 50 && !pet.CanTalk; i++) await Task.Delay(200);
        await book.AddAsync("물 마시기", book.Now.AddMinutes(-1));
        await Task.Delay(600);
        if (Find<Pet.PetBubble>() is { } ring)
        {
            Save(ring, Path.Combine(dir, "notes-alarm.png"));
            ring.Finish(0);
            await Task.Delay(300);
            var water = book.All.First(n => n.Body == "물 마시기");
            log.Add($"snoozed: {(water.RemindAt - book.Now)?.TotalMinutes:0} min, bubble gone: {!Pet.PetBubble.IsShowing}");
            await book.SetAlarmAsync(water.Id, book.Now.AddMinutes(-1));
            await Task.Delay(500);
            log.Add($"rings again: {Pet.PetBubble.IsShowing}");
            board.Activate();
            Notes.NoteEditDialog.Open(board, water.Id);   // 고치는 사이에 확인한 알람이 저장할 때 되살아나지 않는다
            await Task.Delay(400);
            var edit = Find<Notes.NoteEditDialog>()!;
            Find<Pet.PetBubble>()?.Finish(1);
            await Task.Delay(200);
            var editor = edit.GetVisualDescendants().OfType<TextBox>().First();
            editor.Text = "물 두 잔";
            editor.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.S, KeyModifiers = OperatingSystem.IsMacOS() ? Avalonia.Input.KeyModifiers.Meta : Avalonia.Input.KeyModifiers.Control, Source = editor });
            await Task.Delay(400);
            water = book.Find(water.Id)!;
            log.Add($"edit after confirming: {water.Body}, alarm={water.RemindAt?.ToString() ?? "none"}, closed={Find<Notes.NoteEditDialog>() == null}");
            await book.SetAlarmAsync(water.Id, book.Now.AddMinutes(-1));
            await Task.Delay(400);
            await book.TrashAsync(water.Id);
            await Task.Delay(300);
            log.Add($"trashing stops it: {!Pet.PetBubble.IsShowing}");
        }
        else log.Add("ALARM DID NOT RING");
        board.Close();
        App.Settings.Update(x => x with { PetEnabled = false, PetKind = Domain.Pet.PetKind.Bean });
        await File.WriteAllLinesAsync(Path.Combine(dir, "notes.txt"), log);
    }

    /// <summary>펫 위의 새 버전 말풍선: 떠 있는 동안 펫이 멈추는지, 옮기면 따라가는지, 위에 자리가 없으면 아래로 가는지, 펫이 숨으면 닫히는지.</summary>
    static async Task BubbleShotsAsync(string dir, Pet.PetWindow pet, List<string> log)
    {
        for (var i = 0; i < 50 && !pet.CanTalk; i++) await Task.Delay(200);
        var bubble = new Pet.PetBubble(pet, "download", Strings.Current.UpdateBubble("0.12.0"), [Strings.Current.UpdateDetails], Strings.Current.UpdateLater);
        var answer = bubble.AskAsync();
        await Task.Delay(500);
        void Note(string step) => log.Add($"bubble {step}: {bubble.Position} size={bubble.Bounds.Size} pet={pet.Position}");
        Note("above");
        Save(bubble, Path.Combine(dir, "bubble-above.png"));
        var at = pet.Position;
        await Task.Delay(6000);
        log.Add($"bubble holds pet: {at == pet.Position}");
        foreach (var (name, spot) in new[] { ("top-left", new Domain.Pet.PetSpot(-99999, -99999)), ("bottom-right", new Domain.Pet.PetSpot(99999, 99999)) })
        {
            App.Settings.Update(x => x.PinPet(0, DateTimeOffset.Now) with { PetSpot = spot });
            await Task.Delay(500);
            Note(name);
            Save(bubble, Path.Combine(dir, $"bubble-{name}.png"));
        }
        App.Settings.Update(x => x.UnpinPet());
        await Task.Delay(500);
        at = pet.Position;
        await Task.Delay(1500);
        log.Add($"bubble holds unpinned pet: {at == pet.Position}");
        App.Companion!.Toggle();
        log.Add($"bubble after hiding: {await answer}");
        App.Companion.Toggle();
        await Task.Delay(2500);
        log.Add($"pet moves again: {at != pet.Position}");
    }

    /// <summary>VS Code 프로필 도구 창의 단계별 화면(성공·실패). 진짜 VS Code 를 건드리지 않도록 가짜 실행기를 쓴다.</summary>
    static async Task CodeProfileShotsAsync(string dir)
    {
        var project = Path.Combine(dir, "code-sample");
        Directory.CreateDirectory(Path.Combine(project, ".vscode"));
        File.WriteAllText(Path.Combine(project, "pom.xml"), "<project/>");
        File.WriteAllText(Path.Combine(project, "package.json"), "{}");
        File.WriteAllText(Path.Combine(project, ".vscode", "settings.json"), "// 내 설정" + Environment.NewLine + "{ \"java.configuration.updateBuildConfiguration\": \"disabled\" }");
        var data = Path.Combine(dir, "code-data");
        Directory.CreateDirectory(data);

        foreach (var (name, failInstall) in new[] { ("ok", false), ("fail", true) })
        {
            var service = new CodeProfileService(new VsCodeCli(new ScriptedRunner(failInstall), "code.cmd"), new ProjectAnalyzer(), new CodeProfileRulesStore(data), new ProjectSettingsFile(), new CodeProjectMemory(data));
            var flow = new CodeProfileFlow(service, project);
            var window = new CodeProfileWindow(flow);
            window.Show();
            await Task.Delay(1500);
            await Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(dir, $"code-{name}-1-analysis.png")));
            flow.GoToRecommendation();
            await Task.Delay(500);
            await Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(dir, $"code-{name}-2-recommend.png")));
            await flow.GoToDiffAsync();
            await Task.Delay(500);
            await Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(dir, $"code-{name}-3-diff.png")));
            await flow.ApplyAsync();
            await Task.Delay(500);
            await Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(dir, $"code-{name}-4-apply.png")));
            window.Close();
        }
        await CodeNoTypesShotAsync(dir, data);
    }

    static async Task CodeNoTypesShotAsync(string dir, string data)
    {
        var folder = Path.Combine(dir, "code-notes");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "");
        var service = new CodeProfileService(new VsCodeCli(new ScriptedRunner(false), "code.cmd"), new ProjectAnalyzer(), new CodeProfileRulesStore(data), new ProjectSettingsFile(), new CodeProjectMemory(data));
        var window = new CodeProfileWindow(new CodeProfileFlow(service, folder));
        window.Show();
        await Task.Delay(1500);
        await Dispatcher.UIThread.InvokeAsync(() => Save(window, Path.Combine(dir, "code-notypes-1-analysis.png")));
        window.Close();
    }

    /// <summary>`--snapshot` 전용: 무엇을 불러도 성공(또는 확장 설치만 실패)하는 가짜 실행기.</summary>
    sealed class ScriptedRunner(bool failInstall) : IProcessRunner
    {
        public Task<ProcessOutput> RunAsync(string executable, IReadOnlyList<string> args, TimeSpan? timeout = null, CancellationToken ct = default) =>
            Task.FromResult(new ProcessOutput(0, StdOut: "1.95.0"));

        public async IAsyncEnumerable<ProcessEvent> StartAsync(string executable, IReadOnlyList<string> args, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return new OutputLine("Installing extensions...");
            if (failInstall)
            {
                yield return new OutputLine("Error: extension not found in marketplace", IsError: true);
                yield return new ProcessExited(1);
            }
            else
            {
                yield return new OutputLine("Extension was successfully installed.");
                yield return new ProcessExited(0);
            }
        }
    }

    static void Save(Window w, string path)
    {
        var scale = w.RenderScaling;
        var size = new PixelSize(Math.Max(1, (int)(w.Bounds.Width * scale)), Math.Max(1, (int)(w.Bounds.Height * scale)));
        // 그림자가 있는 Border 안의 내용은 RenderTargetBitmap 이 배율을 두 번 곱해 그린다(화면은 정상) — 찍는 동안만 그림자를 뺀다.
        var shadows = w.GetVisualDescendants().OfType<Border>().Where(b => b.BoxShadow.Count > 0).Select(b => (Border: b, b.BoxShadow)).ToList();
        foreach (var (border, _) in shadows) border.BoxShadow = default;
        using var bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bmp.Render(w);
        bmp.Save(path);
        foreach (var (border, shadow) in shadows) border.BoxShadow = shadow;
    }
}

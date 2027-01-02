using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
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

    /// <summary>펫 위의 새 버전 말풍선: 떠 있는 동안 펫이 멈추는지, 옮기면 따라가는지, 위에 자리가 없으면 아래로 가는지, 펫이 숨으면 닫히는지.</summary>
    static async Task BubbleShotsAsync(string dir, Pet.PetWindow pet, List<string> log)
    {
        for (var i = 0; i < 50 && !pet.CanTalk; i++) await Task.Delay(200);
        var bubble = new Updates.UpdateBubble(pet, Strings.Current.UpdateBubble("0.12.0"));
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
        using var bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bmp.Render(w);
        bmp.Save(path);
    }
}

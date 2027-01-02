// 메모 보드: 펫을 두 번 누르면 열린다. 적는 칸이 곧 찾는 칸이라, 적는 동안 비슷한 메모가 먼저 보이고 거기에 이어 쓸 수 있다.
// 메모마다 나이 색 발자국과 키워드가 있고, 오래될수록 줄어든다. 제목을 누르면 펼쳐져 키워드·북마크·글을 고친다.
// 단축키: 적는 칸 Ctrl/⌘+N·F · 저장 Enter · 비우기 Esc · 설정 Ctrl/⌘+, · 정보 F1 · 창 닫기 Ctrl/⌘+W.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JackBean.App.Icons;
using JackBean.App.Notifications;
using JackBean.App.Views;
using JackBean.Domain.Notes;
using JackBean.Domain.Window;

namespace JackBean.App.Notes;

internal sealed class NoteBoardWindow : Window
{
    private const double Side = 16;
    private static NoteBoardWindow? _instance;

    public static void Open()
    {
        if (_instance is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
        }
        else
        {
            _instance = new NoteBoardWindow(App.Companion!.Anchor);
            _instance.Show();
            _instance.Activate();
        }
        QuickMemoWindow.CloseIfOpen();   // 적는 곳은 하나만 둔다. 적다 만 글은 초안으로 남아 메모 칸을 다시 열면 보인다
    }

    private readonly TextBox _write;
    private readonly TextBox _newKeyword = new() { Classes = { "memobox" }, Width = 150, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _bar = new();
    private readonly WrapPanel _top = new() { ItemSpacing = 6, LineSpacing = 6 };
    private readonly TextBlock _say;
    private readonly Button _save = new() { Classes = { "accent" }, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _writeLabel, _topLabel;
    private readonly StackPanel _list = new() { Spacing = 8, Margin = new Thickness(Side, 0, Side, 20) };
    private readonly ScrollViewer _scroll;
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private TextBlock? _where;
    private Button? _sync;
    private string? _keyword, _open;   // 고른 키워드 · 펼친 메모
    private string _note = "";
    private DateTimeOffset _built;
    private bool _saving;

    private NoteBoardWindow(Window near)
    {
        Platform.TitleBarStyle.Attach(this, "AppSurface", hideTitle: true);
        Width = 720; Height = 720; MinWidth = 480; MinHeight = 400;
        CenterNear(near);

        _write = MemoText.Create(Strings.Current.BoardWrite, 36, 130);
        _say = Text("", "FsBody", "AppTextHi");
        _say.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetLiveSetting(_say, AutomationLiveSetting.Polite);
        _writeLabel = Heading("");
        _topLabel = Heading("");
        _newKeyword.Bind(TextBox.PlaceholderForegroundProperty, this.GetResourceObservable("AppTextMid"));
        _newKeyword.Bind(FontFamilyProperty, this.GetResourceObservable("AppMemoFont"));
        _newKeyword.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || _open is not { } id) return;
            e.Handled = true;
            await MemoText.CommitAsync(_newKeyword);
            var word = _newKeyword.Text ?? "";
            if (word.Trim().Length > 0 && await TryAsync(() => App.Notes.AddKeywordAsync(id, word))) _newKeyword.Text = "";
        };

        _write.TextChanged += (_, _) => { _note = ""; _typing.Stop(); _typing.Start(); };
        _typing.Tick += (_, _) => { _typing.Stop(); if (Written.Length > 0) _keyword = null; BuildList(); };
        _write.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true;
            Save();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _save.Click += (_, _) => Save();

        Grid.SetColumn(_save, 1);
        var head = new StackPanel
        {
            Spacing = 6, Margin = new Thickness(Side, 12, Side, 10),
            Children = { _writeLabel, new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { _write, _save } }, _topLabel, _top, _say },
        };
        _scroll = new ScrollViewer { Content = _list };
        var root = new DockPanel();
        DockPanel.SetDock(_bar, Dock.Top);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(_bar);
        root.Children.Add(head);
        root.Children.Add(_scroll);
        Content = root;
        Build();

        SizeChanged += (_, _) => FitBar();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        void Rebuild() => Dispatcher.UIThread.Post(Build);
        void Refill() => Dispatcher.UIThread.Post(BuildList);
        Strings.Changed += Rebuild;
        App.Notes.Changed += Refill;
        App.MemoSync.Changed += ShowSync;
        // 날과 "몇 분 전"이 달라진다. 방금 그렸으면 그대로 둔다 — 창을 앞으로 가져오는 누르기가 새로 그린 단추를 놓치지 않게.
        Activated += (_, _) => { if (App.Notes.Now - _built > TimeSpan.FromMinutes(1)) { Refill(); ShowSync(); } };
        Opened += (_, _) => _write.Focus();
        UiScale.Changed += Rebuild;
        Closed += (_, _) =>
        {
            _instance = null;
            UiScale.Changed -= Rebuild;
            _typing.Stop();
            Strings.Changed -= Rebuild;
            App.Notes.Changed -= Refill;
            App.MemoSync.Changed -= ShowSync;
            KeepUnsaved();
        };
    }

    private string Written => (_write.Text ?? "").Trim();

    /// <summary>적다 만 글이 찾는 말보다 길면 메모 칸의 초안으로 넘긴다. 거기에 이미 초안이 있으면 그것을 지킨다.</summary>
    private void KeepUnsaved()
    {
        var text = Written;
        if ((text.Length >= 15 || text.Contains('\n')) && App.Notes.NewDraft == null && !QuickMemoWindow.IsOpen) _ = TryAsync(() => App.Notes.KeepDraftAsync(null, text));
    }

    /// <summary>펫이 있는 모니터 가운데에. 펫은 화면 가장자리에 자주 있어서 그 옆에 열면 밖으로 넘친다.</summary>
    private void CenterNear(Window near)
    {
        if ((near.Screens.ScreenFromWindow(near) ?? near.Screens.Primary) is not { } screen) { WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        var w = screen.WorkingArea;
        var t = PlacementMath.CenterOn(new DisplayArea(new RectD(w.X, w.Y, w.Width, w.Height), screen.Scaling, screen.IsPrimary), Width, Height);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint((int)Math.Round(t.X), (int)Math.Round(t.Y));
        (Width, Height) = (t.Width, t.Height);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var mod = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.Key == Key.F1) Dialogs.AboutDialog.Open(this);
        else if (e.Key == Key.Escape && (_keyword != null || !string.IsNullOrEmpty(_write.Text))) { _write.Text = ""; Pick(null); }
        else if (e.KeyModifiers != mod) return;
        else if (e.Key is Key.N or Key.F) { _write.Focus(); _write.SelectAll(); }
        else if (e.Key == Key.OemComma) SettingsWindow.Open(this);
        else if (e.Key == Key.W) Close();
        else return;
        e.Handled = true;
    }

    private void Build()
    {
        var s = Strings.Current;
        Title = WindowTitle.Of(s.BoardTitle);
        _writeLabel.Text = s.BoardWrite;
        _topLabel.Text = s.BoardKeywords;
        _write.PlaceholderText = s.BoardWriteHint;
        _newKeyword.PlaceholderText = s.BoardAddKeyword;
        _save.Content = s.NoteSaveNew;
        AutomationProperties.SetName(_write, s.BoardWrite);
        AutomationProperties.SetName(_newKeyword, s.BoardAddKeyword);

        var title = Text(s.BoardTitle, "FsTitle", "AppTextHi");
        title.FontWeight = FontWeight.ExtraBold;
        var where = _where = Text(App.MemoSync.Status, "FsSmall", "AppTextMid");
        _sync = Tool("cloud", s.MemoSyncTitle, () => { if (App.NotesCloud.LoggedIn && !App.NotesCloud.NeedsReauth) _ = App.MemoSync.NowAsync(); else SettingsWindow.OpenMemo(this); });
        ShowSync();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"), ColumnSpacing = 8, Margin = new Thickness(Side, 6) };
        Control[] items = [title, where, _sync, Tool("app", s.DockMenuOpenWindow, App.OpenHome), Tool("settings", s.SettingsTooltip, () => SettingsWindow.OpenMemo(this))];
        for (var i = 0; i < items.Length; i++) { Grid.SetColumn(items[i], i); grid.Children.Add(items[i]); }
        var bar = new Border { BorderThickness = new Thickness(0, 0, 0, 1), MinHeight = 44, Child = grid };
        bar.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        bar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStroke"));
        _bar.Content = bar;
        FitBar();
        BuildList();
    }

    private void ShowSync()
    {
        if (_where != null) _where.Text = App.MemoSync.Status;
        if (_sync == null) return;
        _sync.IsEnabled = !App.MemoSync.Running;
        ToolTip.SetTip(_sync, $"{(App.NotesCloud.LoggedIn ? Strings.Current.SyncNow : Strings.Current.MemoSyncTitle)} — {App.MemoSync.Status}");
    }

    /// <summary>좁거나 글자가 크면 안내를 감춰 제목과 단추가 잘리지 않게 한다.</summary>
    private void FitBar()
    {
        if (_where != null) _where.IsVisible = (Bounds.Width > 0 ? Bounds.Width : Width) >= 480 * UiScale.Current;
    }

    private void Pick(string? keyword)
    {
        _keyword = keyword != null && string.Equals(_keyword, keyword, StringComparison.OrdinalIgnoreCase) ? null : keyword;
        if (_keyword != null) { _write.Text = ""; _typing.Stop(); }
        _note = "";
        BuildList();
        _scroll.Offset = default;
    }

    private void BuildList()
    {
        var s = Strings.Current;
        var now = _built = App.Notes.Now;
        var text = Written;
        var adding = _newKeyword.IsKeyboardFocusWithin;   // 메모가 바뀌어 다시 그려도 적던 키워드와 커서를 잃지 않는다
        (_newKeyword.Parent as Panel)?.Children.Remove(_newKeyword);

        _top.Children.Clear();
        foreach (var (word, count) in NoteKeywords.Top(App.Notes.All, 8))
        {
            var on = string.Equals(word, _keyword, StringComparison.OrdinalIgnoreCase);
            var chip = Chip(on ? $"✓ {word} {count}" : $"{word} {count}", on ? "on" : "top", () => Pick(word));
            AutomationProperties.SetName(chip, s.BoardKeywordCount(word, count));
            _top.Children.Add(chip);
        }
        _topLabel.IsVisible = _top.IsVisible = _top.Children.Count > 0;

        _list.Children.Clear();
        var searching = _keyword != null || text.Length > 0;
        if (searching)
        {
            var found = _keyword != null ? NoteKeywords.With(App.Notes.All, _keyword) : NoteKeywords.Search(App.Notes.All, text);
            _say.Text = _keyword != null ? s.BoardKeywordCount(_keyword, found.Count) : found.Count > 0 ? s.NoteSimilar : s.BoardNoSimilar;
            foreach (var n in found) _list.Children.Add(Card(n, now, true));
        }
        else
        {
            _say.Text = _note;
            foreach (var (group, notes) in NoteBoard.Arrange(App.Notes.All, now))
            {
                var heading = Heading(s.BoardGroup(group));
                heading.Margin = new Thickness(0, _list.Children.Count == 0 ? 0 : 8, 0, 0);
                _list.Children.Add(heading);
                foreach (var n in notes) _list.Children.Add(Card(n, now, false));
            }
            if (App.Notes.IsEmpty)
                _list.Children.Add(new StackPanel
                {
                    Spacing = 8, Margin = new Thickness(0, 96, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { new DuoIcon { Icon = "note", ColorKey = "AppTextMid", Width = 40, Height = 40 }, Centered(Text(s.BoardEmpty, "FsTitle", "AppTextHi")), Centered(Text(s.BoardEmptyHint, "FsBody", "AppTextMid")) },
                });
        }
        _say.IsVisible = !string.IsNullOrEmpty(_say.Text);
        if (adding) _newKeyword.Focus();
    }

    private Control Card(Note note, DateTimeOffset now, bool found)
    {
        var s = Strings.Current;
        var (age, open, name) = (NoteBoard.AgeOf(note, now), _open == note.Id, NameOf(note));
        var title = Text(name, "FsMemo", "AppTextHi");
        title.Classes.Add("memo");   // 글꼴은 설정에서 고른다
        title.FontWeight = FontWeight.SemiBold;
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxLines = 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var when = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Top };
        if (note.Bookmarked) when.Children.Add(new DuoIcon { Icon = "bookmark", ColorKey = "AppTextHi", Width = 16, Height = 16 });
        when.Children.Add(Text(s.NoteWhen(note.Updated, now), "FsMid", "AppTextHi"));
        when.Children.Add(new DuoIcon { Icon = "caret-down", ColorKey = "AppTextHi", Width = 14, Height = 14, RenderTransform = open ? new RotateTransform(180) : null });
        Grid.SetColumn(when, 1);
        var summary = new StackPanel { Spacing = 2, Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10, Children = { title, when } } } };

        // 오래된 메모는 제목과 키워드만. 펼치거나 찾았을 때는 내용까지.
        if (open || found || age < 2) foreach (var line in note.Preview(open ? 200 : 4)) summary.Children.Add(Line(line, open));
        if (note.RemindAt is { } at)
        {
            var label = Text(s.AlarmTime(at, now), "FsMid", "AppTextHi");
            summary.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new DuoIcon { Icon = "bell", ColorKey = "AppTextHi", Width = 15, Height = 15 }, label } });
        }
        var head = new Button { Classes = { "notehead" }, Content = summary };
        AutomationProperties.SetName(head, $"{name}, {s.NoteWhen(note.Updated, now)}");
        head.Click += (_, _) => { _open = open ? null : note.Id; _newKeyword.Text = ""; BuildList(); };
        var body = new StackPanel { Spacing = 8, Children = { head } };

        var chips = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        foreach (var k in NoteKeywords.Of(note))
        {
            var chip = Chip(open ? k + " ×" : k, $"age{age}", () => { if (open) _ = TryAsync(() => App.Notes.RemoveKeywordAsync(note.Id, k)); else Pick(k); });
            if (open) AutomationProperties.SetName(chip, s.BoardRemoveKeyword(k));
            chips.Children.Add(chip);
        }
        if (open) chips.Children.Add(_newKeyword);
        if (chips.Children.Count > 0) body.Children.Add(chips);

        if (open)
        {
            body.Children.Add(new WrapPanel
            {
                ItemSpacing = 6, LineSpacing = 6,
                Children =
                {
                    Act(note.Bookmarked ? s.BoardUnbookmark : s.BoardBookmark, () => _ = TryAsync(() => App.Notes.ToggleBookmarkAsync(note.Id))),
                    Act(s.BoardToFront, async () => { if (await TryAsync(() => App.Notes.BringToFrontAsync(note.Id))) Done(s.BoardFronted(name)); }),
                    Act(s.BoardEdit, () => NoteEditDialog.Open(this, note.Id)),
                    Act(s.NoteTrash, () => _ = TrashAsync(note)),
                },
            });
        }
        if (found && _keyword == null) body.Children.Add(new WrapPanel { Children = { Act(s.NoteJoin, () => Join(note)) } });

        var paw = new PawMark(age) { VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumn(body, 1);
        return new Border { Classes = { "notecard" }, Child = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10, Children = { paw, body } } };
    }

    /// <summary>메모의 글 한 줄. 체크 표시는 글꼴마다 크기가 달라서 아이콘으로 그린다.</summary>
    private Control Line(string line, bool whole)
    {
        var check = line[0] is '☐' or '☑';
        var text = Text(check ? line[1..].TrimStart() : line, "FsMemo", "AppTextHi");
        text.Classes.Add("memo");
        text.TextWrapping = TextWrapping.Wrap;
        if (!whole) { text.MaxLines = 2; text.TextTrimming = TextTrimming.CharacterEllipsis; }
        if (!check) return text;
        Grid.SetColumn(text, 1);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 5,
            Children = { new DuoIcon { Icon = line[0] == '☑' ? "check-on" : "check-off", ColorKey = "AppTextHi", Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center }, text },
        };
    }

    private async void Save()
    {
        if (_saving) return;
        _saving = true;
        try
        {
            await MemoText.CommitAsync(_write);
            if (Written.Length == 0) { _say.Text = Strings.Current.NoteEmpty; _say.IsVisible = true; _write.Focus(); return; }
            if (await TryAsync(() => App.Notes.AddAsync(Written, fromDraft: false))) Done(Strings.Current.BoardSaved);
        }
        finally { _saving = false; }
    }

    private async void Join(Note note)
    {
        if (_saving) return;
        _saving = true;
        try
        {
            await MemoText.CommitAsync(_write);
            if (Written.Length > 0 && await TryAsync(() => App.Notes.JoinAsync(note.Id, Written))) Done(Strings.Current.BoardJoined(NameOf(note)));
        }
        finally { _saving = false; }
    }

    /// <summary>적던 글을 비우고 보드 전체로 돌아가 맨 위에서 결과를 알린다.</summary>
    private void Done(string message)
    {
        _write.Text = "";
        _typing.Stop();
        _keyword = null;
        _note = message;
        BuildList();
        _scroll.Offset = default;
        _write.Focus();
    }

    internal static string NameOf(Note note) => note.Title is { Length: > 0 } t ? t.Length > 60 ? t[..60].TrimEnd() + "…" : t : Strings.Current.NoteUntitled;

    /// <summary>휴지통으로 옮기고 [실행 취소]를 보인다.</summary>
    internal static async Task<bool> TrashAsync(Note note)
    {
        if (!await TryAsync(() => App.Notes.TrashAsync(note.Id))) return false;
        var s = Strings.Current;
        Snackbar.Info(s.NoteTrashed(NameOf(note)), s.SnackbarUndo, () => _ = TryAsync(() => App.Notes.RestoreAsync(note.Id)));
        return true;
    }

    private static Button Chip(string text, string kind, Action click)
    {
        var chip = new Button { Classes = { "keyword", kind }, Content = text };
        chip.Click += (_, _) => click();
        return chip;
    }

    private static Button Act(string text, Action click)
    {
        var button = new Button { Classes = { "outlined" }, Content = text, Padding = new Thickness(12, 4) };
        button.Click += (_, _) => click();
        return button;
    }

    private TextBlock Heading(string text)
    {
        var t = Text(text, "FsBody", "AppTextHi");
        t.FontWeight = FontWeight.SemiBold;
        return t;
    }

    /// <summary>메모를 고치고, 저장하지 못하면 알린다.</summary>
    internal static async Task<bool> TryAsync(Func<Task> change)
    {
        try { await change(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Snackbar.Error(Strings.Current.NoteSaveFailed(e.Message)); return false; }
    }

    private TextBlock Text(string text, string size, string color)
    {
        var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        t.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable(size));
        t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(color));
        return t;
    }

    private static TextBlock Centered(TextBlock t)
    {
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.TextAlignment = TextAlignment.Center;
        t.TextWrapping = TextWrapping.Wrap;
        return t;
    }

    private static Button Tool(string icon, string tip, Action click)
    {
        var b = new Button { Classes = { "tool" }, Content = new DuoIcon { Icon = icon }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(b, tip);
        AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }
}

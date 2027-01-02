// 메모 보드: 펫을 두 번 누르면 열린다. 북마크·오늘·어제·이번 주·이전으로 묶은 카드와 검색. 카드를 누르면 고치고, [새 메모]는 펫 옆의 메모 칸을 연다.
// 단축키: 새 메모 Ctrl/⌘+N · 검색 Ctrl/⌘+F · 설정 Ctrl/⌘+, · 정보 F1 · 창 닫기 Ctrl/⌘+W.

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
    private const double CardWidth = 220, Gap = 12, Side = 16;
    private static NoteBoardWindow? _instance;

    public static void Open()
    {
        if (_instance is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        _instance = new NoteBoardWindow(App.Companion!.Anchor);
        _instance.Show();
        _instance.Activate();
    }

    private readonly TextBox _search = new() { Width = 200, VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _bar = new();
    private readonly StackPanel _list = new() { Margin = new Thickness(Side, 4, Side, 20) };
    private readonly ScrollViewer _scroll;
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private int _columns;
    private TextBlock? _where;

    private NoteBoardWindow(Window near)
    {
        Platform.TitleBarStyle.Attach(this, "AppSurface", hideTitle: true);
        Width = 860; Height = 620; MinWidth = 560; MinHeight = 400;
        CenterNear(near);

        _search.TextChanged += (_, _) => { _typing.Stop(); _typing.Start(); };
        _typing.Tick += (_, _) => { _typing.Stop(); BuildList(); };
        _scroll = new ScrollViewer { Content = _list };
        var root = new DockPanel();
        DockPanel.SetDock(_bar, Dock.Top);
        root.Children.Add(_bar);
        root.Children.Add(_scroll);
        Content = root;
        Build();

        SizeChanged += (_, _) => { FitBar(); if (Columns() != _columns) BuildList(); };
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        void Rebuild() => Dispatcher.UIThread.Post(Build);
        void Refill() => Dispatcher.UIThread.Post(BuildList);
        Strings.Changed += Rebuild;
        App.Notes.Changed += Refill;
        Activated += (_, _) => BuildList();   // 날이 바뀌면 묶음과 알람 글이 달라진다
        UiScale.Changed += Rebuild;
        Closed += (_, _) => { _instance = null; UiScale.Changed -= Rebuild; _typing.Stop(); Strings.Changed -= Rebuild; App.Notes.Changed -= Refill; };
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
        else if (e.Key == Key.Escape && !string.IsNullOrEmpty(_search.Text)) _search.Text = "";
        else if (e.KeyModifiers != mod) return;
        else if (e.Key == Key.N) QuickMemoWindow.Open();
        else if (e.Key == Key.F) { _search.Focus(); _search.SelectAll(); }
        else if (e.Key == Key.OemComma) SettingsWindow.Open(this);
        else if (e.Key == Key.W) Close();
        else return;
        e.Handled = true;
    }

    private void Build()
    {
        var s = Strings.Current;
        Title = WindowTitle.Of(s.BoardTitle);
        _search.PlaceholderText = s.BoardSearch;
        AutomationProperties.SetName(_search, s.BoardSearch);

        var title = Text(s.BoardTitle, "FsTitle", "AppTextHi");
        title.FontWeight = FontWeight.ExtraBold;
        var where = _where = Text(s.BoardThisPcOnly, "FsSmall", "AppTextMid");
        var create = new Button
        {
            Classes = { "outlined" }, Padding = new Thickness(12, 4), MinHeight = 32, VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new DuoIcon { Icon = "plus", ColorKey = "AppPrimary" }, new TextBlock { Text = s.BoardNew, VerticalAlignment = VerticalAlignment.Center } } },
        };
        create.Click += (_, _) => QuickMemoWindow.Open();

        (_search.Parent as Panel)?.Children.Remove(_search);   // 언어를 바꿔 다시 만들 때
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto,Auto"), ColumnSpacing = 8, Margin = new Thickness(Side, 6) };
        Control[] items = [title, where, _search, create, Tool("app", s.DockMenuOpenWindow, App.OpenHome), Tool("settings", s.SettingsTooltip, () => SettingsWindow.Open(this))];
        for (var i = 0; i < items.Length; i++) { Grid.SetColumn(items[i], i); grid.Children.Add(items[i]); }
        var bar = new Border { BorderThickness = new Thickness(0, 0, 0, 1), MinHeight = 44, Child = grid };
        bar.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        bar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStroke"));
        _bar.Content = bar;
        FitBar();
        BuildList();
    }

    /// <summary>좁거나 글자가 크면 안내를 감추고 검색칸을 줄여 제목과 단추가 잘리지 않게 한다.</summary>
    private void FitBar()
    {
        var wide = (Bounds.Width > 0 ? Bounds.Width : Width) >= 700 * UiScale.Current;
        if (_where != null) _where.IsVisible = wide;
        _search.Width = wide ? 200 : 130;
    }

    private int Columns() => Math.Max(1, (int)((Bounds.Width > 0 ? Bounds.Width : Width) - 2 * Side + Gap) / (int)(CardWidth * UiScale.Current + Gap));

    private void BuildList()
    {
        var s = Strings.Current;
        var now = App.Notes.Now;
        _columns = Columns();
        _list.Children.Clear();
        var groups = NoteBoard.Arrange(App.Notes.All, _search.Text ?? "", now);
        foreach (var (group, notes) in groups)
        {
            var heading = Text(s.BoardGroup(group), "FsMid", "AppTextMid");
            heading.Margin = new Thickness(0, 14, 0, 8);
            _list.Children.Add(heading);
            // 카드 높이는 저마다 다르고 줄마다 위를 맞춘다.
            var grid = new Grid { ColumnSpacing = Gap, RowSpacing = Gap };
            for (var c = 0; c < _columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            for (var i = 0; i < notes.Count; i++)
            {
                if (i % _columns == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var card = Card(notes[i], now);
                Grid.SetColumn(card, i % _columns);
                Grid.SetRow(card, i / _columns);
                grid.Children.Add(card);
            }
            _list.Children.Add(grid);
        }
        if (groups.Count > 0) return;
        if (App.Notes.IsEmpty)
        {
            _list.Children.Add(new StackPanel
            {
                Spacing = 8, Margin = new Thickness(0, 96, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                Children = { new DuoIcon { Icon = "note", ColorKey = "AppTextMid", Width = 40, Height = 40 }, Centered(Text(s.BoardEmpty, "FsTitle", "AppTextHi")), Centered(Text(s.BoardEmptyHint, "FsBody", "AppTextMid")) },
            });
        }
        else
        {
            var none = Text(s.BoardNoMatch, "FsBody", "AppTextMid");
            none.Margin = new Thickness(0, 24);
            _list.Children.Add(none);
        }
    }

    private Control Card(Note note, DateTimeOffset now)
    {
        var s = Strings.Current;
        var title = Text(note.Title is { Length: > 0 } t ? t : s.NoteUntitled, "FsBody", "AppTextHi");
        title.Classes.Add("user");   // 사용자가 적은 글은 시스템 글꼴 (fonts.md §3)
        title.FontWeight = FontWeight.SemiBold;
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxLines = 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.Margin = new Thickness(0, 5, 0, 0);

        var mark = new Button { Classes = { "tool" }, Content = new DuoIcon { Icon = "bookmark" }, VerticalAlignment = VerticalAlignment.Top, Opacity = note.Bookmarked ? 1 : 0.4 };
        ToolTip.SetTip(mark, s.BoardBookmark);
        AutomationProperties.SetName(mark, $"{title.Text} {s.BoardBookmark}");
        mark.Click += async (_, e) => { e.Handled = true; await TryAsync(() => App.Notes.ToggleBookmarkAsync(note.Id)); };
        Grid.SetColumn(mark, 1);
        var body = new StackPanel { Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { title, mark } } } };

        if (note.Preview(6) is { Count: > 0 } lines)
        {
            var rows = new StackPanel { Spacing = 2, Margin = new Thickness(0, 2, 8, 0) };
            foreach (var line in lines)
            {
                // 체크 표시는 글꼴마다 크기가 달라서 아이콘으로 그린다.
                var check = line[0] is '☐' or '☑';
                var text = Text(check ? line[1..].TrimStart() : line, "FsMid", "AppTextMid");
                text.Classes.Add("user");
                text.TextWrapping = TextWrapping.Wrap;
                text.MaxLines = lines.Count == 1 ? 6 : 2;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                if (!check) { rows.Children.Add(text); continue; }
                Grid.SetColumn(text, 1);
                rows.Children.Add(new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 5,
                    Children = { new DuoIcon { Icon = line[0] == '☑' ? "check-on" : "check-off", ColorKey = "AppTextMid", Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Top }, text },
                });
            }
            body.Children.Add(rows);
        }
        if (note.RemindAt is { } at)
        {
            var label = Text(s.AlarmTime(at, now), "FsSmall", "AppTextHi");
            var chip = new Border
            {
                Padding = new Thickness(8, 2), CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new DuoIcon { Icon = "bell", ColorKey = "AppPrimary", Width = 14, Height = 14 }, label } },
            };
            chip.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppCursor"));
            body.Children.Add(chip);
        }

        var card = new Button { Classes = { "notecard" }, Content = body };
        AutomationProperties.SetName(card, title.Text);
        card.Click += (_, _) => NoteEditDialog.Open(this, note.Id);
        return card;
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

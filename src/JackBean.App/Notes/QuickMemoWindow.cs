// 메모 칸: 펫을 한 번 누르면 바로 옆에 뜬다. Enter 로 저장하고 칸은 열어 둔다(이어서 적을 수 있게). Esc 나 펫을 다시 누르면 닫힌다.
// 다른 앱을 눌러도 닫지 않는다 — 보면서 옮겨 적을 수 있게. 저장하지 않고 닫은 글은 남아 있다가 다시 열면 보인다.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JackBean.App.Icons;
using JackBean.App.Notifications;
using JackBean.App.Pet;
using JackBean.Domain.Notes;
using JackBean.Domain.Window;

namespace JackBean.App.Notes;

internal sealed class QuickMemoWindow : Window
{
    private const double PanelWidth = 360, Shadow = 12;
    private static QuickMemoWindow? _instance;

    public static bool IsOpen => _instance != null;

    /// <summary>펫을 눌렀다.</summary>
    public static void Toggle()
    {
        if (_instance is { } open) open.Close();
        else Open();
    }

    public static void Open()
    {
        if (_instance == null)
        {
            App.Companion!.EnsureVisible();   // 숨겨 두었으면 나온다 — 옆에 설 펫이 있어야 한다
            _instance = new QuickMemoWindow(App.Companion.Anchor);
            _instance.Show();
        }
        _instance.Activate();
        _instance._text.Focus();
    }

    public static void CloseIfOpen() => _instance?.Close();

    private readonly Window _anchor;
    private readonly TextBox _text;
    private readonly AlarmPicker _alarm = new();
    private readonly TextBlock _error, _next;
    private readonly Control _nextRow;
    private readonly DispatcherTimer _keep = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly StackPanel _similar = new() { Spacing = 6, IsVisible = false };
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _saving;

    private QuickMemoWindow(Window anchor)
    {
        var s = Strings.Current;
        _anchor = anchor;
        Title = WindowTitle.Of(s.NoteQuickTitle);
        Width = PanelWidth + 2 * Shadow;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        WindowStartupLocation = WindowStartupLocation.Manual;
        Opacity = 0; // 자리를 잡은 뒤에 보인다

        _text = MemoText.Create(s.NoteQuickTitle, 72, 220);
        _text.PlaceholderText = s.NoteQuickHint;
        _text.Text = App.Notes.NewDraft?.Body;
        _text.CaretIndex = _text.Text?.Length ?? 0;
        _error = Small("", "AppDanger");
        _error.IsVisible = false;
        _next = Small("", "AppTextMid");
        _next.TextWrapping = TextWrapping.NoWrap;
        _next.TextTrimming = TextTrimming.CharacterEllipsis;
        _alarm.Reset(null);

        var close = new Button { Classes = { "tool" }, Content = new DuoIcon { Icon = "x" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -4, -6, -4) };
        ToolTip.SetTip(close, $"{s.AboutClose} (Esc)");
        Avalonia.Automation.AutomationProperties.SetName(close, s.AboutClose);
        close.Click += (_, _) => Close();   // Esc 와 같다 — 적다 만 글은 초안으로 남는다
        var save = new Button { Classes = { "accent" }, Content = s.NoteSaveNew };
        save.Click += (_, _) => Save();
        var board = new Button { Content = s.NoteOpenBoard, Padding = new Thickness(12, 4) };
        board.Bind(FontSizeProperty, this.GetResourceObservable("FsSmall"));
        board.Click += (_, _) => NoteBoardWindow.Open();

        _nextRow = Row(new DuoIcon { Icon = "bell", ColorKey = "AppTextMid", Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center }, _next, null);
        var line = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 2) };
        line.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppStroke"));

        var card = new Border
        {
            Padding = new Thickness(14, 12, 14, 8), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), BoxShadow = BoxShadows.Parse("0 2 10 0 #40000000"),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Row(null, Small(s.NoteQuickTitle, "AppTextMid"), close), _text, _error, _similar,
                    Row(null, _alarm.View, save), line, _nextRow,
                    Row(null, Small(s.NoteQuickKeys, "AppTextMid"), board),
                },
            },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStrokeStrong"));
        Content = new Border { Padding = new Thickness(Shadow), Child = card };

        _text.TextChanged += (_, _) => { _error.IsVisible = false; _keep.Stop(); _keep.Start(); _look.Stop(); _look.Start(); };
        _look.Tick += (_, _) => ShowSimilar();
        _keep.Tick += (_, _) => KeepDraft();
        _text.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true;
            Save();
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            var close = e.Key == Key.Escape || (e.Key == Key.W && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control));
            if (!close) return;
            e.Handled = true;
            Close();
        });

        App.Notes.Changed += ShowNextAlarm;
        App.Notes.Changed += ShowSimilar;
        ShowNextAlarm();
        ShowSimilar();
        (anchor as PetWindow)?.Talk(true);   // 옆에서 적는 동안 펫은 제자리에 머문다
        anchor.PositionChanged += OnAnchorMoved;
        anchor.PropertyChanged += OnAnchorChanged;
        SizeChanged += (_, _) => Place();
        ScalingChanged += (_, _) => Place();
        Opened += (_, _) => Dispatcher.UIThread.Post(() => { Place(); Opacity = 1; _text.Focus(); }, DispatcherPriority.Loaded);
        Closed += (_, _) =>
        {
            _instance = null;
            App.Notes.Changed -= ShowNextAlarm;
            App.Notes.Changed -= ShowSimilar;
            _look.Stop();
            anchor.PositionChanged -= OnAnchorMoved;
            anchor.PropertyChanged -= OnAnchorChanged;
            (anchor as PetWindow)?.Talk(false);
            if (!_saving) KeepDraft();
        };
    }

    private TextBlock Small(string text, string color)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        t.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsSmall"));
        t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(color));
        return t;
    }

    private static Grid Row(Control? left, Control middle, Control? right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = left == null && right == null ? 0 : 6 };
        if (left != null) grid.Children.Add(left);
        Grid.SetColumn(middle, left == null ? 0 : 1);
        Grid.SetColumnSpan(middle, left == null ? 2 : 1);
        grid.Children.Add(middle);
        if (right != null) { Grid.SetColumn(right, 2); grid.Children.Add(right); }
        return grid;
    }

    /// <summary>적는 글과 비슷한 메모를 둘까지 보인다 — 이미 있는 목록을 다시 만들지 않게.</summary>
    private void ShowSimilar()
    {
        _look.Stop();
        var (s, now) = (Strings.Current, App.Notes.Now);
        _similar.Children.Clear();
        foreach (var note in NoteKeywords.Similar(App.Notes.All, _text.Text ?? "", 2))
        {
            if (_similar.Children.Count == 0) _similar.Children.Add(Memo(s.NoteSimilar, "AppTextHi", 1));
            var title = Memo($"{NoteBoardWindow.NameOf(note)} · {s.NoteWhen(note.Updated, now)}", "AppTextHi", 2);
            title.FontWeight = FontWeight.SemiBold;
            var join = new Button { Classes = { "outlined" }, Content = s.NoteJoin, Padding = new Thickness(12, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            join.Click += (_, _) => Save(note.Id);
            var body = new StackPanel { Spacing = 2, Children = { title } };
            if (string.Join(", ", note.Preview(5).Select(l => l.TrimStart('☐', '☑', ' '))) is { Length: > 0 } excerpt) body.Children.Add(Memo(excerpt, "AppTextHi", 2));
            body.Children.Add(join);
            Grid.SetColumn(body, 1);
            _similar.Children.Add(new Border { Classes = { "notecard" }, Child = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, Children = { new PawMark(NoteBoard.AgeOf(note, now), 22) { VerticalAlignment = VerticalAlignment.Top }, body } } });
        }
        _similar.IsVisible = _similar.Children.Count > 0;
    }

    private TextBlock Memo(string text, string color, int lines)
    {
        var t = Small(text, color);
        t.Classes.Add("memo");
        t.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsMemo"));
        t.MaxLines = lines;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    /// <param name="into">이어 쓸 메모. null 이면 새 메모.</param>
    private async void Save(string? into = null)
    {
        if (_saving) return;
        _saving = true;
        _keep.Stop();
        try
        {
            await MemoText.CommitAsync(_text);
            if (string.IsNullOrWhiteSpace(_text.Text)) { Fail(Strings.Current.NoteEmpty); return; }
            if (into == null) await App.Notes.AddAsync(_text.Text, _alarm.Value);
            else
            {
                await App.Notes.JoinAsync(into, _text.Text, _alarm.Value);
                await App.Notes.KeepDraftAsync(null, "");   // 이어 쓴 글은 더는 초안이 아니다
            }
            _text.Text = "";
            _alarm.Reset(null);
            _keep.Stop();
            (_anchor as PetWindow)?.BePetted();
            PetBubble.Say(_anchor, into == null ? Strings.Current.NoteKept : Strings.Current.NoteJoinedSay);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail(Strings.Current.NoteSaveFailed(e.Message)); _keep.Start(); }
        finally
        {
            _saving = false;
            _text.Focus();
        }
    }

    private void Fail(string message)
    {
        _error.Text = message;
        _error.IsVisible = true;
    }

    private async void KeepDraft()
    {
        _keep.Stop();
        if (_saving) return;
        try { await App.Notes.KeepDraftAsync(null, _text.Text ?? ""); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Snackbar.Error(Strings.Current.NoteSaveFailed(e.Message)); }
    }

    private void ShowNextAlarm()
    {
        var note = App.Notes.NextAlarm();
        _nextRow.IsVisible = note != null;
        if (note != null) _next.Text = Strings.Current.NoteNextAlarm(Strings.Current.AlarmTime(note.RemindAt!.Value, App.Notes.Now), note.Title);
    }

    private void OnAnchorMoved(object? sender, PixelPointEventArgs e) => Place();

    private void OnAnchorChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && !_anchor.IsVisible) Close();   // 숨겼거나 파일을 받으러 독으로 바뀌었다
    }

    private void Place()
    {
        if ((_anchor.Screens.ScreenFromWindow(_anchor) ?? _anchor.Screens.Primary) is not { } screen || Bounds.Width <= 0) return;
        var (at, scale, work) = (_anchor.DesktopScaling, DesktopScaling, screen.WorkingArea);
        var target = new RectD(_anchor.Position.X, _anchor.Position.Y, _anchor.Bounds.Width * at, _anchor.Bounds.Height * at);
        var (x, y) = SidePlacement.Beside(target, new RectD(work.X, work.Y, work.Width, work.Height), Math.Ceiling(Bounds.Width * scale), Math.Ceiling(Bounds.Height * scale));
        var position = new PixelPoint((int)Math.Round(x), (int)Math.Round(y));
        if (Position != position) Position = position;
    }
}

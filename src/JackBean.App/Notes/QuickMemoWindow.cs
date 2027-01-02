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

        var save = new Button { Classes = { "accent" }, Content = s.NoteSave };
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
                    Small(s.NoteQuickTitle, "AppTextMid"), _text, _error,
                    Row(null, _alarm.View, save), line, _nextRow,
                    Row(null, Small(s.NoteQuickKeys, "AppTextMid"), board),
                },
            },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("AppSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("AppStrokeStrong"));
        Content = new Border { Padding = new Thickness(Shadow), Child = card };

        _text.TextChanged += (_, _) => { _error.IsVisible = false; _keep.Stop(); _keep.Start(); };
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
        ShowNextAlarm();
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

    private async void Save()
    {
        if (_saving) return;
        _saving = true;
        _keep.Stop();
        try
        {
            await MemoText.CommitAsync(_text);
            if (string.IsNullOrWhiteSpace(_text.Text)) { Fail(Strings.Current.NoteEmpty); return; }
            await App.Notes.AddAsync(_text.Text, _alarm.Value);
            _text.Text = "";
            _alarm.Reset(null);
            _keep.Stop();
            (_anchor as PetWindow)?.BePetted();
            PetBubble.Say(_anchor, Strings.Current.NoteKept);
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

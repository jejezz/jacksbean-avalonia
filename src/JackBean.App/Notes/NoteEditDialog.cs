using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using JackBean.App.Dialogs;
using JackBean.App.Notifications;
using JackBean.Domain.Notes;

namespace JackBean.App.Notes;

/// <summary>
/// 보드의 카드를 누르면 뜨는 메모 고치기: 글·알람·휴지통. 저장 Ctrl/⌘+Enter(또는 S), 닫기 Esc — 고친 글이 있으면 물어본다.
/// 쓰는 동안 1초마다 초안을 남겨서, 저장하기 전에 앱이 꺼져도 다시 열면 이어서 쓸 수 있다.
/// </summary>
internal sealed class NoteEditDialog : DialogBase
{
    public static void Open(Window owner, string id)
    {
        if (App.Notes.Find(id) is { } note) _ = new NoteEditDialog(note).ShowDialog(owner);
    }

    private readonly Note _note;
    private readonly TextBox _text;
    private readonly AlarmPicker _alarm = new();
    private readonly DispatcherTimer _keep = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _done, _asking;

    private NoteEditDialog(Note note)
    {
        var s = Strings.Current;
        _note = note;
        Title = WindowTitle.Of(s.NoteEditTitle);
        MinWidth = MaxWidth = 520;

        var heading = new TextBlock { Text = s.NoteEditTitle, FontWeight = FontWeight.Bold };
        heading.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FsTitle"));
        _text = MemoText.Create(s.NoteEditTitle, 200, 420);
        _text.Text = App.Notes.DraftOf(note.Id) ?? note.Body;
        _text.CaretIndex = _text.Text.Length;
        _alarm.Reset(note.RemindAt);

        var trash = new Button { Content = s.NoteTrash, Padding = new Thickness(12, 6), Margin = new Thickness(-12, 0, 0, 0) };
        trash.Click += (_, _) => Trash();
        var cancel = new Button { Content = s.CommonCancel };
        cancel.Click += (_, _) => Close();
        var save = new Button { Classes = { "accent" }, Content = s.NoteSave };
        save.Click += (_, _) => Save();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } };
        Grid.SetColumn(buttons, 2);
        Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 12,
            Children = { heading, _text, _alarm.View, new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { trash, buttons } } },
        };

        _text.TextChanged += (_, _) => { _keep.Stop(); if (!_done) _keep.Start(); };
        _keep.Tick += (_, _) => { _keep.Stop(); _ = NoteBoardWindow.TryAsync(() => App.Notes.KeepDraftAsync(_note.Id, _text.Text ?? "")); };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            var mod = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            if (e.Key == Key.Escape) Close();
            else if (e.KeyModifiers == mod && e.Key is Key.Enter or Key.S) Save();
            else if (e.KeyModifiers == mod && e.Key == Key.W) Close();
            else return;
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Opened += (_, _) => Dispatcher.UIThread.Post(() => _text.Focus());
        Closing += (_, e) =>
        {
            if (_done || !(Edited || _alarm.Changed)) return;
            e.Cancel = true;
            Ask();
        };
        Closed += (_, _) => _keep.Stop();
    }

    private bool Edited => (_text.Text ?? "").Replace("\r\n", "\n") != _note.Body;

    private async void Ask()
    {
        if (_asking) return;
        _asking = true;
        var s = Strings.Current;
        var answer = await MessageDialog.ShowAsync(this, s.NoteUnsavedTitle, s.NoteUnsavedBody, [s.NoteDiscard, s.CommonCancel, s.NoteSave], 2, 1);
        _asking = false;
        if (answer == 2) Save();
        else if (answer == 0)
        {
            _keep.Stop();
            _done = true;
            await NoteBoardWindow.TryAsync(() => App.Notes.KeepDraftAsync(_note.Id, _note.Body));   // 남겨 둔 초안을 지운다
            CloseFromState();
        }
    }

    private async void Save()
    {
        if (_done) return;
        _keep.Stop();
        await MemoText.CommitAsync(_text);
        if (string.IsNullOrWhiteSpace(_text.Text)) { Snackbar.Info(Strings.Current.NoteEmpty); return; }
        _done = true;
        // 알람을 안 바꿨으면 지금 것을 둔다 — 고치는 사이에 울려서 확인하거나 미뤘을 수 있다.
        var saved = await NoteBoardWindow.TryAsync(() => App.Notes.EditAsync(_note.Id, _text.Text, _alarm.Changed ? _alarm.Value : App.Notes.Find(_note.Id)?.RemindAt));
        if (saved) CloseFromState(); else _done = false;
    }

    private async void Trash()
    {
        if (_done) return;
        _keep.Stop();
        _done = true;
        if (!await NoteBoardWindow.TryAsync(() => App.Notes.TrashAsync(_note.Id))) { _done = false; return; }
        CloseFromState();
        var s = Strings.Current;
        Snackbar.Info(s.NoteTrashed(_note.Title is { Length: > 0 } t ? t.Length > 30 ? t[..30].TrimEnd() + "…" : t : s.NoteUntitled), s.SnackbarUndo,
            () => _ = NoteBoardWindow.TryAsync(() => App.Notes.RestoreAsync(_note.Id)));
    }
}

using Avalonia.Threading;
using JackBean.App.Notifications;
using JackBean.App.Pet;
using JackBean.Domain.Notes;
using JackBean.Services.Notes;

namespace JackBean.App.Notes;

/// <summary>
/// 시각이 된 메모를 펫 머리 위 말풍선으로 알린다. 시각에 맞춘 타이머 대신 15초마다 본다 — 절전·시계 변경 뒤에도 놓치지 않고, 앱이 꺼진 사이에 지난 것은 켤 때 나온다.
/// [확인]하거나 [10분 뒤]로 미룰 때까지 떠 있고, 여러 개면 차례로 나온다. 펫을 숨겨 두었으면 나타날 때까지 기다린다.
/// </summary>
internal sealed class AlarmBell
{
    private readonly NoteBook _book;
    private readonly Companion _companion;
    private PetBubble? _bubble;
    private Note? _ringing;
    private bool _busy;

    public AlarmBell(NoteBook book, Companion companion)
    {
        (_book, _companion) = (book, companion);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) => Check();
        timer.Start();
        book.Changed += Check;
    }

    private void Check()
    {
        // 울리는 사이에 메모를 지웠거나 알람을 바꿨다.
        if (_ringing is { } r && _book.Find(r.Id) is var now && (now is null || now.IsTrashed || now.RemindAt != r.RemindAt)) _bubble?.Finish(PetBubble.Interrupted);
        if (!_busy) _ = RingAsync();
    }

    private async Task RingAsync()
    {
        _busy = true;
        try
        {
            while (_book.DueAlarms().FirstOrDefault() is { } note)
            {
                var anchor = _companion.Anchor;
                if (!anchor.IsVisible || PetBubble.IsShowing || anchor is PetWindow { CanTalk: false } or Windows.DockWindow { IsGuest: true }) return;   // 15초 뒤에 다시 본다
                var s = Strings.Current;
                var title = note.Title is { Length: > 0 } t ? t.Length > 60 ? t[..60].TrimEnd() + "…" : t : s.NoteUntitled;
                _ringing = note;
                _bubble = new PetBubble(anchor, "bell", $"{s.AlarmTime(note.RemindAt!.Value, _book.Now)} {title}", [s.AlarmSnooze, s.AlarmConfirm]);
                int answer;
                try { answer = await _bubble.AskAsync(); }
                finally { (_bubble, _ringing) = (null, null); }
                if (answer == PetBubble.Interrupted) return;
                await _book.SetAlarmAsync(note.Id, answer == 0 ? _book.Now + NoteAlarms.Snooze : null);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Snackbar.Error(Strings.Current.NoteSaveFailed(e.Message)); }
        finally { _busy = false; }
    }
}

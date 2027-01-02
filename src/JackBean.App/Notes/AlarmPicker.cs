using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using JackBean.App.Icons;
using JackBean.Domain.Notes;

namespace JackBean.App.Notes;

/// <summary>종 그림과 알람 고르기. 메모 칸과 메모 고치기가 함께 쓴다.</summary>
internal sealed class AlarmPicker
{
    private readonly ComboBox _box = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
    private IReadOnlyList<AlarmChoice> _choices = [];
    private DateTimeOffset? _current;

    public Control View { get; }

    public AlarmPicker()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        grid.Children.Add(new DuoIcon { Icon = "bell", ColorKey = "AppTextMid", VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(_box, 1);
        grid.Children.Add(_box);
        View = grid;
    }

    /// <summary>고를 수 있는 것을 지금 시각에 맞춰 다시 채운다. 맞춰 둔 알람이 있으면 그것, 없으면 "알람 없음"이 골라져 있다.</summary>
    public void Reset(DateTimeOffset? current)
    {
        var (s, now) = (Strings.Current, App.Notes.Now);
        _current = current;
        _choices = NoteAlarms.Choices(now, current != null);
        _box.ItemsSource = _choices.Select(c => c switch
        {
            AlarmChoice.Keep => s.AlarmTime(current!.Value, now),
            AlarmChoice.InAnHour => s.AlarmInAnHour,
            AlarmChoice.ThisEvening => s.AlarmThisEvening,
            AlarmChoice.TomorrowMorning => s.AlarmTomorrowMorning,
            _ => s.AlarmNone,
        }).ToList();
        _box.SelectedIndex = 0;
        AutomationProperties.SetName(_box, s.AlarmLabel);
    }

    private AlarmChoice Choice => _choices[Math.Max(0, _box.SelectedIndex)];

    /// <summary>처음 모습에서 바꿨다.</summary>
    public bool Changed => _box.SelectedIndex > 0;

    /// <summary>저장할 알람 시각.</summary>
    public DateTimeOffset? Value => NoteAlarms.Resolve(Choice, App.Notes.Now, _current);
}

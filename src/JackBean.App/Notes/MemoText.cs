using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace JackBean.App.Notes;

/// <summary>메모를 적는 입력칸: 여러 줄, 글꼴과 크기는 설정의 "메모" 구역에서 고른다.</summary>
internal static class MemoText
{
    public static TextBox Create(string label, double minHeight, double maxHeight)
    {
        var box = new TextBox { Classes = { "memobox" }, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = minHeight, MaxHeight = maxHeight };
        box.Bind(TextBox.FontFamilyProperty, box.GetResourceObservable("AppMemoFont"));
        box.Bind(TextBox.FontSizeProperty, box.GetResourceObservable("FsMemo"));
        box.Bind(TextBox.PlaceholderForegroundProperty, box.GetResourceObservable("AppTextMid"));   // 기본 안내 글은 너무 흐리다
        AutomationProperties.SetName(box, label);
        return box;
    }

    /// <summary>
    /// 한글을 조합하는 중에 저장하면 마지막 글자가 <see cref="TextBox.Text"/> 에 아직 없다. 입력기가 글자를 넘길 때까지 잠깐 기다리고, 넘기지 않으면 직접 넣는다.
    /// </summary>
    public static async Task CommitAsync(TextBox box)
    {
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } presenter) return;
        for (var i = 0; i < 15 && !string.IsNullOrEmpty(presenter.PreeditText); i++) await Task.Delay(20);
        if (presenter.PreeditText is not { Length: > 0 } rest) return;
        presenter.SetCurrentValue(TextPresenter.PreeditTextProperty, null);
        var text = box.Text ?? "";
        box.Text = text.Insert(Math.Clamp(box.CaretIndex, 0, text.Length), rest);
    }
}

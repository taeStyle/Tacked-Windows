// 처음 편집할 때 뜨는 저장 안내(맥 Editor.swift 의 EditNotice). 창 전체를 덮어 뒤쪽 클릭을 막고, 카드만 보인다.
// 키(Enter 확인, Esc 닫기)는 EditWindow 가 받는다. 그래서 여기 있는 것은 포커스를 가져가지 않는다.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tacked.Core;

namespace Tacked.App;

sealed class EditNotice : Canvas
{
    const double TextWidth = 320;

    readonly Border card;
    readonly CheckBox hide;

    public EditNotice(Action confirm)
    {
        Background = Brushes.Transparent;   // 투명해도 클릭을 받는다
        Cursor = Cursors.Arrow;
        MouseDown += (_, e) => e.Handled = true;
        MouseUp += (_, e) => e.Handled = true;

        var title = HudKit.Label(EditText.NoticeTitle, 14);
        title.FontWeight = FontWeights.SemiBold;
        var body = HudKit.Label(EditText.NoticeBody);
        body.TextWrapping = TextWrapping.Wrap;
        body.Opacity = 0.75;
        body.Margin = new Thickness(0, 8, 0, 14);

        hide = new CheckBox
        {
            Content = HudKit.Label(EditText.NoticeHide), Focusable = false, VerticalAlignment = VerticalAlignment.Center,
        };
        var okText = HudKit.Label(EditText.NoticeOk);
        okText.HorizontalAlignment = HorizontalAlignment.Center;
        var ok = new HudButton(okText, "", 64) { Normal = HudKit.Blue, ToolTip = null, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Refresh();
        ok.Click += confirm;
        var row = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(ok, Dock.Right);
        row.Children.Add(hide);
        row.Children.Add(ok);

        var stack = new StackPanel { Width = TextWidth };
        stack.Children.Add(title);
        stack.Children.Add(body);
        stack.Children.Add(row);
        card = HudKit.Panel(stack);
        card.Padding = new Thickness(18, 16, 18, 14);
#pragma warning disable WPF0001
        // 카드는 늘 어두우니 체크 상자도 Windows 설정과 상관없이 어두운 모양으로
        card.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Dark.xaml"),
        });
#pragma warning restore WPF0001
        Children.Add(card);
    }

    /// "앞으로 보지 않기"를 골랐는지.
    public bool Hide
    {
        get => hide.IsChecked == true;
        set => hide.IsChecked = value;
    }

    public Size CardSize()
    {
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return card.DesiredSize;
    }

    public void MoveTo(double x, double y)
    {
        SetLeft(card, x);
        SetTop(card, y);
    }
}

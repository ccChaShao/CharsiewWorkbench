using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Workbench.App.Dialogs;

public sealed record CountdownDraft(string Name, DateTime TargetAt);

public partial class CountdownDialog : Window
{
    public CountdownDialog()
    {
        InitializeComponent();
        var suggested = DateTime.Now.AddHours(1);
        DateBox.Text = suggested.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeBox.Text = suggested.ToString("HH:mm", CultureInfo.InvariantCulture);
        Loaded += (_, _) =>
        {
            NameBox.Focus();
        };
    }

    public CountdownDraft? Result { get; private set; }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void QuickDate_Click(object sender, RoutedEventArgs e)
    {
        var now = DateTime.Now;
        DateTime target;
        switch ((sender as Button)?.Tag as string)
        {
            case "Tonight":
                target = now.Date.AddHours(18);
                if (target <= now) target = target.AddDays(1);
                break;
            case "Tomorrow":
                target = now.Date.AddDays(1).AddHours(9);
                break;
            case "Week":
                target = now.AddDays(7);
                break;
            default:
                return;
        }

        DateBox.Text = target.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeBox.Text = target.ToString("HH:mm", CultureInfo.InvariantCulture);
        HideError();
    }

    private void Input_Changed(object sender, TextChangedEventArgs e)
    {
        HideError();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowError("先给这个节点起个名字吧。");
            NameBox.Focus();
            return;
        }

        var dateFormats = new[] { "yyyy-MM-dd", "yyyy-M-d", "yyyy/MM/dd", "yyyy/M/d" };
        var timeFormats = new[] { "HH:mm", "H:mm" };
        if (!DateTime.TryParseExact(DateBox.Text.Trim(), dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            ShowError("日期格式不正确，请按「2027-01-01」这样的格式填写。");
            DateBox.Focus();
            return;
        }

        if (!DateTime.TryParseExact(TimeBox.Text.Trim(), timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            ShowError("时间格式不正确，请按「09:00」这样的 24 小时制填写。");
            TimeBox.Focus();
            return;
        }

        var target = date.Date + time.TimeOfDay;
        if (target <= DateTime.Now)
        {
            ShowError("目标时间需要晚于当前时间，请调整日期或时间。");
            return;
        }

        Result = new CountdownDraft(name, target);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void HideError()
    {
        ErrorText.Visibility = Visibility.Collapsed;
    }
}

using System.Windows;
using System.Windows.Controls;

namespace VacuumSim.App.Views;

public partial class MessageDialog : Window
{
    private int _result = -1;

    private MessageDialog() { InitializeComponent(); WindowTheme.UseDarkTitleBar(this); }

    /// <summary>Returns the index of the chosen button, or -1 if the dialog was closed. The last button cancels.</summary>
    public static int Show(Window? owner, string title, string message, params string[] buttons)
    {
        var dialog = new MessageDialog
        {
            Title = title, Owner = owner,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };
        dialog.Message.Text = message;
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var b = new Button { Content = buttons[i], Margin = new(8, 0, 0, 0), MinWidth = 84, IsDefault = i == 0, IsCancel = i == buttons.Length - 1 };
            if (i == 0) b.Style = (Style)dialog.FindResource("Primary");
            b.Click += (_, _) => { dialog._result = index; dialog.Close(); };
            dialog.Buttons.Children.Add(b);
        }
        dialog.ShowDialog();
        return dialog._result;
    }
}

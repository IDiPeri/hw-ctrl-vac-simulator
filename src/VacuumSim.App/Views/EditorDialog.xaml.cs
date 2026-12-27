using System.Windows;
using VacuumSim.App.ViewModels.Editors;

namespace VacuumSim.App.Views;

public partial class EditorDialog : Window
{
    public EditorDialog() { InitializeComponent(); WindowTheme.UseDarkTitleBar(this); }

    private void OnAccept(object sender, RoutedEventArgs e) { if (((EditorViewModel)DataContext).TryApply()) DialogResult = true; }
}

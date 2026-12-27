using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using VacuumSim.App.ViewModels;

namespace VacuumSim.App.Views;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public MainWindow()
    {
        InitializeComponent();
        // Display scaling can leave less room than the default size needs.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        WindowTheme.UseDarkTitleBar(this);
        _timer.Tick += (_, _) => { var elapsed = _clock.Elapsed; _clock.Restart(); Model.Tick(elapsed); };
        Loaded += (_, _) => _timer.Start();
    }

    private MainViewModel Model => (MainViewModel)DataContext;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!Model.ConfirmDiscard()) { e.Cancel = true; return; }
        _timer.Stop();
        Model.Dispose();
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        Model.ZoomByCommand.Execute(e.Delta > 0 ? 1.1 : 1 / 1.1);
        e.Handled = true;
    }

    private void OnDismissMenu(object sender, MouseButtonEventArgs e) => Model.IsMenuOpen = false;
    private void OnExit(object sender, RoutedEventArgs e) => Close();
}

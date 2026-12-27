using System.Windows;
using VacuumSim.App.Services;
using VacuumSim.App.ViewModels;
using VacuumSim.App.Views;
using VacuumSim.Core.Persistence;

namespace VacuumSim.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // An error dialog during loading would otherwise count as the last window closing.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new MainWindow { DataContext = new MainViewModel(new SystemStore(), new DialogService()) };
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();
    }
}

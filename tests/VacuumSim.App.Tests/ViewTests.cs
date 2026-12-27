using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VacuumSim.App.ViewModels;
using VacuumSim.App.ViewModels.Editors;
using VacuumSim.App.Views;

namespace VacuumSim.App.Tests;

/// <summary>
/// Loads the real windows, off screen, in each mode and fails on any binding error. Set VACSIM_SCREENSHOTS
/// to a folder to keep an image of each.
/// </summary>
public class ViewTests
{
    [Fact]
    public void Every_view_loads_without_binding_errors()
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { ShowAll(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static void ShowAll()
    {
        var errors = new ErrorListener();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        // Not the real App class: constructing that queues its startup, which would use the real data folder.
        var wpf = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        wpf.Resources.MergedDictionaries.Add(new() { Source = new("/VacuumSim.App;component/Themes/Dark.xaml", UriKind.Relative) });

        using var app = new TestApp();
        var main = app.Main;
        var window = OffScreen(new MainWindow { DataContext = main });
        Capture(window, "1-configure");
        main.IsMenuOpen = true;
        Capture(window, "2-menu");

        foreach (var id in new[] { "Chamber", "TurboPump", "SlitValve", "Room", "AirLockRough" })
        {
            var dialog = OffScreen(new EditorDialog { DataContext = EditorFactory.For(main.CurrentSystem.Find(id), app.Store.Materials) });
            Capture(dialog, "3-edit-" + id);
            dialog.Close();
        }

        main.StartCommand.Execute(null);
        main.PlayPauseCommand.Execute(null); // hold the window's own timer; time is moved by hand below
        var io = main.Simulator!.Io;
        foreach (var tag in new[] { "RoughPump.Run", "ForelineValve.Open", "TurboPump.Run", "Door.Open" }) io.Write(tag, 1);
        main.Simulator.Advance(TimeSpan.FromMinutes(15));
        io.Write("Door.Open", 0);
        main.Simulator.Advance(TimeSpan.FromMilliseconds(500));
        Capture(window, "4-simulate");
        CheckContextMenu(window, app.Item<ValveViewModel>("Door"), "Open", "Close");
        CheckContextMenu(window, app.Item<PumpViewModel>("TurboPump"), "Turn on", "Turn off");
        main.Simulator.ForceReadback("TurboPump.Braking", 1);
        main.Simulator.ForceReadback("Chamber.Pressure", 0);
        main.Simulator.ForceReadback("SlitValve.IsOpened", 1);
        Capture(window, "5-faults");
        main.StopCommand.Execute(null);

        app.Dialogs.OpenPath = Directory.GetFiles(app.Store.LogsFolder).Single();
        main.OpenLogCommand.Execute(null);
        main.Position = 60;
        main.IsComparing = true;
        Capture(window, "6-playback");
        window.Close();

        Assert.Empty(app.Dialogs.Errors);
        Assert.True(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
    }

    /// <summary>Opens an item's right-click menu and checks its entries reach the item's commands.</summary>
    private static void CheckContextMenu(Window window, ComponentViewModel item, params string[] enabled)
    {
        var owner = Descendants(window).OfType<FrameworkElement>().First(e => e.ContextMenu is not null && ReferenceEquals(e.DataContext, item));
        var menu = owner.ContextMenu!;
        menu.PlacementTarget = owner;
        menu.IsOpen = true;
        Capture(menu, "7-menu-" + item.Definition.Id);
        var entries = menu.Items.OfType<MenuItem>().ToList();
        Assert.All(entries, e => Assert.NotNull(e.Command));
        Assert.Equal(enabled, entries.Where(e => e.IsEnabled).Select(e => (string)e.Header));
        menu.IsOpen = false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private static T OffScreen<T>(T window) where T : Window
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -10000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Show();
        return window;
    }

    private static void Capture(FrameworkElement window, string name)
    {
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        window.UpdateLayout();
        if (Environment.GetEnvironmentVariable("VACSIM_SCREENSHOTS") is not { Length: > 0 } folder) return;
        var image = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(window);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        png.Save(file);
    }

    private sealed class ErrorListener : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { }
        public override void WriteLine(string? message) => Messages.Add(message ?? "");
    }
}

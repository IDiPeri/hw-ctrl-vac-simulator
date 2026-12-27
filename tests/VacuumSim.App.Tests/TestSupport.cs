using VacuumSim.App.Services;
using VacuumSim.App.ViewModels;
using VacuumSim.App.ViewModels.Editors;
using VacuumSim.Core.Persistence;

namespace VacuumSim.App.Tests;

internal sealed class FakeDialogs : IDialogService
{
    public string? OpenPath { get; set; }
    public SaveChoice Choice = SaveChoice.Cancel;
    public int SaveQuestions;
    public List<string> Errors { get; } = [];
    public Action<EditorViewModel>? OnEdit;

    public string? PickFileToOpen(string title, string filter, string folder) => OpenPath;
    public string? PickFileToSave(string title, string filter, string folder, string fileName) => null;
    public SaveChoice AskToSave(string systemName) { SaveQuestions++; return Choice; }
    public void ShowError(string title, string message) => Errors.Add($"{title}: {message}");
    public bool Edit(EditorViewModel editor) { OnEdit?.Invoke(editor); return OnEdit is not null && editor.TryApply(); }
}

/// <summary>A main view model over a throwaway data folder.</summary>
internal sealed class TestApp : IDisposable
{
    public TestApp()
    {
        Store = new(Path.Combine(Path.GetTempPath(), "vacsim-" + Guid.NewGuid().ToString("N")));
        Main = new(Store, Dialogs);
    }

    public FakeDialogs Dialogs { get; } = new();
    public SystemStore Store { get; }
    public MainViewModel Main { get; }

    public T Item<T>(string id) where T : ComponentViewModel => Main.Canvas.Components.OfType<T>().Single(c => c.Definition.Id == id);

    /// <summary>Runs the timer for an amount of real time.</summary>
    public void Run(double seconds) { for (int i = 0; i < seconds * 20; i++) Main.Tick(TimeSpan.FromMilliseconds(50)); }

    /// <summary>Changes one numeric field through its editor.</summary>
    public void SetNumber(string id, string label, string text)
    {
        Dialogs.OnEdit = e => e.Fields.OfType<NumberField>().Single(f => f.Label == label).Text = text;
        Item<ComponentViewModel>(id).ConfigureCommand.Execute(null);
        Dialogs.OnEdit = null;
    }

    public void Dispose() { Main.Dispose(); Directory.Delete(Store.Root, true); }
}

using System.Windows;
using Microsoft.Win32;
using VacuumSim.App.ViewModels.Editors;
using VacuumSim.App.Views;

namespace VacuumSim.App.Services;

public enum SaveChoice { Save, Discard, Cancel }

/// <summary>Everything the view models need to ask the user, so they can be tested without windows.</summary>
public interface IDialogService
{
    string? PickFileToOpen(string title, string filter, string folder);
    string? PickFileToSave(string title, string filter, string folder, string fileName);
    SaveChoice AskToSave(string systemName);
    void ShowError(string title, string message);
    /// <summary>Returns true when the user accepted valid values.</summary>
    bool Edit(EditorViewModel editor);
}

public sealed class DialogService : IDialogService
{
    private static Window? Owner => Application.Current.MainWindow is { IsLoaded: true } w ? w : null;

    public string? PickFileToOpen(string title, string filter, string folder)
    {
        var d = new OpenFileDialog { Title = title, Filter = filter, InitialDirectory = folder };
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public string? PickFileToSave(string title, string filter, string folder, string fileName)
    {
        var d = new SaveFileDialog { Title = title, Filter = filter, InitialDirectory = folder, FileName = fileName, DefaultExt = ".json" };
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public SaveChoice AskToSave(string systemName) =>
        MessageDialog.Show(Owner, "Unsaved changes", $"Save the changes to \"{systemName}\"?", "Save", "Don't save", "Cancel") switch
        {
            0 => SaveChoice.Save, 1 => SaveChoice.Discard, _ => SaveChoice.Cancel,
        };

    public void ShowError(string title, string message) => MessageDialog.Show(Owner, title, message, "OK");

    public bool Edit(EditorViewModel editor) => new EditorDialog { DataContext = editor, Owner = Owner }.ShowDialog() == true;
}

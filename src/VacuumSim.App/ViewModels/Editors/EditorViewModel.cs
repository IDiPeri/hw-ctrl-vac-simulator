using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using VacuumSim.Core.Model;

namespace VacuumSim.App.ViewModels.Editors;

/// <summary>A labelled entry in an editor dialog.</summary>
public abstract partial class Field(string label) : ObservableObject
{
    public string Label { get; } = label;
    [ObservableProperty] private bool _isVisible = true;
    [ObservableProperty] private string? _error;
    /// <summary>Sets <see cref="Error"/> and returns whether the value can be used.</summary>
    public virtual bool Validate() => true;
}

public sealed class Heading(string label) : Field(label);

public sealed partial class TextField(string label, string value) : Field(label)
{
    [ObservableProperty] private string _text = value;
}

public sealed partial class NumberField(string label, string unit, double? value, double min = 0, bool minAllowed = true, bool optional = false) : Field(label)
{
    [ObservableProperty] private string _text = value?.ToString("G15", CultureInfo.InvariantCulture) ?? "";
    public string Unit { get; } = unit;
    public double? Value => double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    public double Required => Value!.Value;

    partial void OnTextChanged(string value) => Validate();

    public override bool Validate()
    {
        if (string.IsNullOrWhiteSpace(Text)) Error = optional ? null : "Enter a number";
        else if (Value is not { } v) Error = "Not a number";
        else if (v < min || (v == min && !minAllowed)) Error = string.Create(CultureInfo.InvariantCulture, $"Must be {(minAllowed ? "at least" : "more than")} {min}");
        else Error = null;
        return Error is null;
    }
}

public sealed partial class CheckField(string label, bool value) : Field(label)
{
    [ObservableProperty] private bool _value = value;
}

public sealed record Choice(string Text, object Value)
{
    public override string ToString() => Text;
}

public sealed partial class ChoiceField(string label, IReadOnlyList<Choice> choices, object? selected) : Field(label)
{
    public IReadOnlyList<Choice> Choices { get; } = choices;
    [ObservableProperty] private Choice _selected = choices.FirstOrDefault(c => Equals(c.Value, selected)) ?? choices[0];
    public T Get<T>() => (T)Selected.Value;
}

/// <summary>Edits one component. Nothing is written back until <see cref="TryApply"/> succeeds.</summary>
public abstract partial class EditorViewModel(string title) : ObservableObject
{
    public string Title { get; } = title;
    public List<Field> Fields { get; } = [];
    [ObservableProperty] private string? _error;

    protected T Add<T>(T field) where T : Field { Fields.Add(field); return field; }

    protected static void ShowWhen(CheckField owner, params Field[] fields)
    {
        void Update() { foreach (var f in fields) f.IsVisible = owner.Value; }
        owner.PropertyChanged += (_, _) => Update();
        Update();
    }

    protected static void ShowWhen(ChoiceField owner, Func<bool> condition, params Field[] fields)
    {
        void Update() { foreach (var f in fields) f.IsVisible = condition(); }
        owner.PropertyChanged += (_, _) => Update();
        Update();
    }

    public bool TryApply()
    {
        bool ok = true;
        foreach (var f in Fields.Where(f => f.IsVisible)) ok &= f.Validate(); // every field, so all errors show
        Error = ok ? CrossCheck() : "Correct the marked values.";
        if (Error is not null) return false;
        Apply();
        return true;
    }

    /// <summary>Checks between fields that are each valid on their own.</summary>
    protected virtual string? CrossCheck() => null;
    protected abstract void Apply();

    /// <summary>Keeps an existing binding, creates one with the default tag, or removes it.</summary>
    protected static IoPointDefinition? Point(bool wanted, IoPointDefinition? current, string defaultTag) => wanted ? current ?? new(defaultTag) : null;
}

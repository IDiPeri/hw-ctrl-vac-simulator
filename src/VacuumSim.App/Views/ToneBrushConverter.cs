using System.Globalization;
using System.Windows;
using System.Windows.Data;
using VacuumSim.App.ViewModels;

namespace VacuumSim.App.Views;

/// <summary>Looks up the theme brush for a <see cref="Tone"/>.</summary>
public sealed class ToneBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Application.Current.FindResource("Tone." + (value is Tone t ? t : Tone.Off));

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

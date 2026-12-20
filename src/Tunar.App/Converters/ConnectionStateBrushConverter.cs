using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

using Tunar.Models;

namespace Tunar.App.Converters;

public sealed class ConnectionStateBrushConverter : IValueConverter
{
	public static readonly ConnectionStateBrushConverter Instance = new();

	public object? Convert(
		object? value,
		Type targetType,
		object? parameter,
		CultureInfo culture)
	{
		string key = value is ConnectionState state
			? state switch
			{
				ConnectionState.Connected => "Brush.Status.Connected",
				ConnectionState.Connecting => "Brush.Status.Connecting",
				_ => "Brush.Status.Disconnected",
			}
			: "Brush.Status.Disconnected";

		var app = Application.Current;
		return app is not null
			&& app.TryFindResource(key, app.ActualThemeVariant, out object? resource)
			&& resource is IBrush brush
			? brush
			: (object)Brushes.Transparent;
	}

	public object? ConvertBack(
		object? value,
		Type targetType,
		object? parameter,
		CultureInfo culture)
		=> throw new NotSupportedException();
}

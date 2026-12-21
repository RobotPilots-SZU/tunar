using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;

using Tunar.Models;

namespace Tunar.App.Converters;

public sealed class ConnectionStateTextConverter : IValueConverter
{
	public static readonly ConnectionStateTextConverter Instance = new();

	public object? Convert(
		object? value,
		Type targetType,
		object? parameter,
		CultureInfo culture)
	{
		string key = value is ConnectionState state
			? state switch
			{
				ConnectionState.Connected => "String.Status.Connected",
				ConnectionState.Connecting => "String.Status.Connecting",
				_ => "String.Status.Disconnected",
			}
			: "String.Status.Disconnected";

		var app = Application.Current;
		return app is not null
			&& app.TryFindResource(key, app.ActualThemeVariant, out object? resource)
			&& resource is string text
			? text
			: value?.ToString();
	}

	public object? ConvertBack(
		object? value,
		Type targetType,
		object? parameter,
		CultureInfo culture)
		=> throw new NotSupportedException();
}

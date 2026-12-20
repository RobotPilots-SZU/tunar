using System.Globalization;

using Avalonia.Data.Converters;

using Tunar.Models;

namespace Tunar.App.Converters;

public sealed class PropertyTypeEqualityConverter : IValueConverter
{
	public static readonly PropertyTypeEqualityConverter IsEnum8 = new(PropertyType.Enum8, false);
	public static readonly PropertyTypeEqualityConverter IsNotEnum8 = new(PropertyType.Enum8, true);

	readonly PropertyType expectedType;
	readonly bool invert;

	PropertyTypeEqualityConverter(PropertyType expectedType, bool invert)
	{
		this.expectedType = expectedType;
		this.invert = invert;
	}

	public object Convert(
		object? value,
		Type targetType,
		object? parameter,
		CultureInfo culture)
	{
		bool matches = value is PropertyType type && type == expectedType;
		return invert ? !matches : matches;
	}

	public object ConvertBack(
		object? value,
		Type targetType,
		object? parameter,
		CultureInfo culture)
		=> throw new NotSupportedException();
}

using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Tunar.Models;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

static class PropertyValueParser
{
	static readonly CompositeFormat ValueUnsupportedTypeFormat =
		CompositeFormat.Parse(Strings.ValueUnsupportedType);

	public static bool TryParse(
		PropertyType type,
		string? text,
		out PropertyValue value,
		out string? errorMessage,
		ImmutableDictionary<byte, string>? enumLabels = null)
	{
		value = default;
		if (string.IsNullOrWhiteSpace(text))
		{
			errorMessage = Strings.ValueEmpty;
			return false;
		}

		string trimmed = text.Trim();
		switch (type)
		{
			case PropertyType.F32:
				if (float.TryParse(
					trimmed,
					NumberStyles.Float,
					CultureInfo.InvariantCulture,
					out float f))
				{
					value = f;
					errorMessage = null;
					return true;
				}

				errorMessage = Strings.ValueInvalidF32;
				return false;

			case PropertyType.I32:
				if (int.TryParse(
					trimmed,
					NumberStyles.Integer,
					CultureInfo.InvariantCulture,
					out int i))
				{
					value = i;
					errorMessage = null;
					return true;
				}

				errorMessage = Strings.ValueInvalidI32;
				return false;

			case PropertyType.U32:
				if (uint.TryParse(
					trimmed,
					NumberStyles.Integer,
					CultureInfo.InvariantCulture,
					out uint u))
				{
					value = u;
					errorMessage = null;
					return true;
				}

				errorMessage = Strings.ValueInvalidU32;
				return false;

			case PropertyType.Bool:
				if (bool.TryParse(trimmed, out bool b))
				{
					value = b;
					errorMessage = null;
					return true;
				}

				errorMessage = Strings.ValueInvalidBool;
				return false;

			case PropertyType.Enum8:
				if (enumLabels is { Count: > 0 })
				{
					foreach (var (key, label) in enumLabels)
					{
						if (string.Equals(label, trimmed, StringComparison.OrdinalIgnoreCase))
						{
							value = key;
							errorMessage = null;
							return true;
						}
					}
				}

				if (byte.TryParse(
					trimmed,
					NumberStyles.Integer,
					CultureInfo.InvariantCulture,
					out byte e))
				{
					value = e;
					errorMessage = null;
					return true;
				}

				errorMessage = Strings.ValueInvalidEnum8;
				return false;
			default:
				errorMessage = string.Format(
					CultureInfo.CurrentCulture,
					ValueUnsupportedTypeFormat,
					type);
				return false;
		}
	}

	public static string Format(
		PropertyValue value,
		ImmutableDictionary<byte, string>? enumLabels = null) => value switch
		{
			float f => f.ToString("G9", CultureInfo.InvariantCulture),
			int i => i.ToString(CultureInfo.InvariantCulture),
			uint u => u.ToString(CultureInfo.InvariantCulture),
			bool b => b ? "true" : "false",
			byte e => enumLabels is not null && enumLabels.TryGetValue(e, out string? label)
				? label
				: e.ToString(CultureInfo.InvariantCulture),
			_ => string.Empty,
		};
}

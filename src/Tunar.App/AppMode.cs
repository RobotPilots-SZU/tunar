namespace Tunar.App;

public enum AppMode
{
	Normal,
	Mock,
	Design,
}

static class AppModeParser
{
	const string ModeOption = "--mode";

	public static bool TryParse(
		string[] args,
		out AppMode mode,
		out string? errorMessage)
	{
		mode = AppMode.Normal;
		errorMessage = null;

		for (int i = 0; i < args.Length; i++)
		{
			string arg = args[i];
			string? rawValue = null;

			if (string.Equals(arg, ModeOption, StringComparison.OrdinalIgnoreCase))
			{
				if (i + 1 >= args.Length)
				{
					errorMessage = "Missing value for --mode. Expected: Normal, Mock, or Design.";
					return false;
				}

				rawValue = args[++i];
			}
			else if (arg.StartsWith($"{ModeOption}=", StringComparison.OrdinalIgnoreCase))
			{
				rawValue = arg[(ModeOption.Length + 1)..];
			}

			if (rawValue is null)
			{
				continue;
			}

			if (!Enum.TryParse(rawValue, ignoreCase: true, out mode)
				|| !Enum.IsDefined(mode))
			{
				errorMessage = $"Invalid --mode value '{rawValue}'. Expected: Normal, Mock, or Design.";
				return false;
			}
		}

		return true;
	}
}

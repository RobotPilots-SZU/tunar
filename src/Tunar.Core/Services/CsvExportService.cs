using System.Globalization;
using System.Text;

using Tunar.Models;

namespace Tunar.Core.Services;

public interface ICsvExportService
{
	Task ExportSamplesAsync(
		string filePath,
		IReadOnlyList<StreamSample> samples,
		IReadOnlyDictionary<uint, string>? streamNames = null,
		CancellationToken cancellationToken = default);
}

public sealed class CsvExportService : ICsvExportService
{
	public async Task ExportSamplesAsync(
		string filePath,
		IReadOnlyList<StreamSample> samples,
		IReadOnlyDictionary<uint, string>? streamNames = null,
		CancellationToken cancellationToken = default)
	{
		var builder = new StringBuilder();
		_ = builder.AppendLine("timestamp_ms,stream_id,stream_name,seq,type,value");

		foreach (var sample in samples)
		{
			string name = streamNames is not null && streamNames.TryGetValue(sample.StreamId, out string? n)
				? EscapeCsv(n)
				: string.Empty;
			string valueText = sample.Value is float f
				? f.ToString("G9", CultureInfo.InvariantCulture)
				: sample.Value.ToString();

			_ = builder.Append(sample.TimestampMs).Append(',')
				.Append(sample.StreamId).Append(',')
				.Append(name).Append(',')
				.Append(sample.Seq).Append(',')
				.Append(sample.Value.Type).Append(',')
				.AppendLine(EscapeCsv(valueText));
		}

		await File.WriteAllTextAsync(filePath, builder.ToString(), Encoding.UTF8, cancellationToken)
			.ConfigureAwait(false);
	}

	static string EscapeCsv(string value) => !value.Contains(',') && !value.Contains('"') && !value.Contains('\n') ? value : $"\"{value.Replace("\"", "\"\"")}\"";
}

using System.Text.Json;

using Tunar.Models;

namespace Tunar.Core.Services;

/// <summary>
/// AOT-safe JSON import and export helpers for reusable instance templates
/// </summary>
public static class InstanceTemplateService
{
	public static async Task SaveAsync(
		string filePath,
		InstanceTemplate template,
		CancellationToken cancellationToken = default)
	{
		await using var stream = File.Create(filePath);
		await JsonSerializer.SerializeAsync(
			stream,
			template,
			TunarJsonContext.Default.InstanceTemplate,
			cancellationToken).ConfigureAwait(false);
	}

	public static async Task<InstanceTemplate> LoadAsync(
		string filePath,
		CancellationToken cancellationToken = default)
	{
		await using var stream = File.OpenRead(filePath);
		return await JsonSerializer.DeserializeAsync(
			stream,
			TunarJsonContext.Default.InstanceTemplate,
			cancellationToken).ConfigureAwait(false)
			?? throw new InvalidDataException("Instance template file is empty or invalid");
	}
}

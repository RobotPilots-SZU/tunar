using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

using Tunar.Models;

namespace Tunar.Core.Services;

public sealed record PresetStreamEntry(
	uint StreamId,
	string InstanceName,
	string PropertyName,
	uint PeriodMs,
	bool Enabled);

public sealed record PresetPropertyEntry(
	string InstanceName,
	string PropertyName,
	PropertyType Type,
	string Value);

public sealed record TunarPreset(
	string Host,
	int Port,
	ImmutableArray<PresetStreamEntry> Streams,
	ImmutableArray<PresetPropertyEntry> Properties,
	ImmutableArray<WaveformWindowConfig> WaveformWindows,
	ImmutableArray<InstanceTemplate> Templates,
	ImmutableDictionary<string, string> InstanceAliases,
	ImmutableDictionary<string, string> InstanceTemplateBindings,
	ImmutableArray<EnumMappingRule> EnumRules,
	ImmutableDictionary<string, string> PropertyAliases);

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(TunarPreset))]
[JsonSerializable(typeof(PresetStreamEntry))]
[JsonSerializable(typeof(PresetPropertyEntry))]
[JsonSerializable(typeof(WaveformWindowConfig))]
[JsonSerializable(typeof(PropertyMapping))]
[JsonSerializable(typeof(InstanceTemplate))]
[JsonSerializable(typeof(EnumMappingRule))]
[JsonSerializable(typeof(ImmutableDictionary<byte, string>))]
[JsonSerializable(typeof(ImmutableDictionary<string, PropertyMapping>))]
[JsonSerializable(typeof(ImmutableDictionary<string, string>))]
sealed partial class TunarJsonContext : JsonSerializerContext;

public interface IPresetService
{
	Task SaveAsync(string filePath, TunarPreset preset, CancellationToken cancellationToken = default);
	Task<TunarPreset> LoadAsync(string filePath, CancellationToken cancellationToken = default);
}

public sealed class PresetService : IPresetService
{
	public async Task SaveAsync(
		string filePath,
		TunarPreset preset,
		CancellationToken cancellationToken = default)
	{
		await using var stream = File.Create(filePath);
		await JsonSerializer.SerializeAsync(
			stream,
			preset,
			TunarJsonContext.Default.TunarPreset,
			cancellationToken).ConfigureAwait(false);
	}

	public async Task<TunarPreset> LoadAsync(
		string filePath,
		CancellationToken cancellationToken = default)
	{
		await using var stream = File.OpenRead(filePath);
		return await JsonSerializer.DeserializeAsync(
			stream,
			TunarJsonContext.Default.TunarPreset,
			cancellationToken).ConfigureAwait(false)
			?? throw new InvalidDataException("Preset file is empty or invalid");
	}
}

public readonly record struct PropertyEditRecord(
	PropertyRef Target,
	PropertyValue PreviousValue,
	PropertyValue NextValue);

/// <summary>
/// Undo/redo stack for property edits
/// </summary>
public sealed class PropertyEditHistory
{
	readonly Stack<PropertyEditRecord> undoStack = new();
	readonly Stack<PropertyEditRecord> redoStack = new();

	public bool CanUndo => undoStack.Count > 0;
	public bool CanRedo => redoStack.Count > 0;

	public void Record(PropertyEditRecord edit)
	{
		undoStack.Push(edit);
		redoStack.Clear();
	}

	public bool TryPopUndo(out PropertyEditRecord edit)
	{
		if (!undoStack.TryPop(out edit))
		{
			return false;
		}

		redoStack.Push(edit);
		return true;
	}

	public bool TryPopRedo(out PropertyEditRecord edit)
	{
		if (!redoStack.TryPop(out edit))
		{
			return false;
		}

		undoStack.Push(edit);
		return true;
	}

	public void Clear()
	{
		undoStack.Clear();
		redoStack.Clear();
	}
}

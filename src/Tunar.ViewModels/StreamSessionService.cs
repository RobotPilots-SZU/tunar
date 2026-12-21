using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels;

/// <summary>
/// Manages active telemetry streams, streaming state, and discovered property items
/// </summary>
public sealed class StreamSessionService : IDisposable
{
	readonly WaveformWindowRegistry windowRegistry;
	readonly Dictionary<uint, (StreamConfig Config, string Label)> activeStreams = [];
	readonly CompositeDisposable disposables = [];
	readonly Subject<bool> streamingEnabledStream = new();
	readonly Subject<ImmutableArray<(StreamConfig Config, string Label)>> streamsChanged = new();
	readonly Subject<ImmutableArray<PropertyItemViewModel>> propertyItemsChanged = new();

	public StreamSessionService(WaveformWindowRegistry windowRegistry)
	{
		this.windowRegistry = windowRegistry;

		_ = streamingEnabledStream.AddTo(disposables);
		_ = streamsChanged.AddTo(disposables);
		_ = propertyItemsChanged.AddTo(disposables);

		IsStreamingEnabled = streamingEnabledStream
			.ToReadOnlyBindableReactiveProperty(false)
			.AddTo(disposables);
	}

	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	public Observable<ImmutableArray<(StreamConfig Config, string Label)>> StreamsChanged
		=> streamsChanged;
	public Observable<ImmutableArray<PropertyItemViewModel>> PropertyItemsChanged
		=> propertyItemsChanged;

	public ImmutableArray<(StreamConfig Config, string Label)> ActiveStreamsSnapshot
		=> [.. activeStreams.Values];

	public ImmutableArray<(StreamConfig Config, string Label)> ResolveSeriesForWindow(
		int windowId)
	{
		var config = windowRegistry.FindWindowById(windowId);
		if (config is null)
		{
			return [];
		}

		var builder = ImmutableArray.CreateBuilder<(StreamConfig, string)>(
			config.StreamIds.Length);
		foreach (uint streamId in config.StreamIds)
		{
			if (activeStreams.TryGetValue(streamId, out var entry))
			{
				builder.Add(entry);
			}
		}

		return builder.ToImmutable();
	}

	public void SetDiscoveredState(
		IEnumerable<(StreamConfig Config, string Label)> streams,
		ImmutableArray<PropertyItemViewModel> propertyItems,
		bool streamingEnabled)
	{
		activeStreams.Clear();
		foreach (var entry in streams)
		{
			activeStreams[entry.Config.StreamId] = entry;
		}

		streamingEnabledStream.OnNext(streamingEnabled);
		propertyItemsChanged.OnNext(propertyItems);
		streamsChanged.OnNext(ActiveStreamsSnapshot);
	}

	public void SetStreamingEnabled(bool enabled) => streamingEnabledStream.OnNext(enabled);

	public void UpsertStream(StreamConfig config, string label, int? targetWindowId)
	{
		activeStreams[config.StreamId] = (config, label);
		windowRegistry.AssignStreamToWindow(config.StreamId, targetWindowId);
		streamsChanged.OnNext(ActiveStreamsSnapshot);
	}

	public void RemoveStreamByTarget(PropertyRef target)
	{
		uint? removedId = activeStreams
			.Where(pair => pair.Value.Config.Target == target)
			.Select(static pair => (uint?)pair.Key)
			.FirstOrDefault();

		if (removedId is uint id)
		{
			_ = activeStreams.Remove(id);
			windowRegistry.AssignStreamToWindow(id, null);
			streamsChanged.OnNext(ActiveStreamsSnapshot);
		}
	}

	public void RemoveSeriesFromWindow(int windowId, uint streamId)
	{
		if (windowRegistry.RemoveSeriesFromWindow(windowId, streamId))
		{
			streamsChanged.OnNext(ActiveStreamsSnapshot);
		}
	}

	public uint AllocateStreamId()
	{
		uint candidate = 1;
		while (activeStreams.ContainsKey(candidate))
		{
			candidate++;
		}

		return candidate;
	}

	public void Dispose() => disposables.Dispose();
}

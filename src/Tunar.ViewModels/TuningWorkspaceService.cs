using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

/// <summary>
/// Single Source of Truth for workspace state and R3 signal bus shared across ViewModels
/// </summary>
public sealed class TuningWorkspaceService : IDisposable
{
	static readonly CompositeFormat WaveformTitleFormat =
		CompositeFormat.Parse(Strings.WaveformWindowTitleFormat);

	readonly Dictionary<uint, (StreamConfig Config, string Label)> activeStreams = [];
	readonly CompositeDisposable disposables = [];
	readonly Subject<ImmutableArray<WaveformWindowConfig>> waveformWindowsStream = new();
	readonly Subject<bool> streamingEnabledStream = new();
	readonly Subject<ImmutableArray<(StreamConfig Config, string Label)>> streamsChanged = new();
	readonly Subject<ImmutableArray<PropertyItemViewModel>> propertyItemsChanged = new();
	readonly Subject<Unit> historyChanged = new();
	readonly Subject<Unit> propertyWindowRequested = new();
	readonly Subject<WaveformWindowConfig> waveformWindowRequested = new();
	readonly Subject<string> waveformWindowRemoved = new();
	readonly Subject<uint> streamRemovedFromWindow = new();

	int waveformWindowCounter;

	public TuningWorkspaceService()
	{
		_ = waveformWindowsStream.AddTo(disposables);
		_ = streamingEnabledStream.AddTo(disposables);
		_ = streamsChanged.AddTo(disposables);
		_ = propertyItemsChanged.AddTo(disposables);
		_ = historyChanged.AddTo(disposables);
		_ = propertyWindowRequested.AddTo(disposables);
		_ = waveformWindowRequested.AddTo(disposables);
		_ = waveformWindowRemoved.AddTo(disposables);
		_ = streamRemovedFromWindow.AddTo(disposables);

		WaveformWindows = waveformWindowsStream
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);

		IsStreamingEnabled = streamingEnabledStream
			.ToReadOnlyBindableReactiveProperty(false)
			.AddTo(disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> WaveformWindows { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	public Observable<ImmutableArray<(StreamConfig Config, string Label)>> StreamsChanged
		=> streamsChanged;
	public Observable<ImmutableArray<PropertyItemViewModel>> PropertyItemsChanged
		=> propertyItemsChanged;
	public Observable<Unit> HistoryChanged => historyChanged;
	public Observable<Unit> PropertyWindowRequested => propertyWindowRequested;
	public Observable<WaveformWindowConfig> WaveformWindowRequested => waveformWindowRequested;
	public Observable<string> WaveformWindowRemoved => waveformWindowRemoved;
	public Observable<uint> StreamRemovedFromWindow => streamRemovedFromWindow;

	public ImmutableArray<(StreamConfig Config, string Label)> ActiveStreamsSnapshot
		=> [.. activeStreams.Values];

	public void RequestPropertyWindow() => propertyWindowRequested.OnNext(Unit.Default);

	public void CreateWaveformWindow()
	{
		waveformWindowCounter++;
		string id = string.Create(
			CultureInfo.InvariantCulture,
			$"waveform-{waveformWindowCounter}");
		string title = string.Format(
			CultureInfo.CurrentCulture,
			WaveformTitleFormat,
			waveformWindowCounter);

		var config = new WaveformWindowConfig(id, title, []);
		waveformWindowsStream.OnNext(WaveformWindows.Value.Add(config));
		waveformWindowRequested.OnNext(config);
	}

	public void OpenWaveformWindow(string windowId)
	{
		if (WaveformWindows.Value.FirstOrDefault(w => w.Id == windowId) is { } config)
		{
			waveformWindowRequested.OnNext(config);
		}
	}

	public void RemoveWaveformWindow(string windowId)
	{
		var current = WaveformWindows.Value;
		var updated = current.RemoveAll(w => w.Id == windowId);
		if (updated.Length == current.Length)
		{
			return;
		}

		waveformWindowsStream.OnNext(updated);
		waveformWindowRemoved.OnNext(windowId);
	}

	public void ReplaceWaveformWindows(ImmutableArray<WaveformWindowConfig> windows)
	{
		foreach (var existing in WaveformWindows.Value)
		{
			waveformWindowRemoved.OnNext(existing.Id);
		}

		waveformWindowsStream.OnNext(windows);
	}

	public ImmutableArray<(StreamConfig Config, string Label)> ResolveSeriesForWindow(
		string windowId)
	{
		var config = WaveformWindows.Value.FirstOrDefault(w => w.Id == windowId);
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

	public void UpsertStream(StreamConfig config, string label, string? targetWindowId)
	{
		activeStreams[config.StreamId] = (config, label);
		AssignStreamToWindow(config.StreamId, targetWindowId);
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
			AssignStreamToWindow(id, null);
			streamsChanged.OnNext(ActiveStreamsSnapshot);
		}
	}

	public void RemoveSeriesFromWindow(string windowId, uint streamId)
	{
		var current = WaveformWindows.Value;
		var builder = ImmutableArray.CreateBuilder<WaveformWindowConfig>(current.Length);
		bool changed = false;

		foreach (var window in current)
		{
			if (window.Id == windowId && window.StreamIds.Contains(streamId))
			{
				builder.Add(window with { StreamIds = window.StreamIds.Remove(streamId) });
				changed = true;
			}
			else
			{
				builder.Add(window);
			}
		}

		if (changed)
		{
			waveformWindowsStream.OnNext(builder.ToImmutable());
			streamRemovedFromWindow.OnNext(streamId);
			streamsChanged.OnNext(ActiveStreamsSnapshot);
		}
	}

	public void NotifyHistoryChanged() => historyChanged.OnNext(Unit.Default);

	public string? FindAssignedWindowId(uint streamId)
		=> WaveformWindows.Value
			.FirstOrDefault(window => window.StreamIds.Contains(streamId))?.Id;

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

	void AssignStreamToWindow(uint streamId, string? targetWindowId)
	{
		var current = WaveformWindows.Value;
		var builder = ImmutableArray.CreateBuilder<WaveformWindowConfig>(current.Length);
		bool changed = false;

		foreach (var window in current)
		{
			bool hasStream = window.StreamIds.Contains(streamId);
			bool shouldHaveStream = !string.IsNullOrEmpty(targetWindowId)
				&& window.Id == targetWindowId;

			if (shouldHaveStream && !hasStream)
			{
				builder.Add(window with { StreamIds = window.StreamIds.Add(streamId) });
				changed = true;
			}
			else if (!shouldHaveStream && hasStream)
			{
				builder.Add(window with { StreamIds = window.StreamIds.Remove(streamId) });
				changed = true;
			}
			else
			{
				builder.Add(window);
			}
		}

		if (changed)
		{
			waveformWindowsStream.OnNext(builder.ToImmutable());
		}
	}
}

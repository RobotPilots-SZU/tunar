using System.Collections.Immutable;

using R3;

using Tunar.Core.Services;
using Tunar.Models;

namespace Tunar.ViewModels;

/// <summary>
/// Adapts IStreamService to workspace reactive state and waveform window assignments
/// </summary>
public sealed class StreamSessionService : IDisposable
{
	readonly IStreamService streamService;
	readonly WaveformWindowRegistry windowRegistry;
	readonly CompositeDisposable disposables = [];
	readonly Subject<ImmutableArray<(StreamConfig Config, string Label)>> windowAssignmentsChanged
		= new();
	readonly Subject<ImmutableArray<PropertyItemViewModel>> propertyItemsChanged = new();

	public StreamSessionService(
		IStreamService streamService,
		WaveformWindowRegistry windowRegistry)
	{
		this.streamService = streamService;
		this.windowRegistry = windowRegistry;

		_ = windowAssignmentsChanged.AddTo(disposables);
		_ = propertyItemsChanged.AddTo(disposables);

		StreamsChanged = Observable.Merge(
			streamService.StreamsChanged.Select(ToTuples),
			windowAssignmentsChanged);

		_ = streamService.StreamRemoved
			.Subscribe(streamId => windowRegistry.AssignStreamToWindow(streamId, null))
			.AddTo(disposables);
	}

	public ReadOnlyReactiveProperty<bool> IsStreamingEnabled => streamService.IsStreamingEnabled;
	public ReadOnlyReactiveProperty<int> AllocatedStreamCount => streamService.AllocatedCount;
	public ReadOnlyReactiveProperty<int> PausedStreamCount => streamService.PausedCount;
	public Observable<uint> StreamRemoved => streamService.StreamRemoved;
	public Observable<ImmutableArray<(StreamConfig Config, string Label)>> StreamsChanged { get; }
	public Observable<ImmutableArray<PropertyItemViewModel>> PropertyItemsChanged
		=> propertyItemsChanged;

	public ImmutableArray<(StreamConfig Config, string Label)> ActiveStreamsSnapshot
		=> ToTuples(streamService.Snapshot);

	public ImmutableArray<(StreamConfig Config, string Label)> ResolveSeriesForWindow(
		int windowId)
	{
		var config = windowRegistry.FindWindowById(windowId);
		if (config is null)
		{
			return [];
		}

		var byId = streamService.Snapshot.ToDictionary(static s => s.Config.StreamId);
		var builder = ImmutableArray.CreateBuilder<(StreamConfig, string)>(
			config.StreamIds.Length);
		foreach (uint streamId in config.StreamIds)
		{
			if (byId.TryGetValue(streamId, out var entry))
			{
				builder.Add((entry.Config, entry.Label));
			}
		}

		return builder.ToImmutable();
	}

	public void SetPropertyItems(ImmutableArray<PropertyItemViewModel> propertyItems)
		=> propertyItemsChanged.OnNext(propertyItems);

	public void AssignStreamToWindow(uint streamId, int? targetWindowId)
	{
		windowRegistry.AssignStreamToWindow(streamId, targetWindowId);
		windowAssignmentsChanged.OnNext(ActiveStreamsSnapshot);
	}

	public void Dispose() => disposables.Dispose();

	static ImmutableArray<(StreamConfig Config, string Label)> ToTuples(
		ImmutableArray<ManagedStreamEntry> snapshot)
		=> [.. snapshot.Select(static entry => (entry.Config, entry.Label))];
}

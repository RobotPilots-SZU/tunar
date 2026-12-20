using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

public sealed class MainViewModel : IMainViewModel
{
	static readonly CompositeFormat DiscoverCompletedFormat =
		CompositeFormat.Parse(Strings.DiscoverCompleted);
	static readonly CompositeFormat PresetSavedFormat =
		CompositeFormat.Parse(Strings.PresetSaved);
	static readonly CompositeFormat PresetLoadedFormat =
		CompositeFormat.Parse(Strings.PresetLoaded);

	readonly ITuningService tuningService;
	readonly IPresetService presetService;
	readonly ICsvExportService csvExportService;
	readonly PropertyEditHistory editHistory;
	readonly CompositeDisposable disposables = [];
	readonly Dictionary<uint, (StreamConfig Config, string Label)> activeStreams = [];
	readonly Subject<Unit> historyChanged = new();
	readonly Subject<string?> statusStream = new();

	int waveformWindowCounter;

	public MainViewModel(
		ITuningService tuningService,
		IPresetService presetService,
		ICsvExportService csvExportService,
		PropertyEditHistory editHistory,
		IConnectionViewModel connection)
	{
		this.tuningService = tuningService;
		this.presetService = presetService;
		this.csvExportService = csvExportService;
		this.editHistory = editHistory;
		Connection = connection;

		_ = historyChanged.AddTo(disposables);
		_ = statusStream.AddTo(disposables);

		StatusMessage = statusStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		var canUndoStream = historyChanged
			.Select(_ => editHistory.CanUndo)
			.Publish();
		CanUndo = canUndoStream
			.ToReadOnlyBindableReactiveProperty(editHistory.CanUndo)
			.AddTo(disposables);

		var canRedoStream = historyChanged
			.Select(_ => editHistory.CanRedo)
			.Publish();
		CanRedo = canRedoStream
			.ToReadOnlyBindableReactiveProperty(editHistory.CanRedo)
			.AddTo(disposables);

		DiscoverCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		var discoverResults = DiscoverCommand
			.SelectAwait(DiscoverCoreAsync, AwaitOperation.Drop)
			.Where(static result => result is not null)
			.Select(static result => result!)
			.Publish();

		Instances = discoverResults
			.Select(static result => result.Instances)
			.Do(onNext: DisposePreviousInstances)
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);

		ToggleStreamingCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		var toggleResults = ToggleStreamingCommand
			.SelectAwait(ToggleStreamingCoreAsync, AwaitOperation.Drop)
			.Where(static result => result.HasValue)
			.Select(static result => result!.Value);

		IsStreamingEnabled = Observable
			.Merge(discoverResults.Select(static result => result.StreamingEnabled), toggleResults)
			.ToReadOnlyBindableReactiveProperty(false)
			.AddTo(disposables);

		UndoCommand = canUndoStream
			.ToReactiveCommand(editHistory.CanUndo)
			.AddTo(disposables);
		_ = UndoCommand
			.SubscribeAwait((_, ct) => ApplyHistoryEditAsync(isUndo: true, ct), AwaitOperation.Drop)
			.AddTo(disposables);

		RedoCommand = canRedoStream
			.ToReactiveCommand(editHistory.CanRedo)
			.AddTo(disposables);
		_ = RedoCommand
			.SubscribeAwait((_, ct) => ApplyHistoryEditAsync(isUndo: false, ct), AwaitOperation.Drop)
			.AddTo(disposables);

		_ = canUndoStream.Connect().AddTo(disposables);
		_ = canRedoStream.Connect().AddTo(disposables);
		_ = discoverResults.Connect().AddTo(disposables);

		SavePresetCommand = new ReactiveCommand<string>().AddTo(disposables);
		_ = SavePresetCommand
			.SubscribeAwait(SavePresetAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		LoadPresetCommand = new ReactiveCommand<string>().AddTo(disposables);
		_ = LoadPresetCommand
			.SubscribeAwait(LoadPresetAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		OpenWaveformWindowCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		WaveformWindowRequested = OpenWaveformWindowCommand
			.Select(_ => (IWaveformWindowViewModel)CreateWaveformWindow())
			.Share();
	}

	public IConnectionViewModel Connection { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	public IReadOnlyBindableReactiveProperty<bool> CanUndo { get; }
	public IReadOnlyBindableReactiveProperty<bool> CanRedo { get; }
	public IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	public ReactiveCommand<Unit> DiscoverCommand { get; }
	public ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	public ReactiveCommand<Unit> UndoCommand { get; }
	public ReactiveCommand<Unit> RedoCommand { get; }
	public ReactiveCommand<string> SavePresetCommand { get; }
	public ReactiveCommand<string> LoadPresetCommand { get; }
	public ReactiveCommand<Unit> OpenWaveformWindowCommand { get; }
	public Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }

	public void Dispose()
	{
		DisposeInstanceItems(Instances.Value);
		Connection.Dispose();
		disposables.Dispose();
	}

	IEnumerable<PropertyItemViewModel> EnumeratePropertyItems()
	{
		foreach (var instance in Instances.Value)
		{
			foreach (var prop in instance.Properties)
			{
				if (prop is PropertyItemViewModel item)
				{
					yield return item;
				}
			}
		}
	}

	PropertyItemViewModel? FindPropertyItem(PropertyRef target)
		=> EnumeratePropertyItems().FirstOrDefault(item => item.Target == target);

	void DisposePreviousInstances(ImmutableArray<InstanceViewModel> _)
		=> DisposeInstanceItems(Instances.Value);

	static void DisposeInstanceItems(ImmutableArray<InstanceViewModel> list)
	{
		foreach (var instance in list)
		{
			foreach (var prop in instance.Properties)
			{
				(prop as IDisposable)?.Dispose();
			}
		}
	}

	async ValueTask<DiscoverSnapshot?> DiscoverCoreAsync(
		Unit _,
		CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		try
		{
			var descriptors = await tuningService
				.DiscoverAllAsync(cancellationToken)
				.ConfigureAwait(false);
			var snapshot = await tuningService
				.ListStreamsAsync(cancellationToken)
				.ConfigureAwait(false);

			activeStreams.Clear();
			var streamsByTarget = snapshot.Streams.ToDictionary(static s => s.Target);
			var instanceBuilder = ImmutableArray.CreateBuilder<InstanceViewModel>(
				descriptors.Length);

			foreach (var instance in descriptors)
			{
				var propBuilder = ImmutableArray.CreateBuilder<IPropertyItemViewModel>(
					instance.Properties.Length);
				foreach (var prop in instance.Properties)
				{
					var item = new PropertyItemViewModel(
						instance.InstanceId,
						instance.Name,
						prop,
						tuningService,
						editHistory,
						AllocateStreamId,
						OnPropertyStreamChanged,
						NotifyHistoryChanged);

					if (streamsByTarget.TryGetValue(item.Target, out var existingStream))
					{
						item.SyncStreamState(existingStream);
						activeStreams[existingStream.StreamId] = (
							existingStream,
							FormatLabel(item));
					}

					propBuilder.Add(item);
				}

				instanceBuilder.Add(new InstanceViewModel(
					instance.InstanceId,
					instance.Name,
					propBuilder.ToImmutable()));
			}

			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				DiscoverCompletedFormat,
				descriptors.Length));
			return new DiscoverSnapshot(instanceBuilder.ToImmutable(), snapshot.StreamingEnabled);
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
			return null;
		}
	}

	async ValueTask<bool?> ToggleStreamingCoreAsync(
		Unit _,
		CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		bool next = !IsStreamingEnabled.Value;
		try
		{
			await tuningService
				.SetStreamingEnabledAsync(next, cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(next ? Strings.StreamingEnabled : Strings.StreamingPaused);
			return next;
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
			return null;
		}
	}

	async ValueTask ApplyHistoryEditAsync(bool isUndo, CancellationToken cancellationToken)
	{
		bool popped = isUndo
			? editHistory.TryPopUndo(out var edit)
			: editHistory.TryPopRedo(out edit);
		if (!popped)
		{
			NotifyHistoryChanged();
			return;
		}

		var targetValue = isUndo ? edit.PreviousValue : edit.NextValue;
		statusStream.OnNext(null);
		try
		{
			await tuningService
				.SetPropertyAsync(edit.Target, targetValue, cancellationToken)
				.ConfigureAwait(false);
			FindPropertyItem(edit.Target)?.ApplyExternalValue(targetValue);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
		finally
		{
			NotifyHistoryChanged();
		}
	}

	async ValueTask SavePresetAsync(string filePath, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return;
		}

		statusStream.OnNext(null);
		try
		{
			var byTarget = EnumeratePropertyItems().ToDictionary(static item => item.Target);
			var streamEntries = new List<PresetStreamEntry>(activeStreams.Count);
			foreach (var (config, _) in activeStreams.Values)
			{
				if (byTarget.TryGetValue(config.Target, out var item))
				{
					streamEntries.Add(new PresetStreamEntry(
						config.StreamId,
						item.InstanceName,
						item.Name,
						config.PeriodMs,
						config.Enabled));
				}
			}

			var propertyEntries = new List<PresetPropertyEntry>();
			foreach (var item in byTarget.Values)
			{
				if (item.IsReadOnly || !item.LastValue.HasValue)
				{
					continue;
				}

				propertyEntries.Add(new PresetPropertyEntry(
					item.InstanceName,
					item.Name,
					item.Type,
					PropertyValueParser.Format(item.LastValue.Value)));
			}

			var preset = new TunarPreset(
				Connection.Host.Value,
				Connection.Port.Value,
				streamEntries,
				propertyEntries);
			await presetService
				.SaveAsync(filePath, preset, cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				PresetSavedFormat,
				filePath));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	async ValueTask LoadPresetAsync(string filePath, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return;
		}

		statusStream.OnNext(null);
		try
		{
			var preset = await presetService
				.LoadAsync(filePath, cancellationToken)
				.ConfigureAwait(false);
			Connection.Host.Value = preset.Host;
			Connection.Port.Value = preset.Port;

			var byName = EnumeratePropertyItems()
				.ToDictionary(static item => (item.InstanceName, item.Name));

			foreach (var entry in preset.Properties)
			{
				if (!byName.TryGetValue((entry.InstanceName, entry.PropertyName), out var item)
					|| item.IsReadOnly
					|| !PropertyValueParser.TryParse(entry.Type, entry.Value, out var value, out _))
				{
					continue;
				}

				await tuningService
					.SetPropertyAsync(item.Target, value, cancellationToken)
					.ConfigureAwait(false);
				item.ApplyExternalValue(value);
			}

			foreach (var entry in preset.Streams)
			{
				if (!byName.TryGetValue((entry.InstanceName, entry.PropertyName), out var item))
				{
					continue;
				}

				var config = new StreamConfig(
					entry.StreamId,
					item.Target,
					entry.PeriodMs,
					entry.Enabled);
				await tuningService
					.SetStreamAsync(config, cancellationToken)
					.ConfigureAwait(false);
				item.SyncStreamState(config);
				OnPropertyStreamChanged(item, config);
			}

			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				PresetLoadedFormat,
				filePath));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	WaveformWindowViewModel CreateWaveformWindow()
	{
		waveformWindowCounter++;
		return new WaveformWindowViewModel(
			$"Waveform {waveformWindowCounter}",
			tuningService,
			csvExportService,
			activeStreams.Values);
	}

	uint AllocateStreamId()
	{
		uint candidate = 1;
		while (activeStreams.ContainsKey(candidate))
		{
			candidate++;
		}

		return candidate;
	}

	void OnPropertyStreamChanged(PropertyItemViewModel item, StreamConfig? config)
	{
		if (config is null)
		{
			uint? removedId = activeStreams
				.Where(pair => pair.Value.Config.Target == item.Target)
				.Select(static pair => (uint?)pair.Key)
				.FirstOrDefault();

			if (removedId is uint id)
			{
				_ = activeStreams.Remove(id);
			}

			return;
		}

		activeStreams[config.StreamId] = (config, FormatLabel(item));
	}

	void NotifyHistoryChanged() => historyChanged.OnNext(Unit.Default);

	static string FormatLabel(PropertyItemViewModel item)
		=> $"{item.InstanceName}.{item.Name}";

	sealed record DiscoverSnapshot(
		ImmutableArray<InstanceViewModel> Instances,
		bool StreamingEnabled);
}

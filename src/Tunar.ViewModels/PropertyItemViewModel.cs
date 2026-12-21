using System.Collections.Immutable;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

public sealed class PropertyItemViewModel : IPropertyItemViewModel, IDisposable
{
	const uint DefaultPeriodMs = 10;

	readonly ITuningService tuningService;
	readonly PropertyEditHistory editHistory;
	readonly MappingStoreService mappingStore;
	readonly WaveformWindowRegistry windowRegistry;
	readonly StreamSessionService streamSession;
	readonly WorkspaceSignals signals;
	readonly bool reReadAfterWrite;
	readonly CompositeDisposable disposables = [];
	readonly Subject<string> currentValueStream = new();
	readonly Subject<string?> errorStream = new();

	public PropertyItemViewModel(
		uint instanceId,
		string instanceName,
		PropertyDescriptor descriptor,
		ITuningService tuningService,
		PropertyEditHistory editHistory,
		MappingStoreService mappingStore,
		WaveformWindowRegistry windowRegistry,
		StreamSessionService streamSession,
		WorkspaceSignals signals,
		bool reReadAfterWrite = true)
	{
		Target = new PropertyRef(instanceId, descriptor.PropertyId);
		InstanceName = instanceName;
		Name = descriptor.Name;
		Type = descriptor.Type;
		IsReadOnly = descriptor.ReadOnly;

		this.tuningService = tuningService;
		this.editHistory = editHistory;
		this.mappingStore = mappingStore;
		this.windowRegistry = windowRegistry;
		this.streamSession = streamSession;
		this.signals = signals;
		this.reReadAfterWrite = reReadAfterWrite;

		_ = currentValueStream.AddTo(disposables);
		_ = errorStream.AddTo(disposables);
		_ = EditValueText.AddTo(disposables);
		_ = IsSubscribed.AddTo(disposables);
		_ = PeriodMs.AddTo(disposables);
		_ = AssignedWaveformWindowTitle.AddTo(disposables);

		DisplayName = mappingStore.MappingsChanged
			.Select(_ => ResolveDisplayName())
			.ToReadOnlyBindableReactiveProperty(ResolveDisplayName())
			.AddTo(disposables);

		EnumOptions = mappingStore.MappingsChanged
			.Select(_ => ResolveEnumOptions())
			.ToReadOnlyBindableReactiveProperty(ResolveEnumOptions())
			.AddTo(disposables);

		CurrentValueText = currentValueStream
			.ToReadOnlyBindableReactiveProperty(string.Empty)
			.AddTo(disposables);

		ErrorMessage = errorStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		ReadCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = ReadCommand
			.SubscribeAwait(async (_, ct) => await ReadAsync(ct), AwaitOperation.Drop)
			.AddTo(disposables);

		WriteCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		WriteCommand.ChangeCanExecute(!IsReadOnly);
		_ = WriteCommand
			.SubscribeAwait(async (_, ct) => await WriteAsync(ct), AwaitOperation.Drop)
			.AddTo(disposables);

		ApplyStreamCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = ApplyStreamCommand
			.SubscribeAwait(async (_, ct) => await ApplyStreamAsync(ct), AwaitOperation.Drop)
			.AddTo(disposables);

		AliasText = new BindableReactiveProperty<string>(
			mappingStore.GetPropertyDisplayName(InstanceName, Name))
			.AddTo(disposables);

		var debouncedAlias = AliasText
			.Skip(1)
			.Debounce(TimeSpan.FromMilliseconds(300))
			.DistinctUntilChanged()
			.Publish();

		var isEditing = Observable
			.Merge(
					AliasText.Skip(1).Select(_ => true),
					debouncedAlias.Select(_ => false)
				  )
			.Prepend(false);

		_ = debouncedAlias
			.ObserveOnCurrentSynchronizationContext()
			.Where(text => !string.Equals(text, mappingStore.GetPropertyDisplayName(InstanceName, Name), StringComparison.Ordinal))
			.Subscribe(text => mappingStore.SetPropertyAlias(InstanceName, Name, text))
			.AddTo(disposables);

		_ = debouncedAlias.Connect()
			.AddTo(disposables);

		_ = mappingStore.MappingsChanged
			.Where(_ => LastValue is { })
			.Subscribe(_ => currentValueStream.OnNext(PropertyValueParser.Format(LastValue!.Value, CurrentEnumLabels)))
			.AddTo(disposables);

		_ = mappingStore.MappingsChanged
			.WithLatestFrom(isEditing, static (_, editing) => editing)
			.Where(static editing => !editing)
			.Subscribe(editing =>
				{
					string displayName = mappingStore.GetPropertyDisplayName(InstanceName, Name);
					if (!string.Equals(AliasText.Value, displayName, StringComparison.Ordinal))
					{
						AliasText.Value = displayName;
					}
				})
			.AddTo(disposables);

		_ = windowRegistry.StreamRemovedFromWindow
			.Where(streamId => ActiveStreamId == streamId)
			.Subscribe(_ => SyncStreamState(null))
			.AddTo(disposables);

		_ = windowRegistry.WaveformWindowsChanged
			.Where(_ => ActiveStreamId.HasValue)
			.Subscribe(_ =>
				AssignedWaveformWindowTitle.Value =
					windowRegistry.FindAssignedWindowTitle(ActiveStreamId!.Value))
			.AddTo(disposables);
	}

	public PropertyRef Target { get; }
	public string InstanceName { get; }
	public string Name { get; }
	public IReadOnlyBindableReactiveProperty<string> DisplayName { get; }
	public BindableReactiveProperty<string> AliasText { get; }
	public PropertyType Type { get; }
	public bool IsReadOnly { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> EnumOptions { get; }
	public IReadOnlyBindableReactiveProperty<string> CurrentValueText { get; }
	public BindableReactiveProperty<string> EditValueText { get; } = new(string.Empty);
	public BindableReactiveProperty<bool> IsSubscribed { get; } = new(false);
	public BindableReactiveProperty<uint> PeriodMs { get; } = new(DefaultPeriodMs);
	public BindableReactiveProperty<string> AssignedWaveformWindowTitle { get; }
		= new(string.Empty);
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	public ReactiveCommand<Unit> ReadCommand { get; }
	public ReactiveCommand<Unit> WriteCommand { get; }
	public ReactiveCommand<Unit> ApplyStreamCommand { get; }

	public PropertyValue? LastValue { get; private set; }
	public uint? ActiveStreamId { get; private set; }

	public string Label => $"{InstanceName}.{Name}";

	ImmutableDictionary<byte, string>? CurrentEnumLabels
		=> mappingStore.GetEnumLabels(InstanceName, Name);

	public void ApplyExternalValue(PropertyValue value)
	{
		LastValue = value;
		string formatted = PropertyValueParser.Format(value, CurrentEnumLabels);
		currentValueStream.OnNext(formatted);
		EditValueText.Value = formatted;
		errorStream.OnNext(null);
	}

	public void SyncStreamState(StreamConfig? config, string? assignedWindowTitle = null)
	{
		if (config is null)
		{
			ActiveStreamId = null;
			IsSubscribed.Value = false;
			AssignedWaveformWindowTitle.Value = string.Empty;
			return;
		}

		ActiveStreamId = config.StreamId;
		PeriodMs.Value = config.PeriodMs;
		IsSubscribed.Value = config.Enabled;
		AssignedWaveformWindowTitle.Value = assignedWindowTitle ?? string.Empty;
	}

	public void Dispose() => disposables.Dispose();

	string ResolveDisplayName()
		=> mappingStore.GetPropertyDisplayName(InstanceName, Name);

	ImmutableArray<string> ResolveEnumOptions()
	{
		if (Type != PropertyType.Enum8)
		{
			return [];
		}

		var labels = CurrentEnumLabels;
		return labels is { Count: > 0 }
			? [.. labels.OrderBy(static p => p.Key).Select(static p => p.Value)]
			: [];
	}

	async ValueTask ReadAsync(CancellationToken cancellationToken)
	{
		errorStream.OnNext(null);
		try
		{
			var (_, value) = await tuningService
				.GetPropertyAsync(Target, cancellationToken)
				.ConfigureAwait(false);
			ApplyExternalValue(value);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			errorStream.OnNext(ex.Message);
		}
	}

	async ValueTask WriteAsync(CancellationToken cancellationToken)
	{
		errorStream.OnNext(null);
		if (!PropertyValueParser.TryParse(
			Type,
			EditValueText.Value,
			out var nextValue,
			out string? parseErrorKey,
			CurrentEnumLabels))
		{
			errorStream.OnNext(parseErrorKey);
			return;
		}

		try
		{
			var previous = LastValue;
			await tuningService
				.SetPropertyAsync(Target, nextValue, cancellationToken)
				.ConfigureAwait(false);

			var applied = nextValue;
			if (reReadAfterWrite)
			{
				var (_, readBack) = await tuningService
					.GetPropertyAsync(Target, cancellationToken)
					.ConfigureAwait(false);
				applied = readBack;
			}

			if (previous.HasValue)
			{
				editHistory.Record(new PropertyEditRecord(Target, previous.Value, applied));
				signals.NotifyHistoryChanged();
			}

			ApplyExternalValue(applied);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			errorStream.OnNext(ex.Message);
		}
	}

	async ValueTask ApplyStreamAsync(CancellationToken cancellationToken)
	{
		errorStream.OnNext(null);
		try
		{
			if (IsSubscribed.Value)
			{
				uint streamId = ActiveStreamId ?? streamSession.AllocateStreamId();
				uint periodMs = PeriodMs.Value == 0 ? DefaultPeriodMs : PeriodMs.Value;
				PeriodMs.Value = periodMs;

				var config = new StreamConfig(streamId, Target, periodMs, true);
				await tuningService
					.SetStreamAsync(config, cancellationToken)
					.ConfigureAwait(false);

				ActiveStreamId = streamId;
				int? targetWindowId = windowRegistry.FindWindowIdByTitle(
					AssignedWaveformWindowTitle.Value);
				streamSession.UpsertStream(config, Label, targetWindowId);
			}
			else if (ActiveStreamId is uint existingId)
			{
				await tuningService
					.RemoveStreamAsync(existingId, cancellationToken)
					.ConfigureAwait(false);

				ActiveStreamId = null;
				streamSession.RemoveStreamByTarget(Target);
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			errorStream.OnNext(ex.Message);
		}
	}
}

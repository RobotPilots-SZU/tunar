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
	readonly Func<uint> allocateStreamId;
	readonly Action<PropertyItemViewModel, StreamConfig?>? onStreamChanged;
	readonly Action? onHistoryChanged;
	readonly bool reReadAfterWrite;
	readonly CompositeDisposable disposables = [];
	readonly BindableReactiveProperty<string> currentValueText = new(string.Empty);
	readonly Subject<string?> errorStream = new();

	public PropertyItemViewModel(
		uint instanceId,
		string instanceName,
		PropertyDescriptor descriptor,
		ITuningService tuningService,
		PropertyEditHistory editHistory,
		Func<uint> allocateStreamId,
		Action<PropertyItemViewModel, StreamConfig?>? onStreamChanged = null,
		Action? onHistoryChanged = null,
		bool reReadAfterWrite = true)
	{
		Target = new PropertyRef(instanceId, descriptor.PropertyId);
		InstanceName = instanceName;
		Name = descriptor.Name;
		Type = descriptor.Type;
		IsReadOnly = descriptor.ReadOnly;

		this.tuningService = tuningService;
		this.editHistory = editHistory;
		this.allocateStreamId = allocateStreamId;
		this.onStreamChanged = onStreamChanged;
		this.onHistoryChanged = onHistoryChanged;
		this.reReadAfterWrite = reReadAfterWrite;

		ErrorMessage = errorStream.ToReadOnlyBindableReactiveProperty(null);

		_ = currentValueText.AddTo(disposables);
		_ = EditValueText.AddTo(disposables);
		_ = IsSubscribed.AddTo(disposables);
		_ = PeriodMs.AddTo(disposables);
		_ = ErrorMessage.AddTo(disposables);
		_ = errorStream.AddTo(disposables);

		ReadCommand = new ReactiveCommand<Unit>();
		_ = ReadCommand.AddTo(disposables);
		_ = ReadCommand
			.SubscribeAwait(async (_, ct) => await ReadAsync(ct), AwaitOperation.Drop)
			.AddTo(disposables);

		WriteCommand = new ReactiveCommand<Unit>();
		WriteCommand.ChangeCanExecute(!IsReadOnly);
		_ = WriteCommand.AddTo(disposables);
		_ = WriteCommand
			.SubscribeAwait(async (_, ct) => await WriteAsync(ct), AwaitOperation.Drop)
			.AddTo(disposables);

		ApplyStreamCommand = new ReactiveCommand<Unit>();
		_ = ApplyStreamCommand.AddTo(disposables);
		_ = ApplyStreamCommand
			.SubscribeAwait(
				async (_, ct) => await ApplyStreamAsync(ct),
				AwaitOperation.Drop)
			.AddTo(disposables);
	}

	public PropertyRef Target { get; }
	public string InstanceName { get; }
	public string Name { get; }
	public PropertyType Type { get; }
	public bool IsReadOnly { get; }
	public IReadOnlyBindableReactiveProperty<string> CurrentValueText => currentValueText;
	public BindableReactiveProperty<string> EditValueText { get; } = new(string.Empty);
	public BindableReactiveProperty<bool> IsSubscribed { get; } = new(false);
	public BindableReactiveProperty<uint> PeriodMs { get; } = new(DefaultPeriodMs);
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	public ReactiveCommand<Unit> ReadCommand { get; }
	public ReactiveCommand<Unit> WriteCommand { get; }
	public ReactiveCommand<Unit> ApplyStreamCommand { get; }

	public PropertyValue? LastValue { get; private set; }
	public uint? ActiveStreamId { get; private set; }

	public void ApplyExternalValue(PropertyValue value)
	{
		LastValue = value;
		string formatted = PropertyValueParser.Format(value);
		currentValueText.Value = formatted;
		EditValueText.Value = formatted;
		errorStream.OnNext(null);
	}

	public void SyncStreamState(StreamConfig? config)
	{
		if (config is null)
		{
			ActiveStreamId = null;
			IsSubscribed.Value = false;
			return;
		}

		ActiveStreamId = config.StreamId;
		PeriodMs.Value = config.PeriodMs;
		IsSubscribed.Value = config.Enabled;
	}

	public void Dispose() => disposables.Dispose();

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
			out string? parseErrorKey))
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
				onHistoryChanged?.Invoke();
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
				uint streamId = ActiveStreamId ?? allocateStreamId();
				uint periodMs = PeriodMs.Value == 0 ? DefaultPeriodMs : PeriodMs.Value;
				PeriodMs.Value = periodMs;

				var config = new StreamConfig(streamId, Target, periodMs, true);
				await tuningService
					.SetStreamAsync(config, cancellationToken)
					.ConfigureAwait(false);

				ActiveStreamId = streamId;
				onStreamChanged?.Invoke(this, config);
			}
			else if (ActiveStreamId is uint existingId)
			{
				await tuningService
					.RemoveStreamAsync(existingId, cancellationToken)
					.ConfigureAwait(false);

				ActiveStreamId = null;
				onStreamChanged?.Invoke(this, null);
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

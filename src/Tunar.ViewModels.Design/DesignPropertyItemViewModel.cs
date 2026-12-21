using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignPropertyItemViewModel : IPropertyItemViewModel, IDisposable
{
	readonly BindableReactiveProperty<string> displayName;
	readonly BindableReactiveProperty<ImmutableArray<string>> enumOptions;
	readonly BindableReactiveProperty<string> currentValueText;
	readonly BindableReactiveProperty<string?> errorMessage = new(null);
	readonly BindableReactiveProperty<bool> hasActiveStream;
	readonly Action<DesignPropertyItemViewModel>? onWrite;
	readonly Action<DesignPropertyItemViewModel>? onStreamApply;
	DisposableBag disposables;

	public DesignPropertyItemViewModel(
		PropertyRef target,
		string instanceName,
		string name,
		PropertyType type,
		bool isReadOnly,
		string initialValue,
		bool initialSubscribed = false,
		uint initialPeriodMs = 20,
		Action<DesignPropertyItemViewModel>? onWrite = null,
		Action<DesignPropertyItemViewModel>? onStreamApply = null,
		string? alias = null,
		ImmutableArray<string>? options = null)
	{
		Target = target;
		InstanceName = instanceName;
		Name = name;
		Type = type;
		IsReadOnly = isReadOnly;
		this.onWrite = onWrite;
		this.onStreamApply = onStreamApply;

		displayName = new BindableReactiveProperty<string>(alias ?? name);
		AliasText = new BindableReactiveProperty<string>(alias ?? name);
		_ = AliasText.Subscribe(text =>
			displayName.Value = string.IsNullOrWhiteSpace(text) ? name : text.Trim())
			.AddTo(ref disposables);
		enumOptions = new BindableReactiveProperty<ImmutableArray<string>>(options ?? []);
		currentValueText = new BindableReactiveProperty<string>(initialValue);
		EditValueText = new BindableReactiveProperty<string>(initialValue);
		IsSubscribed = new BindableReactiveProperty<bool>(initialSubscribed);
		hasActiveStream = new BindableReactiveProperty<bool>(initialSubscribed);
		PeriodMs = new BindableReactiveProperty<uint>(initialPeriodMs);
		AssignedWaveformWindowTitle = new BindableReactiveProperty<string>(string.Empty);

		ReadCommand = new ReactiveCommand<Unit>();
		_ = ReadCommand.Subscribe(_ =>
		{
			errorMessage.Value = null;
			EditValueText.Value = currentValueText.Value;
		}).AddTo(ref disposables);

		WriteCommand = new ReactiveCommand<Unit>();
		_ = WriteCommand.Subscribe(_ =>
		{
			if (IsReadOnly)
			{
				errorMessage.Value = "Read-only property";
				return;
			}

			errorMessage.Value = null;
			currentValueText.Value = EditValueText.Value;
			this.onWrite?.Invoke(this);
		}).AddTo(ref disposables);

		ApplyStreamCommand = new ReactiveCommand<Unit>();
		_ = ApplyStreamCommand.Subscribe(_ =>
		{
			errorMessage.Value = null;
			if (IsSubscribed.Value)
			{
				hasActiveStream.Value = true;
			}

			this.onStreamApply?.Invoke(this);
		}).AddTo(ref disposables);

		ReleaseStreamCommand = new ReactiveCommand<Unit>();
		_ = ReleaseStreamCommand.Subscribe(_ =>
		{
			errorMessage.Value = null;
			hasActiveStream.Value = false;
			IsSubscribed.Value = false;
			AssignedWaveformWindowTitle.Value = string.Empty;
		}).AddTo(ref disposables);
	}

	public PropertyRef Target { get; }

	public string InstanceName { get; }

	public string Name { get; }

	public IReadOnlyBindableReactiveProperty<string> DisplayName => displayName;

	public BindableReactiveProperty<string> AliasText { get; }

	public PropertyType Type { get; }

	public bool IsReadOnly { get; }

	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> EnumOptions => enumOptions;

	public IReadOnlyBindableReactiveProperty<string> CurrentValueText => currentValueText;

	public BindableReactiveProperty<string> EditValueText { get; }

	public BindableReactiveProperty<bool> IsSubscribed { get; }

	public BindableReactiveProperty<uint> PeriodMs { get; }

	public BindableReactiveProperty<string> AssignedWaveformWindowTitle { get; }

	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;

	public IReadOnlyBindableReactiveProperty<bool> HasActiveStream => hasActiveStream;

	public ReactiveCommand<Unit> ReadCommand { get; }

	public ReactiveCommand<Unit> WriteCommand { get; }

	public ReactiveCommand<Unit> ApplyStreamCommand { get; }

	public ReactiveCommand<Unit> ReleaseStreamCommand { get; }

	public void SetMockValue(string value) => currentValueText.Value = value;

	public void Dispose()
	{
		disposables.Dispose();
		ReadCommand.Dispose();
		WriteCommand.Dispose();
		ApplyStreamCommand.Dispose();
		ReleaseStreamCommand.Dispose();
		displayName.Dispose();
		AliasText.Dispose();
		enumOptions.Dispose();
		currentValueText.Dispose();
		EditValueText.Dispose();
		IsSubscribed.Dispose();
		PeriodMs.Dispose();
		AssignedWaveformWindowTitle.Dispose();
		errorMessage.Dispose();
		hasActiveStream.Dispose();
	}
}

using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignPropertyItemViewModel : IPropertyItemViewModel, IDisposable
{
	readonly BindableReactiveProperty<string> displayName = new(string.Empty);
	readonly BindableReactiveProperty<ImmutableArray<string>> enumOptions = new([]);
	readonly BindableReactiveProperty<string> currentValueText = new(string.Empty);
	readonly BindableReactiveProperty<string?> errorMessage = new();
	readonly BindableReactiveProperty<bool> hasActiveStream = new();

	public PropertyRef Target { get; }

	public string InstanceName { get; } = string.Empty;

	public string Name { get; } = string.Empty;

	public IReadOnlyBindableReactiveProperty<string> DisplayName => displayName;

	public BindableReactiveProperty<string> AliasText { get; } = new(string.Empty);

	public PropertyType Type { get; }

	public bool IsReadOnly { get; }

	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> EnumOptions => enumOptions;

	public IReadOnlyBindableReactiveProperty<string> CurrentValueText => currentValueText;

	public BindableReactiveProperty<string> EditValueText { get; } = new(string.Empty);

	public BindableReactiveProperty<bool> IsSubscribed { get; } = new();

	public BindableReactiveProperty<uint> PeriodMs { get; } = new();

	public BindableReactiveProperty<string> AssignedWaveformWindowTitle { get; } =
		new(string.Empty);

	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;

	public IReadOnlyBindableReactiveProperty<bool> HasActiveStream => hasActiveStream;

	public ReactiveCommand<Unit> ReadCommand { get; } = new();

	public ReactiveCommand<Unit> WriteCommand { get; } = new();

	public ReactiveCommand<Unit> ApplyStreamCommand { get; } = new();

	public ReactiveCommand<Unit> ReleaseStreamCommand { get; } = new();

	public void Dispose()
	{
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

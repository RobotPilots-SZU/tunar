using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IPropertyItemViewModel
{
	PropertyRef Target { get; }
	string InstanceName { get; }
	string Name { get; }
	IReadOnlyBindableReactiveProperty<string> DisplayName { get; }
	BindableReactiveProperty<string> AliasText { get; }
	PropertyType Type { get; }
	bool IsReadOnly { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<string>> EnumOptions { get; }
	IReadOnlyBindableReactiveProperty<string> CurrentValueText { get; }
	BindableReactiveProperty<string> EditValueText { get; }
	BindableReactiveProperty<bool> IsSubscribed { get; }
	BindableReactiveProperty<uint> PeriodMs { get; }
	BindableReactiveProperty<string> AssignedWaveformWindowTitle { get; }
	IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	IReadOnlyBindableReactiveProperty<bool> HasActiveStream { get; }
	ReactiveCommand<Unit> ReadCommand { get; }
	ReactiveCommand<Unit> WriteCommand { get; }
	ReactiveCommand<Unit> ApplyStreamCommand { get; }
	ReactiveCommand<Unit> ReleaseStreamCommand { get; }
}

public sealed record InstanceViewModel(
	uint InstanceId,
	string Name,
	IReadOnlyBindableReactiveProperty<string> DisplayName,
	ImmutableArray<IPropertyItemViewModel> Properties);

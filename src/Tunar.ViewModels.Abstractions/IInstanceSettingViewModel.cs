using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IPropertyMappingEntryViewModel
{
	string PropertyName { get; }
	PropertyType Type { get; }
	BindableReactiveProperty<string> DisplayAlias { get; }
	BindableReactiveProperty<string> EnumLabelsText { get; }
}

public interface IInstanceSettingViewModel : IDisposable
{
	string InstanceName { get; }
	BindableReactiveProperty<string> TemplateName { get; }
	BindableReactiveProperty<string> InstanceAlias { get; }
	ImmutableArray<IPropertyMappingEntryViewModel> Properties { get; }
	IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	ReactiveCommand<Unit> SaveCommand { get; }
	Observable<Unit> Saved { get; }
}

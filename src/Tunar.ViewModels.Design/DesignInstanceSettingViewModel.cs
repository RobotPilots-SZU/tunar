using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignPropertyMappingEntryViewModel
	: IPropertyMappingEntryViewModel, IDisposable
{
	public string PropertyName { get; } = string.Empty;

	public PropertyType Type { get; }

	public BindableReactiveProperty<string> DisplayAlias { get; } = new(string.Empty);

	public BindableReactiveProperty<string> EnumLabelsText { get; } = new(string.Empty);

	public void Dispose()
	{
		DisplayAlias.Dispose();
		EnumLabelsText.Dispose();
	}
}

public sealed class DesignInstanceSettingViewModel : IInstanceSettingViewModel
{
	readonly BindableReactiveProperty<string?> errorMessage = new();

	public string InstanceName { get; } = string.Empty;

	public BindableReactiveProperty<string> TemplateName { get; } = new(string.Empty);

	public BindableReactiveProperty<string> InstanceAlias { get; } = new(string.Empty);

	public ImmutableArray<IPropertyMappingEntryViewModel> Properties { get; } = [];

	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;

	public ReactiveCommand<Unit> SaveCommand { get; } = new();

	public Observable<Unit> Saved => Observable.Empty<Unit>();

	public void Dispose()
	{
		SaveCommand.Dispose();
		TemplateName.Dispose();
		InstanceAlias.Dispose();
		errorMessage.Dispose();
	}
}

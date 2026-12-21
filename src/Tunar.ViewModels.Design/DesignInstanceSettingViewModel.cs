using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignPropertyMappingEntryViewModel(
	string propertyName,
	PropertyType type,
	string alias,
	string enumLabelsText) : IPropertyMappingEntryViewModel, IDisposable
{
	public string PropertyName { get; } = propertyName;
	public PropertyType Type { get; } = type;
	public BindableReactiveProperty<string> DisplayAlias { get; } = new(alias);
	public BindableReactiveProperty<string> EnumLabelsText { get; } = new(enumLabelsText);

	public void Dispose()
	{
		DisplayAlias.Dispose();
		EnumLabelsText.Dispose();
	}
}

public sealed class DesignInstanceSettingViewModel : IInstanceSettingViewModel
{
	readonly BindableReactiveProperty<string?> errorMessage = new(null);
	readonly Subject<Unit> saved = new();
	DisposableBag disposables;

	public DesignInstanceSettingViewModel()
		: this("wave")
	{
	}

	public DesignInstanceSettingViewModel(string instanceName)
	{
		InstanceName = instanceName;
		TemplateName = new BindableReactiveProperty<string>("WaveGen");
		InstanceAlias = new BindableReactiveProperty<string>("Signal Gen");
		Properties =
		[
			new DesignPropertyMappingEntryViewModel(
				"type",
				PropertyType.Enum8,
				"Wave Mode",
				"0=Sine\n1=Square\n2=Triangle"),
			new DesignPropertyMappingEntryViewModel(
				"freq",
				PropertyType.F32,
				"Frequency",
				string.Empty),
		];

		SaveCommand = new ReactiveCommand<Unit>();
		_ = SaveCommand.Subscribe(_ => saved.OnNext(Unit.Default))
			.AddTo(ref disposables);
	}

	public string InstanceName { get; }
	public BindableReactiveProperty<string> TemplateName { get; }
	public BindableReactiveProperty<string> InstanceAlias { get; }
	public ImmutableArray<IPropertyMappingEntryViewModel> Properties { get; }
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;
	public ReactiveCommand<Unit> SaveCommand { get; }
	public Observable<Unit> Saved => saved;

	public void Dispose()
	{
		disposables.Dispose();
		SaveCommand.Dispose();
		TemplateName.Dispose();
		InstanceAlias.Dispose();
		errorMessage.Dispose();
		saved.Dispose();

		foreach (var prop in Properties)
		{
			(prop as IDisposable)?.Dispose();
		}
	}
}

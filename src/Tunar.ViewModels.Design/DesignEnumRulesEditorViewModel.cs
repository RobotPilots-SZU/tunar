using System.Collections.Immutable;

using R3;

using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignEnumRuleEntryViewModel : IEnumRuleEntryViewModel, IDisposable
{
	public BindableReactiveProperty<string> RuleName { get; } = new(string.Empty);

	public BindableReactiveProperty<string> PatternsText { get; } = new(string.Empty);

	public BindableReactiveProperty<string> EnumLabelsText { get; } = new(string.Empty);

	public ReactiveCommand<Unit> RemoveCommand { get; } = new();

	public void Dispose()
	{
		RemoveCommand.Dispose();
		RuleName.Dispose();
		PatternsText.Dispose();
		EnumLabelsText.Dispose();
	}
}

public sealed class DesignEnumRulesEditorViewModel : IEnumRulesEditorViewModel
{
	readonly BindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>> rules = new([]);
	readonly BindableReactiveProperty<string?> errorMessage = new();

	public IReadOnlyBindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>> Rules
		=> rules;

	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;

	public ReactiveCommand<Unit> AddRuleCommand { get; } = new();

	public ReactiveCommand<Unit> SaveCommand { get; } = new();

	public Observable<Unit> Saved => Observable.Empty<Unit>();

	public void Dispose()
	{
		AddRuleCommand.Dispose();
		SaveCommand.Dispose();
		rules.Dispose();
		errorMessage.Dispose();
	}
}

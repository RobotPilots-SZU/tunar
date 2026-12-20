using System.Collections.Immutable;

using R3;

namespace Tunar.ViewModels.Abstractions;

public interface IEnumRuleEntryViewModel
{
	BindableReactiveProperty<string> RuleName { get; }
	BindableReactiveProperty<string> PatternsText { get; }
	BindableReactiveProperty<string> EnumLabelsText { get; }
	ReactiveCommand<Unit> RemoveCommand { get; }
}

public interface IEnumRulesEditorViewModel : IDisposable
{
	IReadOnlyBindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>> Rules { get; }
	IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	ReactiveCommand<Unit> AddRuleCommand { get; }
	ReactiveCommand<Unit> SaveCommand { get; }
	Observable<Unit> Saved { get; }
}

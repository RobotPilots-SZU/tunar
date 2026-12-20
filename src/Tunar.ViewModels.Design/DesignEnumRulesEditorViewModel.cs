using System.Collections.Immutable;

using R3;

using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignEnumRuleEntryViewModel : IEnumRuleEntryViewModel, IDisposable
{
	DisposableBag disposables;

	public DesignEnumRuleEntryViewModel(
		string ruleName,
		string patternsText,
		string enumLabelsText,
		Action<DesignEnumRuleEntryViewModel> onRemove)
	{
		RuleName = new BindableReactiveProperty<string>(ruleName);
		PatternsText = new BindableReactiveProperty<string>(patternsText);
		EnumLabelsText = new BindableReactiveProperty<string>(enumLabelsText);
		RemoveCommand = new ReactiveCommand<Unit>();
		_ = RemoveCommand.Subscribe(_ => onRemove(this)).AddTo(ref disposables);
	}

	public BindableReactiveProperty<string> RuleName { get; }
	public BindableReactiveProperty<string> PatternsText { get; }
	public BindableReactiveProperty<string> EnumLabelsText { get; }
	public ReactiveCommand<Unit> RemoveCommand { get; }

	public void Dispose()
	{
		disposables.Dispose();
		RemoveCommand.Dispose();
		RuleName.Dispose();
		PatternsText.Dispose();
		EnumLabelsText.Dispose();
	}
}

public sealed class DesignEnumRulesEditorViewModel : IEnumRulesEditorViewModel
{
	readonly BindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>> rules;
	readonly BindableReactiveProperty<string?> errorMessage = new(null);
	readonly Subject<Unit> saved = new();
	DisposableBag disposables;

	public DesignEnumRulesEditorViewModel()
	{
		rules = new BindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>>(
		[
			new DesignEnumRuleEntryViewModel(
				"MotorMode",
				"motor*.mode",
				"0=Idle\n1=Torque\n2=Velocity",
				RemoveRule),
		]);

		AddRuleCommand = new ReactiveCommand<Unit>();
		_ = AddRuleCommand.Subscribe(_ => rules.Value = rules.Value.Add(
			new DesignEnumRuleEntryViewModel("NewRule", "*.mode", "0=Off\n1=On", RemoveRule)))
			.AddTo(ref disposables);

		SaveCommand = new ReactiveCommand<Unit>();
		_ = SaveCommand.Subscribe(_ => saved.OnNext(Unit.Default))
			.AddTo(ref disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>> Rules
		=> rules;
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;
	public ReactiveCommand<Unit> AddRuleCommand { get; }
	public ReactiveCommand<Unit> SaveCommand { get; }
	public Observable<Unit> Saved => saved;

	void RemoveRule(DesignEnumRuleEntryViewModel item)
	{
		rules.Value = rules.Value.Remove(item);
		item.Dispose();
	}

	public void Dispose()
	{
		disposables.Dispose();
		AddRuleCommand.Dispose();
		SaveCommand.Dispose();

		foreach (var item in rules.Value)
		{
			(item as IDisposable)?.Dispose();
		}

		rules.Dispose();
		errorMessage.Dispose();
		saved.Dispose();
	}
}

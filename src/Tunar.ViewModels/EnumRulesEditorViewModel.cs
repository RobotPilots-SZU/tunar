using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

public sealed class EnumRuleEntryViewModel : IEnumRuleEntryViewModel, IDisposable
{
	readonly CompositeDisposable disposables = [];

	public EnumRuleEntryViewModel(
		string ruleName,
		string patternsText,
		string enumLabelsText,
		Action<EnumRuleEntryViewModel> onRemove,
		Action onEdited)
	{
		RuleName = new BindableReactiveProperty<string>(ruleName).AddTo(disposables);
		PatternsText = new BindableReactiveProperty<string>(patternsText).AddTo(disposables);
		EnumLabelsText = new BindableReactiveProperty<string>(enumLabelsText).AddTo(disposables);
		_ = RuleName.Skip(1).Subscribe(_ => onEdited()).AddTo(disposables);
		_ = PatternsText.Skip(1).Subscribe(_ => onEdited()).AddTo(disposables);
		_ = EnumLabelsText.Skip(1).Subscribe(_ => onEdited()).AddTo(disposables);
		RemoveCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = RemoveCommand.Subscribe(_ => onRemove(this)).AddTo(disposables);
	}

	public BindableReactiveProperty<string> RuleName { get; }
	public BindableReactiveProperty<string> PatternsText { get; }
	public BindableReactiveProperty<string> EnumLabelsText { get; }
	public ReactiveCommand<Unit> RemoveCommand { get; }

	public void Dispose() => disposables.Dispose();
}

public sealed class EnumRulesEditorViewModel : IEnumRulesEditorViewModel
{
	readonly MappingStoreService mappingStore;
	readonly CompositeDisposable disposables = [];
	readonly Subject<ImmutableArray<IEnumRuleEntryViewModel>> rulesStream = new();
	readonly Subject<Unit> localEdits = new();
	readonly Subject<string?> errorStream = new();
	readonly Subject<Unit> saved = new();

	public EnumRulesEditorViewModel(MappingStoreService mappingStore)
	{
		this.mappingStore = mappingStore;

		_ = rulesStream.AddTo(disposables);
		_ = localEdits.AddTo(disposables);
		_ = errorStream.AddTo(disposables);
		_ = saved.AddTo(disposables);

		var initialRules = BuildRuleEntries();

		Rules = rulesStream
			.ToReadOnlyBindableReactiveProperty(initialRules)
			.AddTo(disposables);

		ErrorMessage = errorStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		var isEditing = Observable
			.Merge(
				localEdits.Select(static _ => true),
				saved.Select(static _ => false))
			.Prepend(false);

		_ = mappingStore.MappingsChanged
			.WithLatestFrom(isEditing, static (_, editing) => editing)
			.Where(static editing => !editing)
			.Subscribe(_ => SyncFromStore())
			.AddTo(disposables);

		AddRuleCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = AddRuleCommand.Subscribe(_ => AddRule()).AddTo(disposables);

		SaveCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = SaveCommand.Subscribe(_ => Save()).AddTo(disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<IEnumRuleEntryViewModel>> Rules
	{ get; }
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	public ReactiveCommand<Unit> AddRuleCommand { get; }
	public ReactiveCommand<Unit> SaveCommand { get; }
	public Observable<Unit> Saved => saved;

	public void Dispose()
	{
		foreach (var item in Rules.Value)
		{
			(item as IDisposable)?.Dispose();
		}

		disposables.Dispose();
	}

	ImmutableArray<IEnumRuleEntryViewModel> BuildRuleEntries()
		=> [.. mappingStore.EnumRulesSnapshot
			.Select(rule => (IEnumRuleEntryViewModel)new EnumRuleEntryViewModel(
				rule.RuleName,
				string.Join(Environment.NewLine, rule.Patterns),
				InstanceSettingViewModel.FormatEnumLabels(rule.EnumLabels),
				RemoveRule,
				NotifyEdited))];

	void NotifyEdited() => localEdits.OnNext(Unit.Default);

	void SyncFromStore()
	{
		var previousRules = Rules.Value;
		rulesStream.OnNext(BuildRuleEntries());
		foreach (var item in previousRules)
		{
			(item as IDisposable)?.Dispose();
		}
	}

	void AddRule()
	{
		var entry = new EnumRuleEntryViewModel(
			string.Empty,
			string.Empty,
			string.Empty,
			RemoveRule,
			NotifyEdited);
		rulesStream.OnNext(Rules.Value.Add(entry));
		NotifyEdited();
	}

	void RemoveRule(EnumRuleEntryViewModel entry)
	{
		rulesStream.OnNext(Rules.Value.Remove(entry));
		entry.Dispose();
		NotifyEdited();
	}

	void Save()
	{
		errorStream.OnNext(null);
		var builder = ImmutableArray.CreateBuilder<EnumMappingRule>(Rules.Value.Length);

		foreach (var entry in Rules.Value)
		{
			string ruleName = entry.RuleName.Value.Trim();
			if (string.IsNullOrEmpty(ruleName))
			{
				errorStream.OnNext(Strings.EnumRuleNameEmpty);
				return;
			}

			var patterns = entry.PatternsText.Value
				.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries)
				.Select(static line => line.Trim())
				.Where(static line => line.Length > 0)
				.ToImmutableArray();

			if (!InstanceSettingViewModel.TryParseEnumLabels(
				ruleName,
				entry.EnumLabelsText.Value,
				out var enumLabels,
				out string? error))
			{
				errorStream.OnNext(error);
				return;
			}

			builder.Add(new EnumMappingRule(
				RuleName: ruleName,
				Patterns: patterns,
				EnumLabels: enumLabels));
		}

		mappingStore.ReplaceEnumRules(builder.ToImmutable());
		saved.OnNext(Unit.Default);
	}
}

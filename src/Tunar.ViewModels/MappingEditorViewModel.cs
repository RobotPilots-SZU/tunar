using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

public sealed class PropertyMappingEntryViewModel : IPropertyMappingEntryViewModel, IDisposable
{
	readonly CompositeDisposable disposables = [];

	public PropertyMappingEntryViewModel(
		string propertyName,
		PropertyType type,
		string alias,
		string enumLabelsText)
	{
		PropertyName = propertyName;
		Type = type;
		DisplayAlias = new BindableReactiveProperty<string>(alias).AddTo(disposables);
		EnumLabelsText = new BindableReactiveProperty<string>(enumLabelsText).AddTo(disposables);
	}

	public string PropertyName { get; }
	public PropertyType Type { get; }
	public BindableReactiveProperty<string> DisplayAlias { get; }
	public BindableReactiveProperty<string> EnumLabelsText { get; }

	public void Dispose() => disposables.Dispose();
}

public sealed class MappingEditorViewModel : IMappingEditorViewModel
{
	static readonly CompositeFormat InvalidEnumEntryFormat =
		CompositeFormat.Parse(Strings.MappingInvalidEnumEntry);

	readonly MappingStoreService mappingStore;
	readonly CompositeDisposable disposables = [];
	readonly Subject<string?> errorStream = new();
	readonly Subject<Unit> saved = new();

	public MappingEditorViewModel(
		InstanceViewModel instance,
		MappingStoreService mappingStore)
	{
		this.mappingStore = mappingStore;
		InstanceName = instance.Name;

		var existingTemplate = mappingStore.GetTemplateForInstance(instance.Name);
		string initialTemplateName = existingTemplate?.TemplateName ?? instance.Name;
		string initialInstanceAlias = existingTemplate?.InstanceAlias ?? string.Empty;

		TemplateName = new BindableReactiveProperty<string>(initialTemplateName)
			.AddTo(disposables);
		InstanceAlias = new BindableReactiveProperty<string>(initialInstanceAlias)
			.AddTo(disposables);

		var builder = ImmutableArray.CreateBuilder<IPropertyMappingEntryViewModel>(
			instance.Properties.Length);
		foreach (var prop in instance.Properties)
		{
			PropertyMapping? mapping = null;
			_ = existingTemplate?.Properties.TryGetValue(prop.Name, out mapping);
			var entry = new PropertyMappingEntryViewModel(
				prop.Name,
				prop.Type,
				mapping?.Alias ?? string.Empty,
				FormatEnumLabels(mapping?.EnumLabels));
			_ = entry.AddTo(disposables);
			builder.Add(entry);
		}

		Properties = builder.ToImmutable();

		_ = errorStream.AddTo(disposables);
		_ = saved.AddTo(disposables);

		ErrorMessage = errorStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		SaveCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = SaveCommand.Subscribe(_ => Save()).AddTo(disposables);
	}

	public string InstanceName { get; }
	public BindableReactiveProperty<string> TemplateName { get; }
	public BindableReactiveProperty<string> InstanceAlias { get; }
	public ImmutableArray<IPropertyMappingEntryViewModel> Properties { get; }
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	public ReactiveCommand<Unit> SaveCommand { get; }
	public Observable<Unit> Saved => saved;

	public void Dispose() => disposables.Dispose();

	void Save()
	{
		errorStream.OnNext(null);
		string templateName = TemplateName.Value.Trim();
		if (string.IsNullOrEmpty(templateName))
		{
			errorStream.OnNext(Strings.MappingTemplateNameEmpty);
			return;
		}

		var mappings = ImmutableDictionary.CreateBuilder<string, PropertyMapping>();
		foreach (var entry in Properties)
		{
			string? alias = string.IsNullOrWhiteSpace(entry.DisplayAlias.Value)
				? null
				: entry.DisplayAlias.Value.Trim();

			ImmutableDictionary<byte, string> enumLabels = [];
			if (entry.Type == PropertyType.Enum8
				&& !TryParseEnumLabels(
					entry.PropertyName,
					entry.EnumLabelsText.Value,
					out enumLabels,
					out string? error))
			{
				errorStream.OnNext(error);
				return;
			}

			if (alias is not null || enumLabels.Count > 0)
			{
				mappings[entry.PropertyName] = new PropertyMapping(
					Alias: alias,
					EnumLabels: enumLabels);
			}
		}

		string? instanceAlias = string.IsNullOrWhiteSpace(InstanceAlias.Value)
			? null
			: InstanceAlias.Value.Trim();

		var template = new InstanceTemplate(
			TemplateName: templateName,
			InstanceAlias: instanceAlias,
			Properties: mappings.ToImmutable());

		mappingStore.ApplyTemplateToInstance(InstanceName, template);
		saved.OnNext(Unit.Default);
	}

	internal static string FormatEnumLabels(ImmutableDictionary<byte, string>? enumLabels)
		=> enumLabels is { Count: > 0 }
			? string.Join(
				Environment.NewLine,
				enumLabels
					.OrderBy(static pair => pair.Key)
					.Select(static pair => string.Create(
						CultureInfo.InvariantCulture,
						$"{pair.Key}={pair.Value}")))
			: string.Empty;

	internal static bool TryParseEnumLabels(
		string propertyName,
		string text,
		out ImmutableDictionary<byte, string> result,
		out string? errorMessage)
	{
		var builder = ImmutableDictionary.CreateBuilder<byte, string>();
		string[] lines = text.Split(
			["\r\n", "\n", "\r"],
			StringSplitOptions.RemoveEmptyEntries);

		foreach (string rawLine in lines)
		{
			string line = rawLine.Trim();
			if (string.IsNullOrEmpty(line))
			{
				continue;
			}

			int separator = line.IndexOf('=');
			if (separator <= 0
				|| separator == line.Length - 1
				|| !byte.TryParse(
					line[..separator].Trim(),
					NumberStyles.Integer,
					CultureInfo.InvariantCulture,
					out byte key))
			{
				result = [];
				errorMessage = string.Format(
					CultureInfo.CurrentCulture,
					InvalidEnumEntryFormat,
					line,
					propertyName);
				return false;
			}

			string label = line[(separator + 1)..].Trim();
			if (string.IsNullOrEmpty(label))
			{
				result = [];
				errorMessage = string.Format(
					CultureInfo.CurrentCulture,
					InvalidEnumEntryFormat,
					line,
					propertyName);
				return false;
			}

			builder[key] = label;
		}

		result = builder.ToImmutable();
		errorMessage = null;
		return true;
	}
}

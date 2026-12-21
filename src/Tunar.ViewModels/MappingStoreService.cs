using System.Collections.Immutable;
using System.IO.Enumeration;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels;

/// <summary>
/// Manages instance templates, aliases, bindings, and Enum8 wildcard rules
/// </summary>
public sealed class MappingStoreService : IDisposable
{
	readonly Subject<Unit> mappingsChanged = new();
	ImmutableDictionary<string, InstanceTemplate> templates = [];

	public Observable<Unit> MappingsChanged => mappingsChanged;

	public ImmutableArray<InstanceTemplate> TemplatesSnapshot
		=> [.. templates.Values];

	public ImmutableDictionary<string, string> InstanceAliasesSnapshot { get; private set; }
		= [];

	public ImmutableDictionary<string, string> InstanceTemplateBindingsSnapshot
	{ get; private set; } = [];

	public ImmutableDictionary<string, string> PropertyAliasesSnapshot { get; private set; }
		= [];

	public ImmutableArray<EnumMappingRule> EnumRulesSnapshot { get; private set; } = [];

	public void SetInstanceAlias(string instanceName, string? alias)
	{
		InstanceAliasesSnapshot = string.IsNullOrWhiteSpace(alias)
			? InstanceAliasesSnapshot.Remove(instanceName)
			: InstanceAliasesSnapshot.SetItem(instanceName, alias.Trim());
		mappingsChanged.OnNext(Unit.Default);
	}

	public void SetPropertyAlias(string instanceName, string propertyName, string? alias)
	{
		string key = $"{instanceName}.{propertyName}";
		string trimmed = alias?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmed)
			|| string.Equals(trimmed, propertyName, StringComparison.Ordinal))
		{
			if (!PropertyAliasesSnapshot.ContainsKey(key))
			{
				return;
			}

			PropertyAliasesSnapshot = PropertyAliasesSnapshot.Remove(key);
		}
		else
		{
			if (PropertyAliasesSnapshot.TryGetValue(key, out string? existing)
				&& string.Equals(existing, trimmed, StringComparison.Ordinal))
			{
				return;
			}

			PropertyAliasesSnapshot = PropertyAliasesSnapshot.SetItem(key, trimmed);
		}

		mappingsChanged.OnNext(Unit.Default);
	}

	public void UpsertTemplate(InstanceTemplate template)
	{
		templates = templates.SetItem(template.TemplateName, template);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void BindTemplateToInstance(string instanceName, string templateName)
	{
		InstanceTemplateBindingsSnapshot = InstanceTemplateBindingsSnapshot.SetItem(
			instanceName,
			templateName);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void ApplyTemplateToInstance(string instanceName, InstanceTemplate template)
	{
		templates = templates.SetItem(template.TemplateName, template);
		InstanceTemplateBindingsSnapshot = InstanceTemplateBindingsSnapshot.SetItem(
			instanceName,
			template.TemplateName);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void UnbindTemplate(string instanceName)
	{
		InstanceTemplateBindingsSnapshot = InstanceTemplateBindingsSnapshot.Remove(instanceName);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void ReplaceEnumRules(ImmutableArray<EnumMappingRule> rules)
	{
		EnumRulesSnapshot = rules;
		mappingsChanged.OnNext(Unit.Default);
	}

	public void ReplaceMappings(
		ImmutableArray<InstanceTemplate> nextTemplates,
		ImmutableDictionary<string, string> nextAliases,
		ImmutableDictionary<string, string> nextBindings,
		ImmutableArray<EnumMappingRule> nextEnumRules,
		ImmutableDictionary<string, string> nextPropertyAliases)
	{
		var builder = ImmutableDictionary.CreateBuilder<string, InstanceTemplate>();
		foreach (var template in nextTemplates)
		{
			builder[template.TemplateName] = template;
		}

		templates = builder.ToImmutable();
		InstanceAliasesSnapshot = nextAliases;
		InstanceTemplateBindingsSnapshot = nextBindings;
		EnumRulesSnapshot = nextEnumRules;
		PropertyAliasesSnapshot = nextPropertyAliases;
		mappingsChanged.OnNext(Unit.Default);
	}

	public InstanceTemplate? GetTemplateForInstance(string instanceName)
		=> InstanceTemplateBindingsSnapshot.TryGetValue(instanceName, out string? templateName)
			&& templates.TryGetValue(templateName, out var template)
			? template
			: null;

	public string GetInstanceDisplayName(string instanceName)
	{
		if (InstanceAliasesSnapshot.TryGetValue(instanceName, out string? alias)
			&& !string.IsNullOrWhiteSpace(alias))
		{
			return alias;
		}

		var template = GetTemplateForInstance(instanceName);
		return !string.IsNullOrWhiteSpace(template?.InstanceAlias)
			? template.InstanceAlias
			: instanceName;
	}

	public string GetPropertyAlias(string instanceName, string propertyName)
	{
		string key = $"{instanceName}.{propertyName}";
		if (PropertyAliasesSnapshot.TryGetValue(key, out string? alias)
			&& !string.IsNullOrWhiteSpace(alias))
		{
			return alias;
		}

		string? templateAlias = GetPropertyMapping(instanceName, propertyName)?.Alias;
		return !string.IsNullOrWhiteSpace(templateAlias) ? templateAlias : string.Empty;
	}

	public string GetPropertyDisplayName(string instanceName, string propertyName)
	{
		string alias = GetPropertyAlias(instanceName, propertyName);
		return !string.IsNullOrEmpty(alias) ? alias : propertyName;
	}

	public PropertyMapping? GetPropertyMapping(string instanceName, string propertyName)
	{
		var template = GetTemplateForInstance(instanceName);
		return template is not null
			&& template.Properties.TryGetValue(propertyName, out var mapping)
			? mapping
			: null;
	}

	/// <summary>
	/// Resolves Enum8 labels: instance template overrides first, then global wildcard rules
	/// </summary>
	public ImmutableDictionary<byte, string>? GetEnumLabels(
		string instanceName,
		string propertyName)
	{
		var localLabels = GetPropertyMapping(instanceName, propertyName)?.EnumLabels;
		if (localLabels is { Count: > 0 })
		{
			return localLabels;
		}

		string fullName = $"{instanceName}.{propertyName}";
		foreach (var rule in EnumRulesSnapshot)
		{
			foreach (string pattern in rule.Patterns)
			{
				if (!string.IsNullOrWhiteSpace(pattern)
					&& FileSystemName.MatchesSimpleExpression(
						pattern.Trim(),
						fullName,
						ignoreCase: true))
				{
					return rule.EnumLabels;
				}
			}
		}

		return null;
	}

	public void Dispose() => mappingsChanged.Dispose();
}

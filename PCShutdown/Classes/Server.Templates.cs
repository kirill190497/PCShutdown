using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace PCShutdown.Classes
{
    public partial class Server
    {
        private static readonly ConcurrentDictionary<string, string> TemplateCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly PropertyInfo[] ResponseProperties = typeof(Args).GetProperties();
        private static readonly Lazy<IReadOnlyDictionary<string, string>> TranslationReplacements =
            new(BuildTranslationReplacements);

        private static IReadOnlyDictionary<string, string> BuildTranslationReplacements()
        {
            Dictionary<string, string> replacements = new(StringComparer.Ordinal);
            Strings strings = ShutdownApp.Translation.Lang.Strings;
            foreach (PropertyInfo property in strings.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.PropertyType != typeof(string))
                    continue;
                replacements["strings." + property.Name] = property.GetValue(strings)?.ToString() ?? "";
            }
            return replacements;
        }

        private static string GetTemplate(string name)
        {
            return TemplateCache.GetOrAdd(name, templateName =>
            {
                string path = Path.Combine(ShutdownApp.Cfg.WorkPath, "UI", templateName + ".template");
                return File.ReadAllText(path);
            });
        }

        private static string RenderTemplate(Args args, string mode)
        {
            if (string.Equals(mode, "text", StringComparison.OrdinalIgnoreCase))
                return args.Text ?? "";

            string template = string.IsNullOrWhiteSpace(args.TemplateName)
                ? string.Empty
                : GetTemplate(args.TemplateName);
            string page = GetTemplate("base").Replace("{{body}}", template);

            Dictionary<string, string> replacements = new(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in TranslationReplacements.Value)
                replacements[pair.Key] = pair.Value;

            foreach (PropertyInfo property in ResponseProperties)
            {
                object value = property.GetValue(args);
                if (value == null)
                    continue;
                replacements[property.Name.ToLowerInvariant()] =
                    Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }

            return TemplateTokenRegex().Replace(page, match =>
                replacements.TryGetValue(match.Groups[1].Value, out string replacement)
                    ? replacement
                    : string.Empty);
        }

        [GeneratedRegex(@"\{\{([\w.]+)\}\}")]
        private static partial Regex TemplateTokenRegex();
    }
}

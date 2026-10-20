using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // Evaluated C++ project settings for project_settings, as Visual Studio's property pages
    // compute them: values inherited from property sheets and macros are already resolved.
    internal static class VisualStudioProjectSettings
    {
        internal const int MaximumListEntries = 200;
        internal const int MaximumValueCharacters = 1000;

        // Rule, property, whether the value is a ';' list. Rule names are Visual Studio's
        // property page schemas, shared by Visual Studio 2019 and later.
        private static readonly (string Group, string Rule, string Property, bool IsList)[] Settings =
        {
            ("general", "ConfigurationGeneral", "ConfigurationType", false),
            ("general", "ConfigurationGeneral", "PlatformToolset", false),
            ("general", "ConfigurationGeneral", "WindowsTargetPlatformVersion", false),
            ("general", "ConfigurationGeneral", "CharacterSet", false),
            ("general", "ConfigurationGeneral", "TargetName", false),
            ("general", "ConfigurationGeneral", "TargetExt", false),
            ("general", "ConfigurationGeneral", "OutDir", false),
            ("general", "ConfigurationGeneral", "IntDir", false),
            ("compiler", "CL", "AdditionalIncludeDirectories", true),
            ("compiler", "CL", "PreprocessorDefinitions", true),
            ("compiler", "CL", "LanguageStandard", false),
            ("compiler", "CL", "LanguageStandard_C", false),
            ("compiler", "CL", "ConformanceMode", false),
            ("compiler", "CL", "WarningLevel", false),
            ("compiler", "CL", "TreatWarningAsError", false),
            ("compiler", "CL", "DisableSpecificWarnings", true),
            ("compiler", "CL", "RuntimeLibrary", false),
            ("compiler", "CL", "ExceptionHandling", false),
            ("compiler", "CL", "PrecompiledHeader", false),
            ("compiler", "CL", "PrecompiledHeaderFile", false),
            ("compiler", "CL", "ForcedIncludeFiles", true),
            ("compiler", "CL", "AdditionalOptions", false),
            ("linker", "Link", "AdditionalDependencies", true),
            ("linker", "Link", "AdditionalLibraryDirectories", true),
            ("linker", "Link", "SubSystem", false),
            ("linker", "Link", "AdditionalOptions", false),
            ("librarian", "Lib", "AdditionalDependencies", true),
            ("librarian", "Lib", "AdditionalLibraryDirectories", true),
            ("directories", "ConfigurationDirectories", "IncludePath", true),
            ("directories", "ConfigurationDirectories", "ExternalIncludePath", true),
            ("directories", "ConfigurationDirectories", "LibraryPath", true)
        };

        // read(rule, property) returns the evaluated value, or null when the project has no such
        // property (for example the linker of a static library).
        internal static JObject Create(string projectUniqueName, string configuration, Func<string, string, string?> read)
        {
            var result = new JObject
            {
                ["projectUniqueName"] = projectUniqueName,
                ["configuration"] = configuration
            };
            var configurationType = read("ConfigurationGeneral", "ConfigurationType");
            foreach (var setting in Settings)
            {
                // A static library is not linked, and only a static library uses the librarian.
                var isLibrary = string.Equals(configurationType, "StaticLibrary", StringComparison.OrdinalIgnoreCase);
                if ((setting.Group == "linker" && isLibrary) || (setting.Group == "librarian" && !isLibrary))
                {
                    continue;
                }

                var value = read(setting.Rule, setting.Property);
                if (value == null)
                {
                    continue;
                }

                if (!(result[setting.Group] is JObject group))
                {
                    group = new JObject();
                    result[setting.Group] = group;
                }
                var name = char.ToLowerInvariant(setting.Property[0]) + setting.Property.Substring(1);
                if (setting.IsList)
                {
                    var entries = SplitList(value);
                    group[name] = new JArray(entries.Take(MaximumListEntries));
                    if (entries.Count > MaximumListEntries)
                    {
                        group[name + "Truncated"] = true;
                    }
                }
                else
                {
                    group[name] = Bound(value.Trim());
                }
            }
            return result;
        }

        internal static List<string> SplitList(string value)
        {
            return value.Split(';')
                .Select(entry => Bound(entry.Trim()))
                .Where(entry => entry.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string Bound(string value)
        {
            return value.Length > MaximumValueCharacters ? value.Substring(0, MaximumValueCharacters) + "..." : value;
        }
    }
}

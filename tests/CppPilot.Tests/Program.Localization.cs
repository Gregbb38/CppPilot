using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Documents;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // Every text the code asks the localizer for, or shows as an operation state, must exist in
        // every supported language; otherwise it silently stays in English.
        private static void EveryLocalizedTextHasAllTranslations()
        {
            var literal = "\"(?:[^\"\\\\]|\\\\.)*\"";
            var calls = new Regex(@"CppPilotLocalizer\.(?:Text|Format)\(\s*((?:" + literal + @"\s*\+?\s*)+)[,)]");
            var states = new Regex(@"Show(?:Review)?State\(\s*(" + literal + @")\s*,\s*(" + literal + ")");
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in Directory.GetFiles(Path.Combine(FindRepositoryRoot(), "src", "CppPilot"), "*.cs"))
            {
                if (Path.GetFileName(path) == "CppPilotLocalizer.cs")
                {
                    continue;
                }

                var source = File.ReadAllText(path);
                var arguments = calls.Matches(source).Cast<Match>().Select(match => match.Groups[1].Value)
                    .Concat(states.Matches(source).Cast<Match>()
                        .SelectMany(match => new[] { match.Groups[1].Value, match.Groups[2].Value }));
                foreach (var argument in arguments)
                {
                    var text = string.Concat(Regex.Matches(argument, literal).Cast<Match>()
                        .Select(part => Regex.Unescape(part.Value.Substring(1, part.Value.Length - 2))));
                    if (text.Length > 0 && !texts.ContainsKey(text))
                    {
                        texts[text] = Path.GetFileName(path);
                    }
                }
            }

            Assert(texts.Count > 200, "The localized text scan no longer finds the interface texts.");
            var missing = texts
                .SelectMany(text => CppPilotLocalizer.Translations
                    .Where(language => !language.Value.ContainsKey(text.Key))
                    .Select(language => language.Key + " " + text.Value + ": " + text.Key))
                .ToArray();
            Assert(missing.Length == 0, "Untranslated interface texts:" + Environment.NewLine
                + string.Join(Environment.NewLine, missing.Take(40)));
        }

        private static void VisualStudioLanguageSelectsSupportedTranslation()
        {
            try
            {
                AssertEqual("fr", CppPilotLocalizer.ResolveLanguage(1036),
                    "French Visual Studio did not select French.");
                AssertEqual("de", CppPilotLocalizer.ResolveLanguage(1031),
                    "German Visual Studio did not select German.");
                AssertEqual("it", CppPilotLocalizer.ResolveLanguage(1040),
                    "Italian Visual Studio did not select Italian.");
                AssertEqual("es", CppPilotLocalizer.ResolveLanguage(3082),
                    "Spanish Visual Studio did not select Spanish.");

                CppPilotLocalizer.Configure(1036);
                AssertEqual("Tout corriger", CppPilotLocalizer.Text("Fix all errors"),
                    "The French build-fix action was not translated.");
                CppPilotLocalizer.Configure(1031);
                AssertEqual("Alle Fehler beheben", CppPilotLocalizer.Text("Fix all errors"),
                    "The German build-fix action was not translated.");
                CppPilotLocalizer.Configure(1040);
                AssertEqual("Correggi tutti gli errori", CppPilotLocalizer.Text("Fix all errors"),
                    "The Italian build-fix action was not translated.");
                CppPilotLocalizer.Configure(3082);
                AssertEqual("Corregir todos los errores", CppPilotLocalizer.Text("Fix all errors"),
                    "The Spanish build-fix action was not translated.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void UnsupportedVisualStudioLanguageFallsBackToEnglish()
        {
            try
            {
                AssertEqual("en", CppPilotLocalizer.ResolveLanguage(1041),
                    "An unsupported Visual Studio language did not fall back to English.");
                AssertEqual("en", CppPilotLocalizer.ResolveLanguage(-1),
                    "An invalid Visual Studio locale did not fall back to English.");
                CppPilotLocalizer.Configure(1041);
                AssertEqual("Fix all errors", CppPilotLocalizer.Text("Fix all errors"),
                    "English was not retained for an unsupported Visual Studio language.");
                AssertEqual("Runtime text", CppPilotLocalizer.Text("Runtime text"),
                    "An untranslated runtime string was not retained.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void LocalizedToolWindowUsesConfiguredLanguage()
        {
            try
            {
                CppPilotLocalizer.Configure(1036);
                RunOnStaThread(() =>
                {
                    var control = new CppPilotToolWindowControl();
                    AssertEqual("Tout corriger", control.FixAllErrorsButton.Content?.ToString()
                        ?? string.Empty, "The generated error action did not use French.");
                    AssertEqual("Vérifier le dernier build",
                        control.HomeCheckBuildButton.Content?.ToString() ?? string.Empty,
                        "The static Home interface did not use French.");
                });
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void UiLanguageOverrideIsPersisted()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(preferencesPath);
                AssertEqual(string.Empty, store.GetUiLanguage(),
                    "The default interface language was not automatic.");
                store.SetUiLanguage("DE");
                AssertEqual("de", new CppPilotPreferencesStore(preferencesPath).GetUiLanguage(),
                    "The manual interface language was not persisted.");
                CppPilotLocalizer.Configure(1041, store.GetUiLanguage());
                AssertEqual("de", CppPilotLocalizer.Language,
                    "The manual language did not override Visual Studio's locale.");
                store.SetUiLanguage(string.Empty);
                AssertEqual(string.Empty, store.GetUiLanguage(),
                    "Automatic language selection could not be restored.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
                Directory.Delete(directory, true);
            }
        }

        private static void SettingsDialogOffersEveryUiLanguage()
        {
            try
            {
                CppPilotLocalizer.Configure(1036);
                RunOnStaThread(() =>
                {
                    var dialog = new AgentCliSettingsView(
                        "Signed in",
                        string.Empty,
                        Array.Empty<string>(),
                        "es");
                    var options = dialog.LanguageComboBox.Items
                        .Cast<AgentCliSettingsView.UiLanguageOption>()
                        .ToArray();
                    Assert(options.Select(option => option.Code).SequenceEqual(
                            new[] { string.Empty, "en", "fr", "de", "it", "es" }),
                        "Codex Settings does not offer Automatic and all five UI languages.");
                    AssertEqual("es", dialog.LanguageComboBox.SelectedValue?.ToString()
                            ?? string.Empty,
                        "The saved interface language was not selected when settings reopened.");
                    AssertEqual("Automatique (Visual Studio)", options[0].DisplayName,
                        "The Automatic language choice was not localized.");
                });
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void Release15TranslationsCoverEverySupportedLanguage()
        {
            var expected = new[]
            {
                (Lcid: 1036, Code: "fr", Save: "Enregistrer les paramètres"),
                (Lcid: 1031, Code: "de", Save: "Einstellungen speichern"),
                (Lcid: 1040, Code: "it", Save: "Salva impostazioni"),
                (Lcid: 3082, Code: "es", Save: "Guardar configuración")
            };
            try
            {
                foreach (var language in expected)
                {
                    CppPilotLocalizer.Configure(language.Lcid);
                    AssertEqual(language.Code, CppPilotLocalizer.Language,
                        "A supported Visual Studio language was not selected.");
                    AssertEqual(language.Save, CppPilotLocalizer.Text("Save settings"),
                        "A release 1.5 settings action was not translated.");
                    Assert(
                        CppPilotLocalizer.Text("Interface language") != "Interface language"
                        && CppPilotLocalizer.Text("Automatic (Visual Studio)")
                            != "Automatic (Visual Studio)"
                        && CppPilotLocalizer.Text("Review Current Changes")
                            != "Review Current Changes"
                        && CppPilotLocalizer.Text("Allow until this request ends")
                            != "Allow until this request ends"
                        && CppPilotLocalizer.Text("Always allowed for this project")
                            != "Always allowed for this project"
                        && CppPilotLocalizer.Text("Always allow {0} when working in this repository")
                            != "Always allow {0} when working in this repository"
                        && CppPilotLocalizer.Text("Always allow {0} when working in this folder")
                            != "Always allow {0} when working in this folder"
                        && CppPilotLocalizer.Text("Remember this exact request in this working folder")
                            != "Remember this exact request in this working folder"
                        && CppPilotLocalizer.Text("this exact request")
                            != "this exact request"
                        && CppPilotLocalizer.Text("Persistent permissions")
                            != "Persistent permissions"
                        && CppPilotLocalizer.Text("Claude default") != "Claude default"
                        && CppPilotLocalizer.Text("Usage is managed by Claude CLI.")
                            != "Usage is managed by Claude CLI."
                        && CppPilotLocalizer.Text("View details") != "View details"
                        && CppPilotLocalizer.Text("Exact request") != "Exact request",
                        "The release 1.5 translation surface is incomplete for "
                            + language.Code
                            + ".");
                    AssertEqual(
                        "Untranslated future text",
                        CppPilotLocalizer.Text("Untranslated future text"),
                        "Missing translations no longer fall back safely to English.");
                }
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void LocalizerPreservesDynamicTextRuns()
        {
            try
            {
                CppPilotLocalizer.Configure(1036);
                RunOnStaThread(() =>
                {
                    var text = new System.Windows.Controls.TextBlock();
                    var code = new Run("C2065");
                    var location = new Run(" - file.cpp(4,2)");
                    text.Inlines.Add(code);
                    text.Inlines.Add(location);

                    CppPilotLocalizer.Apply(text);

                    AssertEqual("2", text.Inlines.Count.ToString(),
                        "Localization replaced dynamic diagnostic Runs.");
                    Assert(ReferenceEquals(code, text.Inlines.FirstInline)
                            && ReferenceEquals(location, text.Inlines.LastInline),
                        "Localization detached dynamic diagnostic content.");
                });
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void EveryLanguageTranslatesTheSameTexts()
        {
            var english = CppPilotLocalizer.Translations
                .SelectMany(language => language.Value.Keys)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            foreach (var language in CppPilotLocalizer.Translations)
            {
                var missing = english.Where(key => !language.Value.ContainsKey(key)).ToArray();
                Assert(missing.Length == 0,
                    "The " + language.Key + " translation is missing: "
                        + string.Join(" | ", missing.Take(5)));
                var untranslated = language.Value
                    .Where(pair => string.IsNullOrWhiteSpace(pair.Value))
                    .Select(pair => pair.Key)
                    .ToArray();
                Assert(untranslated.Length == 0,
                    "The " + language.Key + " translation is empty for: "
                        + string.Join(" | ", untranslated.Take(5)));
            }
        }

        private static void InterfaceTextsHaveTranslations()
        {
            // Any literal shown by XAML or passed to the localizer must exist in the dictionaries;
            // otherwise it silently stays in English in every other language.
            var directory = Path.Combine(FindRepositoryRoot(), "src", "CppPilot");
            var french = CppPilotLocalizer.Translations["fr"];
            var neverTranslated = new HashSet<string>(StringComparer.Ordinal) { "CppPilot", "C++" };
            var missing = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var path in Directory.GetFiles(directory, "*.xaml"))
            {
                var document = XDocument.Load(path);
                foreach (var attribute in document.Descendants().Attributes())
                {
                    var name = attribute.Name.LocalName;
                    var value = attribute.Value;
                    if ((name == "Text" || name == "Content" || name == "ToolTip"
                            || name == "Title" || name == "Header")
                        && !value.StartsWith("{", StringComparison.Ordinal)
                        && value.Any(char.IsLetter)
                        && !value.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        && !neverTranslated.Contains(value)
                        && !french.ContainsKey(value))
                    {
                        missing.Add(Path.GetFileName(path) + ": " + value);
                    }
                }
            }

            var literal = new Regex(
                @"CppPilotLocalizer\.(?:Text|Format)\(\s*((?:""(?:[^""\\]|\\.)*""\s*\+?\s*)+)");
            var part = new Regex(@"""((?:[^""\\]|\\.)*)""");
            foreach (var path in Directory.GetFiles(directory, "*.cs"))
            {
                if (Path.GetFileName(path) == "CppPilotLocalizer.cs")
                {
                    continue;
                }

                foreach (Match match in literal.Matches(File.ReadAllText(path)))
                {
                    var text = Regex.Unescape(string.Concat(part.Matches(match.Groups[1].Value)
                        .Cast<Match>()
                        .Select(piece => piece.Groups[1].Value)));
                    if (!french.ContainsKey(text))
                    {
                        missing.Add(Path.GetFileName(path) + ": " + text);
                    }
                }
            }

            Assert(missing.Count == 0,
                missing.Count + " interface texts have no translation: "
                    + string.Join(" | ", missing.Take(5)));
        }
    }
}

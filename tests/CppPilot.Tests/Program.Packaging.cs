using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void CommandPartialsAreCompiledByBothPackages()
        {
            var root = FindRepositoryRoot();
            var directory = Path.Combine(root, "src", "CppPilot");
            var separator = Path.DirectorySeparatorChar;
            var partials = Directory
                .GetFiles(directory, "CppPilotCommands*.cs", SearchOption.AllDirectories)
                .Where(path => path.IndexOf(separator + "bin" + separator, StringComparison.OrdinalIgnoreCase) < 0
                    && path.IndexOf(separator + "obj" + separator, StringComparison.OrdinalIgnoreCase) < 0)
                .ToArray();
            Assert(partials.Length > 1, "The command partial files were not found.");
            foreach (var path in partials)
            {
                // The VS2019 project only compiles top-level files from the shared folder.
                AssertEqual(directory, Path.GetDirectoryName(path) ?? string.Empty,
                    "A command partial file is outside the folder compiled by the VS2019 package.");
                var text = File.ReadAllText(path);
                Assert(text.Contains("namespace CppPilot"),
                    Path.GetFileName(path) + " is outside the CppPilot namespace.");
                var declaration = "internal sealed partial class CppPilotCommands";
                var first = text.IndexOf(declaration, StringComparison.Ordinal);
                Assert(first >= 0 && text.IndexOf(declaration, first + 1, StringComparison.Ordinal) < 0,
                    Path.GetFileName(path) + " must declare the command class exactly once.");
            }

            var vs2019Project = File.ReadAllText(Path.Combine(
                root, "src", "CppPilot.VS2019", "CppPilot.VS2019.csproj"));
            Assert(vs2019Project.Contains(@"<Compile Include=""..\CppPilot\*.cs"""),
                "The VS2019 package no longer compiles every shared source file.");
        }

        private static void VsixUpdateContractIsStable()
        {
            var root = FindRepositoryRoot();
            AssertPackageContract(
                Path.Combine(root, "src", "CppPilot", "CppPilot.csproj"),
                Path.Combine(root, "src", "CppPilot", "source.extension.vsixmanifest"),
                "CppPilot.e2b3ac36-7184-4e7d-be91-ba4c9984df91");
            AssertPackageContract(
                Path.Combine(root, "src", "CppPilot.VS2019", "CppPilot.VS2019.csproj"),
                Path.Combine(root, "src", "CppPilot.VS2019", "source.extension.vsixmanifest"),
                "CppPilot.VS2019.e2b3ac36-7184-4e7d-be91-ba4c9984df91");
        }

        // Without the MEF asset, Visual Studio never loads the light bulb provider and the editor
        // silently stops offering Fix with CppPilot.
        private static void BothPackagesDeclareTheEditorLightBulb()
        {
            var root = FindRepositoryRoot();
            foreach (var package in new[] { "CppPilot", "CppPilot.VS2019" })
            {
                var manifest = XDocument.Load(Path.Combine(root, "src", package, "source.extension.vsixmanifest"));
                var assets = manifest.Descendants().Where(element => element.Name.LocalName == "Asset").ToArray();
                Assert(assets.Any(asset => asset.Attribute("Type")?.Value == "Microsoft.VisualStudio.MefComponent"
                        && asset.Attribute("Path")?.Value == "|%CurrentProject%|"),
                    package + " does not declare its MEF component: the editor light bulb would not load.");
                Assert(assets.Any(asset => asset.Attribute("Type")?.Value == "Microsoft.VisualStudio.VsPackage"),
                    package + " lost its VS package asset.");
                var project = XDocument.Load(Path.Combine(root, "src", package, package + ".csproj"));
                Assert(project.Descendants("Reference").Any(reference =>
                        reference.Attribute("Include")?.Value == "System.ComponentModel.Composition"),
                    package + " does not reference System.ComponentModel.Composition for the light bulb exports.");
            }

            var provider = File.ReadAllText(Path.Combine(root, "src", "CppPilot", "CppPilotSuggestedActions.cs"));
            Assert(provider.Contains("[Export(typeof(ISuggestedActionsSourceProvider))]")
                    && provider.Contains("[ContentType(\"C/C++\")]"),
                "The light bulb provider is no longer exported for C and C++ editors.");
        }

        private static void AssertPackageContract(
            string projectPath,
            string manifestPath,
            string expectedIdentity)
        {
            var project = XDocument.Load(projectPath);
            var projectVersion = project.Descendants("Version").Single().Value;
            var manifest = XDocument.Load(manifestPath);
            var identity = manifest.Descendants()
                .Single(element => element.Name.LocalName == "Identity");
            AssertEqual(expectedIdentity, identity.Attribute("Id")?.Value ?? string.Empty,
                "The stable VSIX identity changed and would break Marketplace updates.");
            AssertEqual(projectVersion, identity.Attribute("Version")?.Value ?? string.Empty,
                "The project and VSIX manifest versions are not synchronized.");
            AssertEqual("1.13.6", projectVersion,
                "The update-contract test does not match the stable release.");
        }

        private static void ReleaseWorkflowValidatesBothVisualStudioFamilies()
        {
            var root = FindRepositoryRoot();
            var workflow = File.ReadAllText(Path.Combine(
                root,
                ".github",
                "workflows",
                "release.yml"));
            Assert(
                workflow.Contains("Build Visual Studio 2022+ VSIX")
                && workflow.Contains("Build Visual Studio 2019 VSIX")
                && workflow.Contains("Run regression tests")
                && workflow.Contains("Test-VsixPackages.ps1")
                && workflow.Contains("CppPilot-vsix-vs2022-plus")
                && workflow.Contains("CppPilot-vsix-vs2019"),
                "The release workflow does not validate and publish both Visual Studio families.");
        }

        private static void VisualStudioInstallationTargetsRemainCompatible()
        {
            var root = FindRepositoryRoot();
            AssertInstallationTargets(
                Path.Combine(root, "src", "CppPilot", "source.extension.vsixmanifest"),
                "[17.0,19.0)",
                requiresAmd64: true);
            AssertInstallationTargets(
                Path.Combine(
                    root,
                    "src",
                    "CppPilot.VS2019",
                    "source.extension.vsixmanifest"),
                "[16.0,17.0)",
                requiresAmd64: false);
        }

        private static void AssertInstallationTargets(
            string manifestPath,
            string expectedVersionRange,
            bool requiresAmd64)
        {
            var targets = XDocument.Load(manifestPath)
                .Descendants()
                .Where(element => element.Name.LocalName == "InstallationTarget")
                .ToArray();
            AssertEqual("3", targets.Length.ToString(),
                "The Community, Professional, and Enterprise targets are not all present.");
            foreach (var target in targets)
            {
                AssertEqual(
                    expectedVersionRange,
                    target.Attribute("Version")?.Value ?? string.Empty,
                    "A Visual Studio installation range changed unexpectedly.");
                var architecture = target.Elements()
                    .FirstOrDefault(element => element.Name.LocalName == "ProductArchitecture")
                    ?.Value;
                AssertEqual(
                    requiresAmd64 ? "amd64" : string.Empty,
                    architecture ?? string.Empty,
                    "The VSIX architecture contract changed unexpectedly.");
            }
        }
    }
}

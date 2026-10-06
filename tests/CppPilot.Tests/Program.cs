using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length >= 2 && string.Equals(args[0], "--fake-cli", StringComparison.Ordinal))
            {
                return FakeAgentCli.Run(args[1]);
            }

            if (args.Length == 2 && string.Equals(
                    args[0], "--detect-branch", StringComparison.Ordinal))
            {
                try
                {
#pragma warning disable VSTHRD002 // This standalone console entry point has no UI synchronization context.
                    var context = new GitCli().DetectBranchContextAsync(
                        args[1], CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
                    Console.WriteLine("Current: " + context.CurrentBranch);
                    Console.WriteLine("Parent: " + context.BaseBranch);
                    return 0;
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine(exception.Message);
                    return 1;
                }
            }

            string[]? filters = null;
            var listOnly = args.Length == 1
                && string.Equals(args[0], "--list", StringComparison.Ordinal);
            if (args.Length == 2 && string.Equals(args[0], "--only", StringComparison.Ordinal))
            {
                filters = args[1]
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(filter => filter.Trim())
                    .Where(filter => filter.Length > 0)
                    .ToArray();
            }

            if (args.Length != 0 && !listOnly && (filters == null || filters.Length == 0))
            {
                Console.Error.WriteLine(
                    "Usage: CppPilot.Tests.exe [--list | --only <name>[,<name>...] "
                        + "| --detect-branch <repository-path>]");
                Console.Error.WriteLine(
                    "--only runs the tests whose name contains any of the given texts, ignoring case.");
                return 2;
            }

            var tests = AllTests();

            if (listOnly)
            {
                foreach (var test in tests)
                {
                    Console.WriteLine(test.Method.Name);
                }

                return 0;
            }

            var selected = filters == null
                ? tests
                : tests.Where(test => filters.Any(filter =>
                        test.Method.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0))
                    .ToArray();
            if (selected.Length == 0)
            {
                // Never report success for a filter that ran nothing.
                Console.Error.WriteLine(
                    "No CppPilot regression test matches: " + string.Join(", ", filters));
                return 2;
            }

            var failures = 0;
            foreach (var test in selected)
            {
                try
                {
                    test();
                    Console.WriteLine("PASS " + test.Method.Name);
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + exception);
                }
            }

            Console.WriteLine(
                (selected.Length - failures) + "/" + selected.Length
                    + " CppPilot regression tests passed"
                    + (filters == null ? "." : " (selected from " + tests.Length + ")."));
            return failures == 0 ? 0 : 1;
        }

        private static Action[] AllTests()
        {
            return new Action[]
            {
                MalformedJsonIsIgnored,
                UnknownEventIsIgnored,
                CompletedAgentMessageProducesOutput,
                ErrorEventProducesErrorText,
                ThreadStartedEventCapturesSession,
                EmptyThreadIdIsIgnored,
                InvalidWindowsPathCharactersDoNotThrow,
                CommandEventWithShellCharactersDoesNotThrow,
                RepeatedCodexCommandsRemainVisible,
                ChatHistoryRecoversFromBackup,
                ChatHistoryIsBounded,
                CppSourcePathRecognitionIsConservative,
                ChatHistoryCanBeCleared,
                AttachedTextFileIsAddedToThePrompt,
                BinaryChatFileIsRejected,
                ChatFileTotalSizeIsBounded,
                AttachedFilePathsSurviveHistoryRoundTrip,
                TranscriptWindowKeepsNewestMessagesInOrder,
                TranscriptWindowHonorsCharacterBudget,
                TranscriptWindowAlwaysKeepsTheNewestMessage,
                ReopeningLongChatDoesNotReuseDetachedSections,
                ChatActivityPrecedesTheFinalResponse,
                ActivityTrimmingPreservesChatMessages,
                PersistenceWorkRunsOffTheCallingThread,
                PersistenceWorkIsSerialized,
                CompleteCodexBundleIsPreferred,
                KnownCodexWindowsInstallationsAreDetected,
                CompatibleCodexHelpIsAccepted,
                CodexCompatibilityAcceptsCapabilityEquivalentVersions,
                ShortImageOptionIsAccepted,
                MissingCodexCapabilityIsReported,
                ResumedChatImagesAreRequired,
                EveryMissingCapabilityIsReportedOnce,
                NavigableMsvcWarningIsParsed,
                LatestBuildSectionIsPreferred,
                NonNavigableBuildErrorsRemainFixable,
                VisualStudioErrorListDiagnosticIsNormalized,
                VisualStudioErrorListMatchingIsScoped,
                ErrorListNormalizationClampsAndBoundsInput,
                ErrorListContextPreservesVisualStudioScope,
                MsBuildDiagnosticCanBeOfferedForDirectFix,
                ErrorListCommandRemainsIntegrated,
                ErrorChoicesAreDeduplicatedAndPrioritized,
                ErrorVerificationStatesAreTracked,
                FixAllBatchSkipsCompletedDiagnostics,
                VerificationKeepsProjectsIsolated,
                ErrorFixPickerShowsEveryDiagnostic,
                VisualStudioLanguageSelectsSupportedTranslation,
                UnsupportedVisualStudioLanguageFallsBackToEnglish,
                LocalizedToolWindowUsesConfiguredLanguage,
                UiLanguageOverrideIsPersisted,
                SettingsDialogOffersEveryUiLanguage,
                Release15TranslationsCoverEverySupportedLanguage,
                CrashSettingsAreTranslatedInEverySupportedLanguage,
                CrashNotificationPreferenceCanBeDisabled,
                CrashNotificationTriggerMatrixIsConservative,
                CrashNotificationActionsWorkInEveryLanguage,
                DebuggerValuesAreNormalizedAndBounded,
                DebuggerSnapshotLimitsRemainBounded,
                CrashAnalysisPromptRemainsReadOnly,
                CrashFixPromptRemainsScoped,
                CorruptCrashPreferenceDefaultsToEnabled,
                PreferenceUpdatesPreserveOtherReleaseSettings,
                LocalizerPreservesDynamicTextRuns,
                TelemetryConsentIsExplicitAndResettable,
                CodexModelPreferenceIsValidatedAndPersisted,
                AgentProviderPreferencesRemainIndependent,
                AgentProviderFallsBackToTheOnlyAvailableCli,
                ExplicitAgentProviderSelectionIsSticky,
                OperationMetadataUsesSelectedAgentDefaultModel,
                CompatibleClaudeHelpIsAccepted,
                ClaudeCompatibilityAcceptsCapabilityEquivalentVersions,
                MissingClaudeCapabilitiesAreReported,
                CodexCommandProfilesCoverEveryRequestMode,
                ClaudeCommandProfilesCoverEveryRequestMode,
                ClaudeArgumentsEnforceReadOnlyAnalysis,
                ClaudeArgumentsEnableEditsAndResume,
                ClaudeChatArgumentsExposeAttachmentDirectories,
                ClaudePermissionRequestsUseHostControl,
                ClaudePermissionScopeIsExact,
                ShellToolPermissionScopesAreGeneric,
                ReadOnlyGitPermissionsAreGroupedSafely,
                ProjectFilePermissionsAreGroupedSafely,
                AgentPermissionChoicesAreStable,
                PersistentAgentPermissionsAreExactAndProjectScoped,
                ExecutablePermissionScopesIgnoreArguments,
                AgentPermissionDetailsActionDoesNotGrantAccess,
                AgentPermissionDetailsRemainCompleteAndInMemory,
                AgentPermissionHistoryIsMemoryBounded,
                AgentPermissionQueueSerializesAndRecoversFromCancellation,
                CodexAppServerPermissionDecisionsMatchProtocol,
                CodexAppServerApprovalRequestsAreHandledEndToEnd,
                CodexAppServerAgentDeltasAreCollected,
                CodexAppServerCommandsShowTheirArguments,
                CodexAppServerResponseIsBounded,
                CodexAppServerAdvertisesCurrentVersion,
                CodexAppServerFilePathsAreCorrelated,
                ClaudeDetectionCacheCanBeInvalidated,
                ClaudeNativeWindowsInstallIsDetected,
                ClaudeCommandFilesUseTheWindowsCommandProcessor,
                ClaudeCommandFileExecutesAndResumesAJsonSession,
                ClaudeHostPermissionRoundTripExecutes,
                ClaudePermissionHandlerFailureTerminatesPromptly,
                MalformedClaudePermissionProtocolIsActionable,
                ClaudeAuthenticationErrorsAreActionable,
                ClaudeJsonEventsProduceResponseAndSession,
                ClaudeToolEventsReportProgress,
                MalformedClaudeEventsAreIgnored,
                ClaudeOutputIsBounded,
                ClaudeErrorOutputIsBounded,
                ChatHistoryPreservesClaudeProvider,
                CodexModelOverrideIsAppliedToEveryExecShape,
                CodexModelCatalogIsParsedSafely,
                CodexModelCatalogDeduplicatesVisibleModels,
                CodexSettingsExposeModelSelection,
                SettingsExposeCodexAndClaudeProviders,
                SettingsDialogRemainsModeless,
                CodexSettingsKeepsCustomModelAvailable,
                HomeIsShownOncePerVersion,
                RestoredToolWindowStartsOnHome,
                RestoredToolWindowIsHydratedOnStartup,
                HomeCodexSettingsActionRemainsVisible,
                SharedVisualStylesRemainPackaged,
                SecondaryButtonStatesRemainVisuallyDistinct,
                PersistentHomeNavigationRemainsAvailable,
                ChatNavigationRemainsVisibleWhileScrolling,
                ResponsiveActionLayoutRemainsCompact,
                PageScrollingUsesOneVerticalViewport,
                ChatAutoScrollRespectsReaderPosition,
                ChatFileDropCoversEntireChat,
                ChatFileDropAttachesTextAndImages,
                ChatFileDropIgnoresUnsupportedPayloads,
                ClearingChatAttachmentsPreservesReaderPosition,
                HomeChatDoesNotRequireGit,
                HomeActionsFollowContextAndOperationState,
                GitChangesWindowReviewUsesExistingWorkflow,
                GitChangesButtonInjectionIsIdempotent,
                GitChangesButtonSkipsUnsupportedLayouts,
                CommitMessageContextMatchesStaging,
                GitChangesInitialDiscoveryIsTimeSliced,
                ReviewOutputFollowsUiLanguage,
                LocalizedUncommittedReviewKeepsNativeScope,
                ReleaseWorkflowValidatesBothVisualStudioFamilies,
                CodexUsageWindowsAreParsedAndFormatted,
                CodexUsageGracefullyRejectsUnsupportedResponses,
                CodexUsageFollowsInterfaceLanguage,
                EveryLanguageTranslatesTheSameTexts,
                InterfaceTextsHaveTranslations,
                TelemetryConnectionStringIsValidated,
                TelemetryClassificationIsCoarse,
                EveryOperationHasStableTelemetryCategory,
                CommandPartialsAreCompiledByBothPackages,
                VisualStudioTelemetryIsCoarse,
                TelemetryPayloadContainsOnlyProvidedProperties,
                TelemetryBuildContractIsConsistent,
                LegacyChatHistorySurvivesUpgrade,
                NullLegacyMessageFieldsAreNormalized,
                LegacyPreferencesSurviveUpgrade,
                CorruptPreferencesRecoverSafely,
                VsixUpdateContractIsStable,
                VisualStudioInstallationTargetsRemainCompatible,
                CodexActionChangesPreservePreExistingOwnership,
                CodexChangeActionsAreDescribedAccurately,
                GitSnapshotsRecognizeUnstagedAndNewFiles,
                BranchReviewPrefersTrackedDefaultAfterSiblingMerge,
                ParentDetectionUsesTrackedRemoteWithoutNameHints,
                ParentDetectionRejectsMissingParentAndDetachedHead,
                ParentDetectionRejectsRenamedDefaultAtSameCommit,
                ParentDetectionUsesTrackedRemoteAtExactFork,
                TaggedForkOutranksMergedTopicRegardlessOfNames,
                CodexReviewPatchExcludesPreExistingChanges,
                CodexCreatedFileUndoIsGuarded,
                EveryTestMethodIsRegistered,
                AgentCliRequestsMatchRecordedContract,
                AgentCliOperationsKeepTheirAccessLevel,
                AgentCliChatStaysWithItsProvider,
                AgentCliSignsInToCodexOnlyWhenNeeded,
                AgentCliRejectsIncompatibleCodexBeforeSending
            };
        }

        private static void EveryTestMethodIsRegistered()
        {
            // Tests live in several partial files; one that is not listed above never runs.
            var registered = AllTests().Select(test => test.Method.Name).ToArray();
            var duplicates = registered
                .GroupBy(name => name, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToArray();
            Assert(duplicates.Length == 0,
                "Tests are registered more than once: " + string.Join(", ", duplicates));
            var declared = typeof(Program)
                .GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => method.ReturnType == typeof(void)
                    && method.GetParameters().Length == 0
                    && !method.IsSpecialName
                    && !method.Name.Contains("<"))
                .Select(method => method.Name);
            var unregistered = declared
                .Except(registered, StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert(unregistered.Length == 0,
                "Test methods are not registered in AllTests: " + string.Join(", ", unregistered));
        }

        private static void RunOnStaThread(Action action)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception is TargetInvocationException target
                        && target.InnerException != null
                            ? target.InnerException
                            : exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(TimeSpan.FromSeconds(10)))
            {
                throw new InvalidOperationException(
                    "The WPF chat rendering test did not complete.");
            }

            if (failure != null)
            {
                throw new InvalidOperationException(
                    "The WPF chat rendering test failed.",
                    failure);
            }
        }

        private static string ReadCommandSource(string root)
        {
            var directory = Path.Combine(root, "src", "CppPilot");
            return string.Concat(Directory
                .GetFiles(directory, "CppPilotCommands*.cs")
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(File.ReadAllText));
        }

        private static string FindRepositoryRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "CppPilot.sln")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new InvalidOperationException("The CppPilot repository root was not found.");
        }

        private static string CreateTestDirectory()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void DeleteTestDirectory(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(
                directory,
                "*",
                SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(directory, recursive: true);
        }

        private static ParserResult Process(
            string json,
            Action<string>? threadStarted = null)
        {
            var output = new StringBuilder();
            var errors = new StringBuilder();
            var progress = new List<string>();
            CodexCli.ProcessJsonEvent(
                json,
                output,
                errors,
                new ImmediateProgress<string>(progress.Add),
                threadStarted ?? (_ => { }),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal));
            return new ParserResult(output.ToString(), errors.ToString(), progress);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void AssertEqual(string expected, string actual, string message)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    message + " Expected '" + expected + "', got '" + actual + "'.");
            }
        }

        private sealed class ImmediateProgress<T> : IProgress<T>
        {
            private readonly Action<T> callback;

            public ImmediateProgress(Action<T> callback)
            {
                this.callback = callback;
            }

            public void Report(T value)
            {
                callback(value);
            }
        }

        private sealed class ParserResult
        {
            public ParserResult(string output, string errors, List<string> progress)
            {
                Output = output;
                Errors = errors;
                Progress = progress;
            }

            public string Output { get; }
            public string Errors { get; }
            public List<string> Progress { get; }
        }
    }
}

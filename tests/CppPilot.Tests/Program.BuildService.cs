using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private sealed class FakeBuildBackend : IVisualStudioBuildBackend
        {
            internal readonly VisualStudioBuildStatus Status = new VisualStudioBuildStatus
            {
                SolutionOpen = true, SolutionPath = "C:\\work\\first.sln",
                ConfigurationName = "Debug", PlatformName = "x64"
            };
            internal readonly HashSet<string> Projects = new HashSet<string>(StringComparer.Ordinal)
                { "src\\Library.vcxproj", "src\\Other.vcxproj" };
            internal readonly List<VisualStudioBuildTarget> Started = new List<VisualStudioBuildTarget>();
            internal Action? OnSubscribe;
            internal Action? OnStart;
            internal Func<string>? OutputReader;
            internal int CancelCount, ReadCount, DispatchCount;
            private event Action? completed;
            internal int SubscriptionCount => completed?.GetInvocationList().Length ?? 0;

            public Task RunOnMainThreadAsync(Func<Task> action, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                DispatchCount++;
                return action();
            }
            public VisualStudioBuildStatus GetStatus() => Status;
            public bool ProjectExists(string uniqueName) => Projects.Contains(uniqueName);
            public IDisposable SubscribeCompleted(Action action)
            {
                completed += action;
                OnSubscribe?.Invoke();
                return new FakeBuildSubscription(() => completed -= action);
            }
            public void StartBuild(VisualStudioBuildTarget target)
            {
                Started.Add(target);
                Status.IsRunning = true;
                OnStart?.Invoke();
            }
            public void CancelBuild() { CancelCount++; Complete(); }
            internal void Complete() { Status.IsRunning = false; completed?.Invoke(); }
            public string ReadOutput() { ReadCount++; return OutputReader?.Invoke() ?? "build output"; }
            internal string Tail = string.Empty;
            public string ReadOutputTail() => Tail;
        }
        private sealed class FakeBuildSubscription : IDisposable
        {
            private readonly Action dispose;
            internal FakeBuildSubscription(Action dispose) { this.dispose = dispose; }
            public void Dispose() => dispose();
        }

        private static InvalidOperationException ExpectBuildStateError(Action action)
        {
            try { action(); }
            catch (InvalidOperationException exception) { return exception; }
            throw new InvalidOperationException("An invalid build state was accepted.");
        }

        private static void SharedBuildDoesNotReadResultsBeforeCompletion()
        {
            foreach (var state in new[] { EnvDTE.vsBuildState.vsBuildStateNotStarted,
                EnvDTE.vsBuildState.vsBuildStateInProgress })
            {
                var failures = DteBuildBackend.ReadLastBuildFailures(state,
                    () => throw new COMException("A build must be performed before this information is available."));
                Assert(!failures.HasValue, "An unfinished build was reported as having a final result.");
            }

            foreach (var expected in new[] { 0, 2 })
            {
                var reads = 0;
                var failures = DteBuildBackend.ReadLastBuildFailures(EnvDTE.vsBuildState.vsBuildStateDone,
                    () => { reads++; return expected; });
                Assert(failures == expected && reads == 1, "The completed build result was lost or read more than once.");
            }

            var backend = new FakeBuildBackend();
            backend.Status.StateName = EnvDTE.vsBuildState.vsBuildStateNotStarted.ToString();
            backend.Status.LastBuildFailures = DteBuildBackend.ReadLastBuildFailures(
                EnvDTE.vsBuildState.vsBuildStateNotStarted,
                () => throw new COMException("No previous build."));
            var service = new VisualStudioBuildService(backend);
            service.StartBuild(service.CaptureTarget("src\\Library.vcxproj"), CancellationToken.None);
            Assert(backend.Started.Count == 1, "A project could not start its first build.");
        }

        // In an Open Folder (CMake) workspace, Visual Studio exposes no solution configuration:
        // CppPilot explains how to build instead of failing with an internal message.
        private static void FolderWorkspacesExplainHowToBuild()
        {
            var backend = new FakeBuildBackend();
            backend.Status.SolutionPath = Path.GetTempPath();
            backend.Status.ConfigurationName = string.Empty;
            backend.Status.IsFolderWorkspace = true;
            var service = new VisualStudioBuildService(backend);
            foreach (var project in new[] { null, "cmake_broken" })
            {
                var error = ExpectBuildStateError(() => service.CaptureTarget(project));
                Assert(error.Message == VisualStudioBuildService.FolderWorkspaceMessage && VisualStudioToolError.IsUserFacing(error),
                    "A folder workspace build was refused without explaining how to build: " + error.Message);
            }
            Assert(backend.Started.Count == 0, "A build was started in a folder workspace.");
            foreach (var language in new[] { "fr", "de", "it", "es" })
            {
                Assert(CppPilotLocalizer.Translations[language].ContainsKey(VisualStudioBuildService.FolderWorkspaceMessage),
                    "The folder workspace message is not translated into " + language + ".");
            }
        }

        private static void SharedBuildPreservesCapturedTargetAndExactProjectNames()
        {
            var backend = new FakeBuildBackend();
            var service = new VisualStudioBuildService(backend);
            var target = service.CaptureTarget("src\\Library.vcxproj");
            service.StartBuild(target, CancellationToken.None);
            AssertEqual("src\\Library.vcxproj", backend.Started.Single().ProjectUniqueName!, "The requested project changed.");
            AssertEqual("Debug", backend.Started.Single().ConfigurationName, "The requested configuration changed.");
            AssertEqual("x64", backend.Started.Single().PlatformName, "The requested platform changed.");
            backend.Complete();
            backend.Status.ConfigurationName = "Release";
            AssertEqual("Debug", target.ConfigurationName, "The captured target is mutable through IDE state.");
            foreach (var name in new[] { "Library", "Library.vcxproj", "src\\Missing.vcxproj", "" })
            {
                var rejected = false;
                try { service.CaptureTarget(name); } catch (ArgumentException) { rejected = true; }
                Assert(rejected, "A project alias or missing project was accepted: " + name);
            }
        }

        private static void SharedBuildRejectsChangedContextBeforeStarting()
        {
            var changes = new Action<FakeBuildBackend>[]
            {
                backend => backend.Status.SolutionPath = "C:\\work\\second.sln",
                backend => backend.Status.ConfigurationName = "Release",
                backend => backend.Status.PlatformName = "x86",
                backend => backend.Status.SolutionOpen = false,
                backend => backend.Status.IsDebugging = true,
                backend => backend.Projects.Remove("src\\Library.vcxproj")
            };
            foreach (var change in changes)
            {
                var backend = new FakeBuildBackend();
                var service = new VisualStudioBuildService(backend);
                var target = service.CaptureTarget("src\\Library.vcxproj");
                change(backend);
                ExpectBuildStateError(() => service.StartBuild(target, CancellationToken.None, requireDesignMode: true));
                Assert(backend.Started.Count == 0, "A changed solution, configuration, platform, or debugger state started a build.");
            }
        }

        private static void SharedBuildLetsUserCommandsBuildWhileDebugging()
        {
            var backend = new FakeBuildBackend();
            var service = new VisualStudioBuildService(backend);
            var target = service.CaptureTarget("src\\Library.vcxproj");
            backend.Status.IsDebugging = true;
            ExpectBuildStateError(() => service.EnsureCanStart(target, requireDesignMode: true));
            service.StartBuild(target, CancellationToken.None);
            Assert(backend.Started.Count == 1,
                "A user command was blocked while debugging instead of letting Visual Studio offer to stop the debugger.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        private static void SharedBuildWaitsForCompletionAndHandlesSynchronousEvents()
        {
            var backend = new FakeBuildBackend();
            var service = new VisualStudioBuildService(backend);
            var pending = service.BuildAsync(service.CaptureTarget("src\\Library.vcxproj"), CancellationToken.None);
            Assert(!pending.IsCompleted && backend.Started.Count == 1 && backend.SubscriptionCount == 1,
                "A guided build finished before its completion event or did not subscribe.");
            backend.Complete();
            pending.GetAwaiter().GetResult();
            Assert(backend.SubscriptionCount == 0, "A completed build leaked an event handler.");

            backend.OnStart = backend.Complete;
            service.BuildAsync(service.CaptureTarget("src\\Other.vcxproj"), CancellationToken.None).GetAwaiter().GetResult();
            Assert(backend.SubscriptionCount == 0 && backend.Started.Count == 2,
                "A completion event raised during StartBuild was lost.");
            backend.OnStart = () => throw new InvalidOperationException("Start failed.");
            ExpectBuildStateError(() => service.BuildAsync(service.CaptureTarget("src\\Library.vcxproj"), CancellationToken.None)
                .GetAwaiter().GetResult());
            Assert(backend.SubscriptionCount == 0, "A failed build launch leaked an event handler.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        private static void SharedBuildJoinsSolutionBuildAndRejectsParallelProjects()
        {
            var backend = new FakeBuildBackend();
            var service = new VisualStudioBuildService(backend);
            var solution = service.CaptureTarget();
            var project = service.CaptureTarget("src\\Library.vcxproj");
            backend.Status.IsRunning = true;
            var pending = service.BuildAsync(solution, CancellationToken.None);
            Assert(!pending.IsCompleted && backend.Started.Count == 0, "A solution build request started a duplicate build.");
            ExpectBuildStateError(() => service.BuildAsync(project, CancellationToken.None).GetAwaiter().GetResult());
            ExpectBuildStateError(() => service.StartBuild(project, CancellationToken.None));
            Assert(backend.Started.Count == 0, "A parallel MCP or guided project request started a second build.");
            backend.Complete();
            pending.GetAwaiter().GetResult();
            Assert(backend.SubscriptionCount == 0, "Joining an existing build leaked an event handler.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        private static void SharedBuildWaitHandlesCompletionBetweenStateCheckAndSubscription()
        {
            var backend = new FakeBuildBackend();
            var delays = new List<int>();
            var service = new VisualStudioBuildService(backend, (duration, _) => { delays.Add(duration); return Task.CompletedTask; });
            var shown = 0;
            service.WaitForActiveBuildAsync(CancellationToken.None, () => shown++).GetAwaiter().GetResult();
            Assert(shown == 0 && backend.SubscriptionCount == 0, "Waiting while idle changed the UI or subscribed to events.");
            backend.Status.IsRunning = true;
            backend.OnSubscribe = backend.Complete;
            service.WaitForActiveBuildAsync(CancellationToken.None, () => shown++).GetAwaiter().GetResult();
            Assert(shown == 1 && backend.SubscriptionCount == 0 && delays.Count == 0, "The completion/subscription race caused a wait or leaked an event.");
            backend.OnSubscribe = null;
            backend.Status.IsRunning = true;
            var pending = service.WaitForActiveBuildAsync(CancellationToken.None);
            backend.Complete();
            pending.GetAwaiter().GetResult();
            Assert(delays.SequenceEqual(new[] { 250 }), "The output publication delay after an active build was lost.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        private static void SharedBuildFinishesWhenTheCompletionEventIsMissed()
        {
            var backend = new FakeBuildBackend();
            var polls = 0;
            var service = new VisualStudioBuildService(backend, (_, token) =>
            {
                // The build stops after a few polls, without raising OnBuildDone.
                if (++polls == 3) backend.Status.IsRunning = false;
                return Task.Delay(1, token);
            });
            var pending = service.BuildAsync(service.CaptureTarget("src\\Library.vcxproj"), CancellationToken.None);
            Assert(pending.Wait(TimeSpan.FromSeconds(10)), "A build whose completion event was missed kept CppPilot waiting.");
            Assert(backend.SubscriptionCount == 0, "A polled build completion leaked an event handler.");

            polls = 0;
            backend.OnStart = () => backend.Status.IsRunning = false;
            pending = service.BuildAsync(service.CaptureTarget("src\\Library.vcxproj"), CancellationToken.None);
            Assert(pending.Wait(TimeSpan.FromSeconds(10)), "A build that never started kept CppPilot waiting.");
            Assert(polls >= 30, "CppPilot gave up before Visual Studio had time to start the build.");
        }

        private static void SharedBuildProgressShowsTheLatestOutputLine()
        {
            var backend = new FakeBuildBackend();
            var service = new VisualStudioBuildService(backend);
            AssertEqual(string.Empty, service.ReadLatestOutputLine(), "An empty Build pane produced a progress line.");
            backend.Tail = "partial line\r\n1>  scale.cpp\r\n1>  combine.cpp\r\n\r\n   \r\n";
            AssertEqual("1>  combine.cpp", service.ReadLatestOutputLine(), "The progress line is not the latest Build output.");
            backend.Tail = new string('x', 1000);
            Assert(service.ReadLatestOutputLine().Length <= 303, "A very long Build output line was not shortened.");
        }

        private static void SharedBuildCancellationCleansUpAndUsesCommonCancelCommand()
        {
            var backend = new FakeBuildBackend();
            var service = new VisualStudioBuildService(backend);
            using (var cancellation = new CancellationTokenSource())
            {
                var target = service.CaptureTarget("src\\Library.vcxproj");
                var pending = service.BuildAsync(target, cancellation.Token);
                cancellation.Cancel();
                var cancelled = false;
                try { pending.GetAwaiter().GetResult(); } catch (OperationCanceledException) { cancelled = true; }
                Assert(cancelled && backend.SubscriptionCount == 0, "Cancelling a build wait leaked an event or completed successfully.");
                service.CancelAsync().GetAwaiter().GetResult();
                Assert(backend.CancelCount == 1 && !backend.Status.IsRunning, "The shared cancellation command did not cancel the running build.");
                service.CancelAsync().GetAwaiter().GetResult();
                Assert(backend.CancelCount == 1, "Cancelling while idle issued a build command.");
                cancelled = false;
                try { service.StartBuild(target, cancellation.Token); } catch (OperationCanceledException) { cancelled = true; }
                Assert(cancelled && backend.Started.Count == 1, "An already-cancelled request started another build.");
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        private static void SharedBuildOutputRetriesOnlyTransientComFailures()
        {
            var backend = new FakeBuildBackend();
            var delays = new List<int>();
            var service = new VisualStudioBuildService(backend, (duration, _) => { delays.Add(duration); return Task.CompletedTask; });
            backend.OutputReader = () => backend.ReadCount < 3
                ? throw new InvalidOperationException("Not ready.", new COMException()) : "ready output";
            AssertEqual("ready output", service.ReadOutputWhenReadyAsync(CancellationToken.None).GetAwaiter().GetResult(),
                "The Build pane was not retried after a transient COM error.");
            Assert(delays.SequenceEqual(new[] { 100, 200 }), "Output retry backoff changed.");
            backend.ReadCount = 0;
            delays.Clear();
            backend.OutputReader = () => throw new COMException("Still unavailable.");
            var exhausted = ExpectBuildStateError(() => service.ReadOutputWhenReadyAsync(CancellationToken.None).GetAwaiter().GetResult());
            Assert(backend.ReadCount == 8 && delays.Count == 7 && exhausted.InnerException is COMException,
                "Output retries were unbounded or lost the underlying failure.");
            backend.ReadCount = 0;
            delays.Clear();
            backend.OutputReader = () => throw new InvalidOperationException("Build pane missing.");
            ExpectBuildStateError(() => service.ReadOutputWhenReadyAsync(CancellationToken.None).GetAwaiter().GetResult());
            Assert(backend.ReadCount == 1 && delays.Count == 0, "A permanent output error was retried.");
        }
    }
}

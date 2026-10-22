using System;
using System.Diagnostics;
using Process = System.Diagnostics.Process;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        // The debugger symbol settings before a dump analysis added its folders; restored when
        // debugging stops.
        private (string Path, string State)? symbolSettingsToRestore;
        private bool openingCrashDump;

        // argument: "dump" or "dump|folder;folder" (automation); otherwise a dialog asks.
        private async Task AnalyzeCrashDumpAsync(string? argument)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2
                    ?? throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                if (debuggerService.GetMode() != dbgDebugMode.dbgDesignMode)
                {
                    throw new InvalidOperationException("Stop the current debugging session before analyzing a crash dump.");
                }

                var request = string.IsNullOrWhiteSpace(argument)
                    ? ChooseCrashDump()
                    : CrashDumpRequest.Parse(argument!);
                if (request == null)
                {
                    return;
                }
                var error = request.Validate(File.Exists, Directory.Exists);
                if (error != null)
                {
                    throw new InvalidOperationException(CrashDumpRequest.Localize(error));
                }
                preferencesStore.SetCrashDumpSymbolFolders(request.SymbolFolders);

                var view = await ShowToolWindowAsync("CppPilot Crash Analysis");
                ClearFixState();
                view.ShowOpeningCrashDump(Path.GetFileName(request.DumpPath));
                openingCrashDump = true;
                try
                {
                    AddSymbolFolders(dte, request.SymbolFolders);
                    await LaunchCrashDumpAsync(request.DumpPath);
                    await WaitForCrashDumpBreakAsync();
                }
                catch
                {
                    // The dump session never started, so no end of debugging will restore the path.
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    if (debuggerService.GetMode() == dbgDebugMode.dbgDesignMode)
                    {
                        RestoreSymbolPath();
                    }
                    throw;
                }
                finally
                {
                    openingCrashDump = false;
                }

                // Visual Studio switched to its Debug window layout when the dump opened, which
                // hides the window shown before: show it again in that layout.
                view = await ShowToolWindowAsync("CppPilot Crash Analysis");
                view.ShowAnalyzingCrash();
                var workingDirectory = GetWorkingDirectory(dte);
                latestWorkingDirectory = workingDirectory;
                var crashContext = "CRASH DUMP: " + request.DumpPath + "\n"
                    + "The process is not running: this snapshot comes from a dump file and execution cannot be resumed.\n\n"
                    + CaptureDebuggerContext(dte, dbgEventReason.dbgEventReasonExceptionNotHandled);
                latestCrashContext = crashContext;
                latestCrashWorkingDirectory = workingDirectory;
                var analysis = await agentCli.AnalyzeCrashAsync(
                    crashContext,
                    workingDirectory,
                    CreateOperationProgress(view),
                    CurrentOperationToken);
                latestCrashAnalysis = analysis;

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                view = await ShowToolWindowAsync();
                view.ShowCrashAnalysis(analysis);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private CrashDumpRequest? ChooseCrashDump()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var dialog = new CrashDumpDialog(null, preferencesStore.GetCrashDumpSymbolFolders(), BrowseForFolder);
            SetDialogOwner(dialog);
            return dialog.ShowDialog() == true ? dialog.Request : null;
        }

        private string? BrowseForFolder()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var shell = package.GetService<SVsUIShell, IVsUIShell>(throwOnFailure: false);
            if (shell == null)
            {
                return null;
            }
            const int maximumPath = 260;
            var buffer = System.Runtime.InteropServices.Marshal.AllocCoTaskMem((maximumPath + 1) * 2);
            try
            {
                var browse = new VSBROWSEINFOW[]
                {
                    new VSBROWSEINFOW
                    {
                        lStructSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(VSBROWSEINFOW)),
                        pwzDirName = buffer,
                        nMaxDirName = maximumPath,
                        pwzDlgTitle = CppPilotLocalizer.Text("Choose a symbol folder"),
                        hwndOwner = IntPtr.Zero
                    }
                };
                return shell.GetDirectoryViaBrowseDlg(browse) == VSConstants.S_OK
                    ? System.Runtime.InteropServices.Marshal.PtrToStringUni(buffer)
                    : null;
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeCoTaskMem(buffer);
            }
        }

        private void SetDialogOwner(System.Windows.Window dialog)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
#if VS2019
                var handle = new IntPtr(dte.MainWindow.HWnd);
#else
                var handle = dte.MainWindow.HWnd;
#endif
                new System.Windows.Interop.WindowInteropHelper(dialog).Owner = handle;
            }
            catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException || exception is InvalidOperationException)
            {
            }
        }

        // Adds the folders in front of the debugger symbol path, for this session only.
        private void AddSymbolFolders(DTE2 dte, System.Collections.Generic.IReadOnlyList<string> folders)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (folders.Count == 0 || !(dte.Debugger is EnvDTE90.Debugger3 debugger))
            {
                return;
            }
            var current = (debugger.SymbolPath ?? string.Empty, debugger.SymbolPathState ?? string.Empty);
            if (symbolSettingsToRestore == null)
            {
                symbolSettingsToRestore = current;
                // Kept on disk too: a crash of Visual Studio must not leave the folders in place.
                preferencesStore.SetCrashDumpSymbolBackup(new CrashDumpSymbolBackup
                {
                    Path = current.Item1,
                    State = current.Item2,
                    ProcessId = Process.GetCurrentProcess().Id,
                    RegistryRoot = dte.RegistryRoot
                });
            }
            var combined = CrashDumpRequest.CombineSymbolSettings(folders, current.Item1, current.Item2);
            debugger.SetSymbolSettings(combined.Path, combined.State, debugger.SymbolCachePath,
                debugger.OnlyLoadSymbolsManually, LoadSymbolsNow: false);
            CppPilotLog.Info("Crash dump symbol folders added: " + folders.Count + ".");
        }

        private void RestoreSymbolPath()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (symbolSettingsToRestore == null || !(dte.Debugger is EnvDTE90.Debugger3 debugger))
            {
                return;
            }
            var original = symbolSettingsToRestore.Value;
            debugger.SetSymbolSettings(original.Path, original.State, debugger.SymbolCachePath,
                debugger.OnlyLoadSymbolsManually, LoadSymbolsNow: false);
            symbolSettingsToRestore = null;
            preferencesStore.ClearCrashDumpSymbolBackup();
            CppPilotLog.Info("Debugger symbol path restored after the crash dump session.");
        }

        // A Visual Studio instance that ended during a dump session left its folders in the symbol
        // path. Restore it only for the same settings (version and hive), once that instance is gone.
        private void RestoreInterruptedCrashDumpSymbols()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var backup = preferencesStore.GetCrashDumpSymbolBackup();
            if (backup == null || !(dte.Debugger is EnvDTE90.Debugger3 debugger)
                || !CrashDumpRequest.ShouldRestoreInterruptedSession(backup, Process.GetCurrentProcess().Id,
                    dte.RegistryRoot, IsProcessRunning))
            {
                return;
            }
            debugger.SetSymbolSettings(backup.Path ?? string.Empty, backup.State ?? string.Empty,
                debugger.SymbolCachePath, debugger.OnlyLoadSymbolsManually, LoadSymbolsNow: false);
            preferencesStore.ClearCrashDumpSymbolBackup();
            CppPilotLog.Info("Debugger symbol path restored after an interrupted crash dump session.");
        }

        private static bool IsProcessRunning(int processId)
        {
            try
            {
                using (var process = Process.GetProcessById(processId))
                {
                    return !process.HasExited
                        && string.Equals(process.ProcessName, "devenv", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException
                || exception is System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        private void OnEnterDesignMode(dbgEventReason reason)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!openingCrashDump)
            {
                RestoreSymbolPath();
            }
        }

        // Opens the dump in the native debugger; Visual Studio stops on the recorded exception.
        private async Task LaunchCrashDumpAsync(string dumpPath)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var debugger = await package.GetServiceAsync(typeof(SVsShellDebugger)) as IVsDebugger4
                ?? throw new InvalidOperationException("Visual Studio did not provide the debugger service.");
            var target = new VsDebugTargetInfo4
            {
                dlo = (uint)DEBUG_LAUNCH_OPERATION.DLO_CreateProcess,
                bstrExe = dumpPath,
                bstrCurDir = Path.GetDirectoryName(dumpPath),
                guidLaunchDebugEngine = VSConstants.DebugEnginesGuids.NativeOnly_guid
            };
            var results = new VsDebugTargetProcessInfo[1];
            CppPilotLog.Info("Opening a crash dump in the native debugger.");
            debugger.LaunchDebugTargets4(1, new[] { target }, results);
        }

        private async Task WaitForCrashDumpBreakAsync()
        {
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromMinutes(3))
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                if (debuggerService.GetMode() == dbgDebugMode.dbgBreakMode)
                {
                    return;
                }
                await Task.Delay(250, CurrentOperationToken);
            }
            throw new InvalidOperationException("Visual Studio did not open the crash dump. Open it with File > Open > File, then use Debug with Native Only.");
        }
    }
}

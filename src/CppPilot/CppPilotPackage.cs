using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [ProvideAutoLoad(UIContextGuids80.Debugging, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(CppPilotToolWindow))]
    [Guid(PackageGuidString)]
    public sealed class CppPilotPackage : AsyncPackage
    {
        private static int exceptionMonitoringRegistered;
        private static readonly object ExceptionLogSync = new object();
        private static string? lastWpfException;
        private static DateTime lastWpfExceptionLogUtc;

#if VS2019
        public const string PackageGuidString = "f3937ef7-89c4-431c-a907-edd54adf5119";
#else
        public const string PackageGuidString = "c381f964-86df-4634-8243-ad4ad9776f67";
#endif

        protected override async Task InitializeAsync(
            CancellationToken cancellationToken,
            IProgress<ServiceProgressData> progress)
        {
            // AsyncPackage can be activated while Visual Studio is restoring a solution or
            // a persisted tool window.  Keep file I/O and the fairly large localization
            // table initialization away from the UI thread during that critical path.
            await Task.Run(
                () =>
                {
                    CppPilotLog.Info("CppPilot package initialization started.");
                    _ = CppPilotLocalizer.ResolveLanguage(0);
                },
                cancellationToken).ConfigureAwait(false);
            try
            {
                RegisterExceptionMonitoring();
                await ExplainBuildErrorsCommand.InitializeAsync(this);
                await Task.Run(
                    () => CppPilotLog.Info("CppPilot package initialized."),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                await Task.Run(
                    () => CppPilotLog.Error(
                        "CppPilot package initialization failed.",
                        exception)).ConfigureAwait(false);
                throw;
            }
        }

        internal CppPilotToolWindow? FindExistingToolWindow()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return FindToolWindow(typeof(CppPilotToolWindow), 0, create: false)
                as CppPilotToolWindow;
        }

        private static void RegisterExceptionMonitoring()
        {
            if (Interlocked.Exchange(ref exceptionMonitoringRegistered, 1) != 0)
            {
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            {
                if (eventArgs.ExceptionObject is Exception exception)
                {
                    CppPilotLog.Error(
                        "An unhandled .NET exception reached the Visual Studio process.",
                        exception);
                }
                else
                {
                    CppPilotLog.Info(
                        "A non-Exception object reached the Visual Studio unhandled-exception boundary.");
                }
            };

            TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
            {
                CppPilotLog.Error(
                    "An unobserved task exception reached the Visual Studio process.",
                    eventArgs.Exception);
                if (IsCppPilotException(eventArgs.Exception))
                {
                    eventArgs.SetObserved();
                }
            };

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null)
            {
                dispatcher.UnhandledException += (_, eventArgs) =>
                {
                    LogWpfExceptionOnce(eventArgs.Exception);
                    if (IsCppPilotException(eventArgs.Exception))
                    {
                        eventArgs.Handled = true;
                    }
                };
            }
        }

        private static void LogWpfExceptionOnce(Exception exception)
        {
            var fingerprint = exception.GetType().FullName + "|" + exception.Message;
            var now = DateTime.UtcNow;
            lock (ExceptionLogSync)
            {
                if (string.Equals(lastWpfException, fingerprint, StringComparison.Ordinal)
                    && now - lastWpfExceptionLogUtc < TimeSpan.FromSeconds(30))
                {
                    return;
                }

                lastWpfException = fingerprint;
                lastWpfExceptionLogUtc = now;
            }

            CppPilotLog.Error(
                "An unhandled WPF exception reached the Visual Studio dispatcher.",
                exception);
        }

        private static bool IsCppPilotException(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                if ((current.Source?.StartsWith("CppPilot", StringComparison.OrdinalIgnoreCase)
                        ?? false)
                    || current.ToString().IndexOf(
                        "CppPilot.",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [ProvideAutoLoad(UIContextGuids80.Debugging, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(CppPilotToolWindow))]
    [Guid(PackageGuidString)]
    public sealed class CppPilotPackage : AsyncPackage
    {
#if VS2019
        public const string PackageGuidString = "f3937ef7-89c4-431c-a907-edd54adf5119";
#else
        public const string PackageGuidString = "c381f964-86df-4634-8243-ad4ad9776f67";
#endif

        protected override async Task InitializeAsync(
            CancellationToken cancellationToken,
            IProgress<ServiceProgressData> progress)
        {
            CppPilotLog.Info("CppPilot package initialization started.");
            try
            {
                await ExplainBuildErrorsCommand.InitializeAsync(this);
                CppPilotLog.Info("CppPilot package initialized.");
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot package initialization failed.", exception);
                throw;
            }
        }
    }
}

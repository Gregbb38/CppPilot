using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CppPilot
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [ProvideAutoLoad(UIContextGuids80.Debugging, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(CppPilotToolWindow))]
    [Guid(PackageGuidString)]
    public sealed class CppPilotPackage : AsyncPackage
    {
        public const string PackageGuidString = "c381f964-86df-4634-8243-ad4ad9776f67";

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

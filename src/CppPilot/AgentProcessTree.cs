using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    // Starting and stopping the AI CLI processes.
    internal static class AgentProcessTree
    {
        // A CLI that does not answer a startup step in this time is waiting for something
        // CppPilot cannot show: an update, a sign-in prompt, or an unreachable network.
        internal static TimeSpan StartupTimeout { get; set; } = TimeSpan.FromSeconds(60);

        internal static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    // npm installations are commonly launched through a .cmd file. Killing only
                    // cmd.exe leaves its Node child alive, holding the workspace and pipes open.
                    // taskkill /T terminates the complete CLI tree on supported Windows hosts.
                    var taskKillPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.System),
                        "taskkill.exe");
                    if (File.Exists(taskKillPath))
                    {
                        using (var treeKill = Process.Start(new ProcessStartInfo
                        {
                            FileName = taskKillPath,
                            Arguments = "/PID " + process.Id + " /T /F",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        }))
                        {
                            treeKill?.WaitForExit(2000);
                        }
                    }
                    if (!process.HasExited && process.WaitForExit(2000))
                    {
                        return;
                    }
                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(2000);
                    }
                }
            }
            catch
            {
            }
        }

        // Waits for the redirected streams of a killed process without hanging on a grandchild
        // that still holds them.
        internal static Task WhenDrainedAsync(params Task[] streams)
        {
            return Task.WhenAny(Task.WhenAll(streams), Task.Delay(TimeSpan.FromSeconds(5)));
        }

        internal static InvalidOperationException CreateStartupTimeoutException(string provider, string step)
        {
            return new InvalidOperationException(CppPilotLocalizer.Format(
                "{0} did not answer within {1} seconds while {2}. Run it once in a terminal to "
                    + "complete any update or sign-in prompt, check the network, then try again.",
                provider,
                (int)StartupTimeout.TotalSeconds,
                CppPilotLocalizer.Text(step)));
        }
    }
}

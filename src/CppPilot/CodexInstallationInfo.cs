namespace CppPilot
{
    internal sealed class CodexInstallationInfo
    {
        public CodexInstallationInfo(
            string executable,
            string source,
            bool hasSandboxHelper)
        {
            Executable = executable;
            Source = source;
            HasSandboxHelper = hasSandboxHelper;
        }

        public string Executable { get; }

        public string Source { get; }

        public bool HasSandboxHelper { get; }
    }
}

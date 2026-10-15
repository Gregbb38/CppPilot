using EnvDTE80;
using Microsoft.VisualStudio.Shell;

namespace CppPilot
{
    internal sealed class DteDiagnosticsBackend : IVisualStudioDiagnosticsBackend
    {
        private readonly DTE2 dte;
        // Reused by ReadEntry so a read costs one COM lookup of the collection, not one per item.
        private ErrorItems? items;
        internal DteDiagnosticsBackend(DTE2 dte) { this.dte = dte; }
        public int GetCount()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            items = dte.ToolWindows.ErrorList.ErrorItems;
            return items.Count;
        }
        public VisualStudioDiagnosticEntry? ReadEntry(int oneBasedIndex, vsBuildErrorLevel? requiredSeverity)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var item = (items ?? dte.ToolWindows.ErrorList.ErrorItems).Item(oneBasedIndex);
            if (item == null) return null;
            var severity = item.ErrorLevel;
            if (requiredSeverity != null && severity != requiredSeverity) return null;
            return new VisualStudioDiagnosticEntry
            {
                Description = item.Description, FilePath = item.FileName, ProjectName = item.Project,
                Line = item.Line, Column = item.Column, Severity = severity
            };
        }
    }
}

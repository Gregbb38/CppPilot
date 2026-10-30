using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Debugger.Interop;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // Modules loaded by the programs being debugged, with their symbol status. EnvDTE does not
    // list modules: the programs are collected from the debugger's events while they run.
    internal sealed class VisualStudioDebugModules : IDebugEventCallback2
    {
        internal const int MaximumModules = 300;
        private static readonly Guid ProgramCreated = typeof(IDebugProgramCreateEvent2).GUID;
        private static readonly Guid ProgramDestroyed = typeof(IDebugProgramDestroyEvent2).GUID;
        private readonly object gate = new object();
        private readonly List<IDebugProgram2> programs = new List<IDebugProgram2>();

        public int Event(
            IDebugEngine2 pEngine,
            IDebugProcess2 pProcess,
            IDebugProgram2 pProgram,
            IDebugThread2 pThread,
            IDebugEvent2 pEvent,
            ref Guid riidEvent,
            uint dwAttrib)
        {
            // Called for every debugger event: only program creation and destruction are kept.
            if (pProgram != null && (riidEvent == ProgramCreated || riidEvent == ProgramDestroyed))
            {
                lock (gate)
                {
                    programs.Remove(pProgram);
                    if (riidEvent == ProgramCreated)
                    {
                        programs.Add(pProgram);
                    }
                }
            }
            return VSConstants.S_OK;
        }

        internal JObject List()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            IDebugProgram2[] current;
            lock (gate)
            {
                current = programs.ToArray();
            }
            var modules = new JArray();
            var truncated = false;
            foreach (var program in current)
            {
                try
                {
                    if (program.EnumModules(out var enumerator) != VSConstants.S_OK || enumerator == null)
                    {
                        continue;
                    }
                    var module = new IDebugModule2[1];
                    uint fetched = 0;
                    while (enumerator.Next(1, module, ref fetched) == VSConstants.S_OK && fetched == 1)
                    {
                        if (modules.Count >= MaximumModules)
                        {
                            truncated = true;
                            break;
                        }
                        var info = new MODULE_INFO[1];
                        if (module[0].GetInfo(enum_MODULE_INFO_FIELDS.MIF_ALLFIELDS, info) != VSConstants.S_OK)
                        {
                            continue;
                        }
                        var flags = (enum_MODULE_FLAGS)info[0].m_dwModuleFlags;
                        var item = new JObject
                        {
                            ["name"] = info[0].m_bstrName,
                            ["path"] = info[0].m_bstrUrl,
                            ["symbolsLoaded"] = (flags & enum_MODULE_FLAGS.MODULE_FLAG_SYMBOLS) != 0
                        };
                        if (!string.IsNullOrEmpty(info[0].m_bstrVersion)) item["version"] = info[0].m_bstrVersion;
                        if (!string.IsNullOrEmpty(info[0].m_bstrUrlSymbolLocation)) item["symbolFile"] = info[0].m_bstrUrlSymbolLocation;
                        if (!string.IsNullOrEmpty(info[0].m_bstrDebugMessage))
                        {
                            item["symbolMessage"] = VisualStudioDebuggerService.TruncateValue(info[0].m_bstrDebugMessage, 500);
                        }
                        modules.Add(item);
                    }
                }
                catch (COMException)
                {
                    // The program ended while its modules were read.
                }
            }
            return new JObject { ["modules"] = modules, ["truncated"] = truncated };
        }
    }
}

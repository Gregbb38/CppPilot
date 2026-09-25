using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    internal enum AgentPermissionDecision
    {
        Deny,
        AllowOnce,
        AllowForOperation
    }

    internal sealed class AgentPermissionRequest
    {
        public AgentPermissionRequest(
            string provider,
            string action,
            string details,
            string? operationKey = null,
            string? workingDirectory = null,
            string? reason = null,
            string? summary = null)
        {
            Provider = string.IsNullOrWhiteSpace(provider) ? "AI CLI" : provider.Trim();
            Action = string.IsNullOrWhiteSpace(action) ? "perform an action" : action.Trim();
            Details = details?.Trim() ?? string.Empty;
            OperationKey = string.IsNullOrWhiteSpace(operationKey)
                ? Provider + ":" + Action
                : operationKey!.Trim();
            WorkingDirectory = workingDirectory?.Trim() ?? string.Empty;
            Reason = reason?.Trim() ?? string.Empty;
            Summary = string.IsNullOrWhiteSpace(summary) ? Details : summary!.Trim();
        }

        public string Provider { get; }

        public string Action { get; }

        public string Details { get; }

        public string OperationKey { get; }

        public string WorkingDirectory { get; }

        public string Reason { get; }

        public string Summary { get; }
    }

    internal sealed class AgentPermissionHistoryEntry
    {
        public AgentPermissionHistoryEntry(
            AgentPermissionRequest request,
            AgentPermissionDecision decision,
            DateTime decidedAtUtc)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Decision = decision;
            DecidedAtUtc = decidedAtUtc;
        }

        public AgentPermissionRequest Request { get; }

        public AgentPermissionDecision Decision { get; }

        public DateTime DecidedAtUtc { get; }

        public string FormatTimestamp() => DecidedAtUtc.ToLocalTime().ToString(
            "HH:mm:ss",
            CultureInfo.CurrentCulture);
    }

    internal sealed class AgentPermissionHistory
    {
        private readonly int capacity;
        private readonly List<AgentPermissionHistoryEntry> entries =
            new List<AgentPermissionHistoryEntry>();

        public AgentPermissionHistory(int capacity = 50)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            this.capacity = capacity;
        }

        public void Add(AgentPermissionHistoryEntry entry)
        {
            entries.Add(entry ?? throw new ArgumentNullException(nameof(entry)));
            while (entries.Count > capacity)
            {
                entries.RemoveAt(0);
            }
        }

        public IReadOnlyList<AgentPermissionHistoryEntry> Snapshot() => entries.ToArray();
    }

    internal sealed class AgentPermissionRequestQueue
    {
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        public async Task<T> EnqueueAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
        {
            if (operation == null)
            {
                throw new ArgumentNullException(nameof(operation));
            }
            await gate.WaitAsync(cancellationToken);
            try
            {
                return await operation();
            }
            finally
            {
                gate.Release();
            }
        }
    }
}

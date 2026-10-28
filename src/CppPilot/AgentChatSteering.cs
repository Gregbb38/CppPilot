using System;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    // Messages the user sends in the chat while the AI works: the running Codex or Claude turn
    // takes them in. The CLI client attaches a sender for the length of the turn.
    internal sealed class AgentChatSteering
    {
        private readonly object gate = new object();
        private Func<string, CancellationToken, Task<bool>>? sender;

        internal void Attach(Func<string, CancellationToken, Task<bool>> turnSender)
        {
            lock (gate)
            {
                sender = turnSender;
            }
        }

        internal void Detach(Func<string, CancellationToken, Task<bool>> turnSender)
        {
            lock (gate)
            {
                if (ReferenceEquals(sender, turnSender))
                {
                    sender = null;
                }
            }
        }

        // False when no turn takes the message: it then waits for the next request.
        internal async Task<bool> TrySendAsync(string text, CancellationToken cancellationToken)
        {
            Func<string, CancellationToken, Task<bool>>? current;
            lock (gate)
            {
                current = sender;
            }
            if (current == null || string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            try
            {
                return await current(text, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info("The AI did not take the message sent during its turn: " + exception.Message);
                return false;
            }
        }
    }
}

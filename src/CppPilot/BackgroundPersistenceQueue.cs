using System;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    internal sealed class BackgroundPersistenceQueue
    {
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        public async Task RunAsync(Action operation)
        {
            if (operation == null)
            {
                throw new ArgumentNullException(nameof(operation));
            }

            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                await Task.Run(operation).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}

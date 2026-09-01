using System;
using System.Collections.Generic;

namespace CppPilot
{
    internal static class ChatTranscriptWindow
    {
        public static IReadOnlyList<ChatHistoryMessage> SelectRecent(
            IReadOnlyList<ChatHistoryMessage> messages,
            int maximumMessages,
            int maximumCharacters,
            int maximumCharactersPerMessage,
            out int omittedMessages)
        {
            if (messages == null)
            {
                throw new ArgumentNullException(nameof(messages));
            }

            if (maximumMessages <= 0
                || maximumCharacters <= 0
                || maximumCharactersPerMessage <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumMessages),
                    "Transcript limits must be positive.");
            }

            var selected = new List<ChatHistoryMessage>();
            var characters = 0;
            for (var index = messages.Count - 1; index >= 0; index--)
            {
                var message = messages[index];
                var messageCharacters = Math.Min(
                    message.Text?.Length ?? 0,
                    maximumCharactersPerMessage);
                if (selected.Count >= maximumMessages
                    || (selected.Count > 0
                        && characters + messageCharacters > maximumCharacters))
                {
                    break;
                }

                selected.Add(message);
                characters += messageCharacters;
            }

            selected.Reverse();
            omittedMessages = messages.Count - selected.Count;
            return selected;
        }
    }
}

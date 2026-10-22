using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace CppPilot
{
    public sealed class ChatHistoryMessage
    {
        public string Author { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public List<string> ImagePaths { get; set; } = new List<string>();
        public List<string> FilePaths { get; set; } = new List<string>();
    }

    public sealed class ChatConversation : INotifyPropertyChanged
    {
        private string title = CppPilotLocalizer.Text("New conversation");
        private DateTime updatedUtc = DateTime.UtcNow;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title
        {
            get => title;
            set
            {
                if (title == value)
                {
                    return;
                }

                title = value;
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(Title)));
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(DisplayTitle)));
            }
        }

        public string? SessionId { get; set; }
        public string Provider { get; set; } = AgentCliProvider.Codex;
        public string WorkingDirectory { get; set; } = string.Empty;
        public DateTime UpdatedUtc
        {
            get => updatedUtc;
            set
            {
                if (updatedUtc == value)
                {
                    return;
                }

                updatedUtc = value;
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(UpdatedUtc)));
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(DisplayTitle)));
            }
        }

        public List<ChatHistoryMessage> Messages { get; set; } =
            new List<ChatHistoryMessage>();

        // Set to ExplanationOrigin for conversations started by Explain with CppPilot.
        public string? Origin { get; set; }

        internal const string ExplanationOrigin = "explanation";

        // Set for conversations started by Continue in chat from an operation result.
        internal const string FollowUpOrigin = "follow-up";

        public event PropertyChangedEventHandler? PropertyChanged;

        [JsonIgnore]
        public string DisplayTitle =>
            Title + "  ·  " + UpdatedUtc.ToLocalTime().ToString("g");
    }

    internal sealed class ChatHistoryStore
    {
        internal const int MaximumExplanations = 5;
        private const int MaximumConversations = 50;
        private const long MaximumHistoryFileBytes = 10 * 1024 * 1024;
        private const int MaximumMessagesPerConversation = 200;
        private const int MaximumConversationCharacters = 2_000_000;
        private readonly string historyPath;
        private readonly string imageDirectory;
        private string BackupPath => historyPath + ".bak";

        public ChatHistoryStore()
        {
            historyPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "chat-history.json");
            imageDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "chat-images");
        }

        internal ChatHistoryStore(string historyPath)
        {
            this.historyPath = historyPath;
            imageDirectory = Path.Combine(
                Path.GetDirectoryName(historyPath) ?? string.Empty,
                "chat-images");
        }

        // Explanations are frequent and disposable, so only the most recent ones are kept and
        // they never crowd out other conversations. An explanation the user continued with
        // their own questions is an ordinary conversation and is never removed here.
        internal static IReadOnlyList<ChatConversation> RemoveOldExplanations(
            List<ChatConversation> history,
            ChatConversation? keep)
        {
            var removed = history
                .Where(conversation => !ReferenceEquals(conversation, keep)
                    && IsUnfollowedExplanation(conversation))
                .OrderByDescending(conversation => conversation.UpdatedUtc)
                .Skip(keep != null && IsUnfollowedExplanation(keep)
                    ? MaximumExplanations - 1
                    : MaximumExplanations)
                .ToList();
            foreach (var conversation in removed)
            {
                history.Remove(conversation);
            }

            return removed;
        }

        internal static bool IsUnfollowedExplanation(ChatConversation conversation)
        {
            return string.Equals(
                    conversation.Origin,
                    ChatConversation.ExplanationOrigin,
                    StringComparison.Ordinal)
                && conversation.Messages.Count(message => string.Equals(
                    message.Author,
                    "You",
                    StringComparison.OrdinalIgnoreCase)) <= 1;
        }

        public List<ChatConversation> Load()
        {
            if (TryLoad(historyPath, out var history))
            {
                return history;
            }

            if (TryLoad(BackupPath, out history))
            {
                CppPilotLog.Info("Chat history was recovered from its backup.");
                return history;
            }

            return new List<ChatConversation>();
        }

        public void Save(IEnumerable<ChatConversation> conversations)
        {
            var history = conversations
                .Where(IsValid)
                .Select(Normalize)
                .OrderByDescending(conversation => conversation.UpdatedUtc)
                .Take(MaximumConversations)
                .ToList();
            string? temporaryPath = null;
            try
            {
                var directory = Path.GetDirectoryName(historyPath)
                    ?? throw new InvalidOperationException(
                        "CppPilot could not determine its history directory.");
                Directory.CreateDirectory(directory);
                var json = JsonConvert.SerializeObject(history, Formatting.Indented);
                temporaryPath = historyPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temporaryPath, json);
                if (File.Exists(historyPath))
                {
                    File.Replace(temporaryPath, historyPath, BackupPath, true);
                }
                else
                {
                    File.Move(temporaryPath, historyPath);
                    File.Copy(historyPath, BackupPath, true);
                }

                temporaryPath = null;
                CleanUpOrphanedChatImages(history);
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not save chat history.", exception);
            }
            finally
            {
                if (temporaryPath != null)
                {
                    TryDelete(temporaryPath);
                }
            }
        }

        public void Clear()
        {
            TryDelete(historyPath);
            TryDelete(BackupPath);
            try
            {
                if (Directory.Exists(imageDirectory))
                {
                    Directory.Delete(imageDirectory, recursive: true);
                }
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException)
            {
                CppPilotLog.Error("CppPilot could not clear chat images.", exception);
            }
        }

        private static bool TryLoad(
            string path,
            out List<ChatConversation> conversations)
        {
            conversations = new List<ChatConversation>();
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                if (new FileInfo(path).Length > MaximumHistoryFileBytes)
                {
                    CppPilotLog.Info(
                        "CppPilot ignored an oversized chat history file: " + path);
                    return false;
                }

                var history = JsonConvert.DeserializeObject<List<ChatConversation>>(
                    File.ReadAllText(path));
                conversations = (history ?? new List<ChatConversation>())
                    .Where(IsValid)
                    .Select(Normalize)
                    .OrderByDescending(conversation => conversation.UpdatedUtc)
                    .Take(MaximumConversations)
                    .ToList();
                return true;
            }
            catch (Exception exception) when (
                exception is JsonException
                || exception is IOException
                || exception is UnauthorizedAccessException
                || exception is NotSupportedException)
            {
                CppPilotLog.Error("CppPilot could not read chat history: " + path, exception);
                return false;
            }
        }

        private void CleanUpOrphanedChatImages(
            IEnumerable<ChatConversation> conversations)
        {
            try
            {
                if (!Directory.Exists(imageDirectory))
                {
                    return;
                }

                var referencedImages = new HashSet<string>(
                    conversations
                        .SelectMany(conversation => conversation.Messages)
                        .SelectMany(message => message.ImagePaths)
                        .Where(path => !string.IsNullOrWhiteSpace(path))
                        .Select(Path.GetFullPath),
                    StringComparer.OrdinalIgnoreCase);
                foreach (var imagePath in Directory.EnumerateFiles(imageDirectory))
                {
                    if (!referencedImages.Contains(Path.GetFullPath(imagePath))
                        && File.GetLastWriteTimeUtc(imagePath) < DateTime.UtcNow.AddDays(-1))
                    {
                        TryDelete(imagePath);
                    }
                }
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not clean up chat images.", exception);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not delete temporary data: " + path, exception);
            }
        }

        private static bool IsValid(ChatConversation conversation)
        {
            return conversation != null
                && !string.IsNullOrWhiteSpace(conversation.Id)
                && !string.IsNullOrWhiteSpace(conversation.WorkingDirectory);
        }

        private static ChatConversation Normalize(ChatConversation conversation)
        {
            conversation.Provider = AgentCliProvider.Normalize(conversation.Provider);
            conversation.Title = string.IsNullOrWhiteSpace(conversation.Title)
                ? "New conversation"
                : conversation.Title;
            conversation.Messages = conversation.Messages
                ?? new List<ChatHistoryMessage>();
            foreach (var message in conversation.Messages)
            {
                message.Author = message.Author ?? string.Empty;
                message.Text = message.Text ?? string.Empty;
                message.ImagePaths = message.ImagePaths ?? new List<string>();
                message.FilePaths = message.FilePaths ?? new List<string>();
            }

            var characters = conversation.Messages.Sum(
                message => message.Text?.Length ?? 0);
            while (conversation.Messages.Count > MaximumMessagesPerConversation
                || (conversation.Messages.Count > 1
                    && characters > MaximumConversationCharacters))
            {
                characters -= conversation.Messages[0].Text?.Length ?? 0;
                conversation.Messages.RemoveAt(0);
            }

            return conversation;
        }
    }
}

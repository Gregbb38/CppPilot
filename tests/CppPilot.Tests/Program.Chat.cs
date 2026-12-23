using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Documents;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void ChatAutoScrollRespectsReaderPosition()
        {
            Assert(CppPilotToolWindowControl.IsNearBottom(960, 1000),
                "Chat did not remain pinned within the bottom tolerance.");
            Assert(!CppPilotToolWindowControl.IsNearBottom(700, 1000),
                "Chat would pull a reader back to the bottom after scrolling upward.");
            Assert(CppPilotToolWindowControl.IsNearBottom(0, 0),
                "An unscrollable chat viewport was not treated as being at the bottom.");
            Assert(!CppPilotToolWindowControl.IsNearBottom(double.NaN, 1000),
                "An invalid viewport position enabled automatic scrolling.");
            Assert(CppPilotToolWindowControl.ShouldScrollChatToEnd(false, false),
                "Opening another conversation did not reveal its newest message.");
            Assert(CppPilotToolWindowControl.ShouldScrollChatToEnd(true, true),
                "A reader already at the bottom was not kept with the live chat.");
            Assert(!CppPilotToolWindowControl.ShouldScrollChatToEnd(true, false),
                "Refreshing the active conversation pulled the reader away from their position.");
        }

        private static void ChatCodeLinksNavigateWithoutBringingTranscriptIntoView()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("Inspect src/Widget.cpp:42:7");
                var section = control.ResultDocument.Document.Blocks.OfType<Section>()
                    .Single(block => block.Blocks.OfType<Paragraph>()
                        .Any(paragraph => paragraph.Inlines.OfType<Hyperlink>().Any()));
                var link = section.Blocks.OfType<Paragraph>()
                    .SelectMany(paragraph => paragraph.Inlines.OfType<Hyperlink>()).Single();
                BuildDiagnostic? opened = null;
                control.OpenDiagnosticRequested = diagnostic =>
                {
                    opened = diagnostic;
                    return Task.CompletedTask;
                };
                var click = new System.Windows.RoutedEventArgs(Hyperlink.ClickEvent, link);
                link.RaiseEvent(click);
                Assert(opened != null && opened.FilePath == "src/Widget.cpp"
                        && opened.Line == 42 && opened.Column == 7 && click.Handled,
                    "Clicking a chat code link did not open the requested source location.");

                bool? bringIntoViewHandled = null;
                control.AddHandler(System.Windows.FrameworkElement.RequestBringIntoViewEvent,
                    new System.Windows.RequestBringIntoViewEventHandler((_, e) =>
                        bringIntoViewHandled = e.Handled), handledEventsToo: true);
                control.ResultDocument.BringIntoView();
                Assert(bringIntoViewHandled == true,
                    "Focusing the chat transcript can still scroll the outer viewport to its top.");
            });
        }

        private static void ChatMarkdownLinksShowTheirTextAndOpen()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("Changed [App.vcxproj](/D:/repo/App/App.vcxproj), "
                    + "[`main.cpp`](D:/repo/main.cpp:12), [Core](file:///D:/repo/Core.cpp#L4) "
                    + "and [the guide](https://example.com/guide); [ask](mailto:a@example.com).");
                var paragraph = control.ResultDocument.Document.Blocks.OfType<Section>()
                    .SelectMany(section => section.Blocks.OfType<Paragraph>())
                    .Single(block => block.Inlines.OfType<Hyperlink>().Any());
                var text = new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text;
                Assert(!text.Contains("](") && text.Contains("main.cpp") && text.Contains(" ask."),
                    "A Markdown link of an AI answer was shown as raw text: " + text);

                var links = paragraph.Inlines.OfType<Hyperlink>().ToArray();
                Assert(links.Select(link => new TextRange(link.ContentStart, link.ContentEnd).Text)
                        .SequenceEqual(new[] { "App.vcxproj", "main.cpp", "Core", "the guide" }),
                    "Markdown links did not keep their text.");
                var opened = new List<BuildDiagnostic>();
                control.OpenDiagnosticRequested = diagnostic =>
                {
                    opened.Add(diagnostic);
                    return Task.CompletedTask;
                };
                foreach (var link in links.Take(3))
                {
                    link.RaiseEvent(new System.Windows.RoutedEventArgs(Hyperlink.ClickEvent, link));
                }
                Assert(opened.Count == 3
                        && opened[0].FilePath == "D:/repo/App/App.vcxproj" && opened[0].Line == 1
                        && opened[1].FilePath == "D:/repo/main.cpp" && opened[1].Line == 12
                        && opened[2].FilePath == "D:/repo/Core.cpp" && opened[2].Line == 4,
                    "A Markdown link to a file did not open that file at its line.");
                Assert(links[3].ToolTip as string == "https://example.com/guide",
                    "A Markdown link to a web page did not keep its address.");
            });
        }

        private static void ChatFileDropCoversEntireChat()
        {
            var root = FindRepositoryRoot();
            var document = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var control = document.Root
                ?? throw new InvalidOperationException("The CppPilot tool window XAML has no root.");
            AssertEqual("True", control.Attribute("AllowDrop")?.Value ?? string.Empty,
                "The full chat surface does not accept dropped files.");
            AssertEqual(
                "ChatSurface_PreviewDrop",
                control.Attribute("PreviewDrop")?.Value ?? string.Empty,
                "A child control can still consume file drops before CppPilot receives them.");
            var composer = document.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "ChatComposerPanel"));
            AssertEqual("True", composer.Attribute("AllowDrop")?.Value ?? string.Empty,
                "The chat composer is no longer registered as a native WPF drop target.");

            var source = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml.cs"));
            Assert(source.Contains("ChatDroppedFiles.HasFileData(e.Data)")
                    && source.Contains("AddDroppedAttachments(e.Data)"),
                "Dropped files are not routed through the shared attachment validation.");
        }

        private static void ChatFileDropAttachesTextAndImages()
        {
            var directory = CreateTestDirectory();
            try
            {
                var sourcePath = Path.Combine(directory, "Widget.cpp");
                var imagePath = Path.Combine(directory, "diagram.png");
                File.WriteAllText(sourcePath, "int answer = 42;");
                File.WriteAllBytes(imagePath, new byte[] { 137, 80, 78, 71 });

                RunOnStaThread(() =>
                {
                    var conversation = new ChatConversation
                    {
                        WorkingDirectory = directory
                    };
                    var control = new CppPilotToolWindowControl();
                    control.ShowChat(conversation, new[] { conversation });
                    var data = new System.Windows.DataObject();
                    data.SetData(
                        System.Windows.DataFormats.FileDrop,
                        new[] { sourcePath, imagePath });

                    control.AddDroppedAttachments(data);

                    Assert(control.PendingAttachmentsText.Text.Contains("Widget.cpp")
                            && control.PendingAttachmentsText.Text.Contains("diagram.png"),
                        "Dropping a source file and an image did not attach both files.");
                    Assert(control.SendChatButton.IsEnabled,
                        "Dropped files did not enable sending the chat message.");
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatFileDropIgnoresUnsupportedPayloads()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunOnStaThread(() =>
                {
                    var missingPath = Path.Combine(directory, "missing.cpp");
                    var fileDrop = new System.Windows.DataObject();
                    fileDrop.SetData(
                        System.Windows.DataFormats.FileDrop,
                        new[] { directory, missingPath });
                    Assert(!CppPilotToolWindowControl
                            .GetDroppedAttachmentPaths(fileDrop)
                            .Any(),
                        "A directory or missing path was treated as a chat file.");

                    var textDrop = new System.Windows.DataObject();
                    textDrop.SetData(System.Windows.DataFormats.Text, "not a file");
                    Assert(!CppPilotToolWindowControl
                            .GetDroppedAttachmentPaths(textDrop)
                            .Any(),
                        "Plain dragged text was treated as a file attachment.");
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatFileDropReadsVisualStudioProjectItems()
        {
            var directory = CreateTestDirectory();
            try
            {
                var sourcePath = Path.Combine(directory, "Widget.cpp");
                var secondPath = Path.Combine(directory, "Deuxième.cpp");
                File.WriteAllText(sourcePath, "int answer = 42;");
                File.WriteAllText(secondPath, "int second = 2;");
                RunOnStaThread(() =>
                {
                    foreach (var format in new[] { "CF_VSSTGPROJECTITEMS", "CF_VSREFPROJECTITEMS" })
                    {
                        foreach (var unicode in new[] { true, false })
                        {
                            var encoding = unicode ? System.Text.Encoding.Unicode : System.Text.Encoding.Default;
                            using (var stream = new MemoryStream())
                            {
                                using (var writer = new BinaryWriter(stream, encoding, leaveOpen: true))
                                {
                                    writer.Write(20u); // DROPFILES string offset.
                                    writer.Write(0); // Point X.
                                    writer.Write(0); // Point Y.
                                    writer.Write(0); // Non-client flag.
                                    writer.Write(unicode ? 1 : 0);
                                    writer.Write(encoding.GetBytes("first-reference\0second-reference\0missing-reference\0\0"));
                                }

                                var data = new System.Windows.DataObject();
                                data.SetData(format, stream);
                                Assert(ChatDroppedFiles.HasFileData(data),
                                    "A Visual Studio project file drop was not recognized.");
                                var paths = ChatDroppedFiles.GetPaths(data, reference =>
                                    reference == "first-reference" ? sourcePath
                                        : reference == "second-reference" ? secondPath : null);
                                Assert(paths.Count == 2 && paths.Contains(sourcePath) && paths.Contains(secondPath),
                                    "Project references were not resolved to existing file paths.");
                                AssertEqual(stream.Length.ToString(), stream.Position.ToString(),
                                    "Reading a project file drop changed the shared stream position.");
                            }
                        }

                        var malformed = new System.Windows.DataObject();
                        malformed.SetData(format, new MemoryStream(new byte[20]));
                        Assert(!ChatDroppedFiles.GetPaths(malformed, _ => sourcePath).Any(),
                            "An invalid DROPFILES header was accepted.");
                    }
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatPastePreservesTextAndAttachesFilesAndImages()
        {
            var directory = CreateTestDirectory();
            try
            {
                var sourcePath = Path.Combine(directory, "Widget.cpp");
                var binaryPath = Path.Combine(directory, "binary.dat");
                File.WriteAllText(sourcePath, "int answer = 42;");
                File.WriteAllBytes(binaryPath, new byte[] { 0, 1, 2, 3 });
                RunOnStaThread(() =>
                {
                    var conversation = new ChatConversation { WorkingDirectory = directory };
                    var control = new CppPilotToolWindowControl();
                    control.ShowChat(conversation, new[] { conversation });
                    control.ChatInput.Text = "Existing prompt";
                    var text = new System.Windows.DataObject();
                    text.SetData(System.Windows.DataFormats.UnicodeText, "int value = 10;\nNext line");
                    Assert(!control.TryPasteChatAttachments(text, directory),
                        "Plain text paste was intercepted as an attachment.");
                    var officeCopy = new System.Windows.DataObject();
                    officeCopy.SetData(System.Windows.DataFormats.UnicodeText, "Total 42");
                    officeCopy.SetData(System.Windows.DataFormats.Bitmap, System.Windows.Media.Imaging.BitmapSource.Create(
                        2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[16], 8));
                    Assert(!control.TryPasteChatAttachments(officeCopy, directory)
                            && Directory.GetFiles(directory, "clipboard-*.png").Length == 0,
                        "A copy with text and its picture was pasted as an image instead of text.");
                    var file = new System.Windows.DataObject();
                    file.SetData(System.Windows.DataFormats.FileDrop, new[] { sourcePath });
                    Assert(control.TryPasteChatAttachments(file, directory)
                            && control.PendingAttachmentsText.Text.Contains("Widget.cpp")
                            && control.ChatInput.Text == "Existing prompt",
                        "Pasting a file did not attach it while preserving the prompt.");
                    control.TryPasteChatAttachments(file, directory);
                    AssertEqual("1", (control.PendingAttachmentsText.Text.Split(
                        new[] { "Widget.cpp" }, StringSplitOptions.None).Length - 1).ToString(),
                        "Pasting the same file twice duplicated its attachment.");

                    var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(
                        2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32,
                        null, new byte[16], 8);
                    var image = new System.Windows.DataObject();
                    image.SetData(System.Windows.DataFormats.Bitmap, bitmap);
                    Assert(control.TryPasteChatAttachments(image, directory),
                        "Pasting an image was not handled.");
                    var imagePath = Directory.GetFiles(directory, "clipboard-*.png").Single();
                    using (var stream = File.OpenRead(imagePath))
                    {
                        var decoded = System.Windows.Media.Imaging.BitmapFrame.Create(stream);
                        Assert(decoded.PixelWidth == 2 && decoded.PixelHeight == 2
                                && control.PendingAttachmentsText.Text.Contains(Path.GetFileName(imagePath)),
                            "The pasted image was not saved as a valid PNG attachment.");
                    }

                    var binary = new System.Windows.DataObject();
                    binary.SetData(System.Windows.DataFormats.FileDrop, new[] { binaryPath });
                    Assert(control.TryPasteChatAttachments(binary, directory)
                            && control.PendingAttachmentsText.Text.Contains("binary files"),
                        "Unsupported binary paste did not display the attachment rejection.");
                    typeof(CppPilotToolWindowControl).GetMethod("SetChatBusy",
                        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, new object[] { true });
                    Assert(!control.TryPasteChatAttachments(file, directory),
                        "A busy chat accepted a pasted attachment.");
                });
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ClearingChatAttachmentsPreservesReaderPosition()
        {
            var source = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml.cs"));
            var handler = source.IndexOf(
                "private void ClearAttachmentsButton_Click",
                StringComparison.Ordinal);
            var nextHandler = source.IndexOf(
                "private void UpdatePendingAttachments",
                handler,
                StringComparison.Ordinal);
            Assert(handler >= 0 && nextHandler > handler,
                "The clear-attachments handler could not be inspected.");
            var body = source.Substring(handler, nextHandler - handler);
            Assert(body.Contains("var preservedOffset = PageScrollViewer.VerticalOffset")
                    && body.Contains("ChatInput.Focus()")
                    && body.Contains("preservedOffset: preservedOffset"),
                "Clearing chat attachments can still move focus and scroll to the transcript start.");
        }

        private static void ChatHistoryRecoversFromBackup()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var store = new ChatHistoryStore(historyPath);
                store.Save(new[]
                {
                    new ChatConversation
                    {
                        Title = "Recovered conversation",
                        WorkingDirectory = directory
                    }
                });
                File.WriteAllText(historyPath, "{not valid json");

                var recovered = store.Load();
                AssertEqual(
                    "Recovered conversation",
                    recovered.Single().Title,
                    "Chat history was not recovered from its backup.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void ChatHistoryIsBounded()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var conversation = new ChatConversation
                {
                    Title = "Large conversation",
                    WorkingDirectory = directory,
                    Messages = Enumerable.Range(0, 220)
                        .Select(index => new ChatHistoryMessage
                        {
                            Author = index % 2 == 0 ? "You" : "Codex",
                            Text = new string('x', 12_000)
                        })
                        .ToList()
                };
                var store = new ChatHistoryStore(historyPath);
                store.Save(new[] { conversation });

                var loaded = store.Load().Single();
                Assert(loaded.Messages.Count <= 200,
                    "Chat history retained too many messages.");
                Assert(loaded.Messages.Sum(message => message.Text.Length) <= 2_000_000,
                    "Chat history retained too much message text.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void ChatHistoryCanBeCleared()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var store = new ChatHistoryStore(historyPath);
                store.Save(new[]
                {
                    new ChatConversation
                    {
                        Title = "Delete me",
                        WorkingDirectory = directory
                    }
                });
                store.Clear();
                AssertEqual("0", store.Load().Count.ToString(),
                    "Clearing local chat history left a conversation behind.");
                Assert(!File.Exists(historyPath) && !File.Exists(historyPath + ".bak"),
                    "Clearing local chat history left data files behind.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void AttachedTextFileIsAddedToThePrompt()
        {
            var directory = CreateTestDirectory();
            try
            {
                var sourceDirectory = Path.Combine(directory, "src");
                Directory.CreateDirectory(sourceDirectory);
                var filePath = Path.Combine(sourceDirectory, "build.log");
                File.WriteAllText(filePath, "compiler detail C2143");

                var prompt = ChatFileAttachments.AddToPrompt(
                    "Explain this failure.",
                    new[] { filePath },
                    directory);

                Assert(prompt.Contains("compiler detail C2143"),
                    "The attached file content was not added to the Codex prompt.");
                Assert(prompt.Contains(Path.Combine("src", "build.log")),
                    "A workspace-relative attachment name was not preserved.");
                Assert(!prompt.Contains(directory),
                    "The absolute workspace path leaked into the attachment prompt.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void BinaryChatFileIsRejected()
        {
            var directory = CreateTestDirectory();
            try
            {
                var filePath = Path.Combine(directory, "sample.bin");
                File.WriteAllBytes(filePath, new byte[] { 1, 0, 2, 0, 3 });

                Assert(!ChatFileAttachments.CanAttach(filePath, out var reason),
                    "A binary file was accepted as chat text.");
                Assert(reason.Contains("binary"),
                    "The binary-file rejection was not actionable.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatFileTotalSizeIsBounded()
        {
            var directory = CreateTestDirectory();
            try
            {
                var paths = Enumerable.Range(0, 3)
                    .Select(index => Path.Combine(directory, "part-" + index + ".txt"))
                    .ToArray();
                foreach (var path in paths)
                {
                    File.WriteAllText(path, new string('x', 400_000));
                }

                try
                {
                    ChatFileAttachments.AddToPrompt("Inspect", paths, directory);
                    throw new InvalidOperationException(
                        "Attachments exceeding the total size limit were accepted.");
                }
                catch (InvalidOperationException exception)
                {
                    Assert(exception.Message.Contains("1 MB"),
                        "The total-size rejection was not actionable.");
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void AttachedFilePathsSurviveHistoryRoundTrip()
        {
            var directory = CreateTestDirectory();
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var attachmentPath = Path.Combine(directory, "diagnostic.log");
                new ChatHistoryStore(historyPath).Save(new[]
                {
                    new ChatConversation
                    {
                        WorkingDirectory = directory,
                        Messages = new List<ChatHistoryMessage>
                        {
                            new ChatHistoryMessage
                            {
                                Author = "You",
                                Text = "Inspect this file",
                                FilePaths = new List<string> { attachmentPath }
                            }
                        }
                    }
                });

                var loadedPath = new ChatHistoryStore(historyPath)
                    .Load()
                    .Single()
                    .Messages
                    .Single()
                    .FilePaths
                    .Single();
                AssertEqual(attachmentPath, loadedPath,
                    "An attached file path was lost from chat history.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void TranscriptWindowKeepsNewestMessagesInOrder()
        {
            var messages = Enumerable.Range(1, 5)
                .Select(index => new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = "message-" + index
                })
                .ToArray();

            var selected = ChatTranscriptWindow.SelectRecent(
                messages,
                maximumMessages: 3,
                maximumCharacters: 1000,
                maximumCharactersPerMessage: 1000,
                out var omitted);

            AssertEqual("2", omitted.ToString(),
                "The transcript did not report its omitted messages.");
            AssertEqual(
                "message-3,message-4,message-5",
                string.Join(",", selected.Select(message => message.Text)),
                "The transcript did not retain the newest messages in display order.");
        }

        private static void TranscriptWindowHonorsCharacterBudget()
        {
            var messages = new[]
            {
                new ChatHistoryMessage { Text = new string('a', 6) },
                new ChatHistoryMessage { Text = new string('b', 6) },
                new ChatHistoryMessage { Text = new string('c', 6) }
            };

            var selected = ChatTranscriptWindow.SelectRecent(
                messages,
                maximumMessages: 10,
                maximumCharacters: 12,
                maximumCharactersPerMessage: 100,
                out var omitted);

            AssertEqual("1", omitted.ToString(),
                "The character budget did not omit the oldest message.");
            AssertEqual("2", selected.Count.ToString(),
                "The character budget retained too many messages.");
        }

        private static void TranscriptWindowAlwaysKeepsTheNewestMessage()
        {
            var newest = new ChatHistoryMessage { Text = new string('x', 100) };
            var selected = ChatTranscriptWindow.SelectRecent(
                new[] { newest },
                maximumMessages: 10,
                maximumCharacters: 10,
                maximumCharactersPerMessage: 100,
                out var omitted);

            AssertEqual("0", omitted.ToString(),
                "A single oversized response was hidden completely.");
            Assert(ReferenceEquals(newest, selected.Single()),
                "The newest response was not retained.");
        }

        private static void ChatActivityPrecedesTheFinalResponse()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("Initial question");
                control.AppendActivity("TRACE: inspecting workspace");
                AppendChatMessage(control, new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = "FINAL CONCLUSION"
                });

                var text = ReadDocumentText(control);
                var question = text.IndexOf("Initial question", StringComparison.Ordinal);
                var trace = text.IndexOf(
                    "TRACE: inspecting workspace",
                    StringComparison.Ordinal);
                var conclusion = text.IndexOf("FINAL CONCLUSION", StringComparison.Ordinal);
                Assert(question >= 0 && question < trace && trace < conclusion,
                    "Chat output was not rendered as question, activity, then conclusion.");
            });
        }

        private static void ReopeningLongChatDoesNotReuseDetachedSections()
        {
            RunOnStaThread(() =>
            {
                var messages = Enumerable.Range(1, 45)
                    .Select(index => new ChatHistoryMessage
                    {
                        Author = index % 2 == 0 ? "You" : "Codex",
                        Text = "message-" + index
                    })
                    .ToList();
                var first = new ChatConversation
                {
                    WorkingDirectory = Environment.CurrentDirectory,
                    Messages = messages
                };
                var second = new ChatConversation
                {
                    WorkingDirectory = Environment.CurrentDirectory,
                    Messages = messages.Select(CloneTestMessage).ToList()
                };
                var control = new CppPilotToolWindowControl();

                control.ShowChat(first, new[] { first, second });
                control.ShowChat(second, new[] { first, second });

                var text = ReadDocumentText(control);
                Assert(text.Contains("earlier message(s) are hidden"),
                    "The reopened bounded transcript lost its omission notice.");
                Assert(text.Contains("message-45"),
                    "The reopened transcript lost its newest message.");
            });
        }

        private static ChatHistoryMessage CloneTestMessage(ChatHistoryMessage message)
        {
            return new ChatHistoryMessage
            {
                Author = message.Author,
                Text = message.Text
            };
        }

        private static void ActivityTrimmingPreservesChatMessages()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("KEEP USER MESSAGE");
                control.AppendActivity("REMOVE TRACE " + new string('x', 50_100));
                AppendChatMessage(control, new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = "KEEP FINAL RESPONSE"
                });

                var text = ReadDocumentText(control);
                Assert(text.Contains("AI Chat"),
                    "Activity trimming removed the chat header.");
                Assert(text.Contains("KEEP USER MESSAGE"),
                    "Activity trimming removed a user message.");
                Assert(text.Contains("KEEP FINAL RESPONSE"),
                    "Activity trimming removed the final response.");
                Assert(!text.Contains("REMOVE TRACE"),
                    "An activity line above the rendering limit was not trimmed.");
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner has no UI synchronization context.")]
        private static void PersistenceWorkRunsOffTheCallingThread()
        {
            var callingThread = Thread.CurrentThread.ManagedThreadId;
            var persistenceThread = callingThread;
            new BackgroundPersistenceQueue()
                .RunAsync(() => persistenceThread = Thread.CurrentThread.ManagedThreadId)
                .GetAwaiter()
                .GetResult();

            Assert(callingThread != persistenceThread,
                "Persistence work ran on the calling thread.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner has no UI synchronization context.")]
        private static void PersistenceWorkIsSerialized()
        {
            var queue = new BackgroundPersistenceQueue();
            using (var firstStarted = new ManualResetEventSlim())
            using (var releaseFirst = new ManualResetEventSlim())
            using (var secondStarted = new ManualResetEventSlim())
            {
                var first = queue.RunAsync(() =>
                {
                    firstStarted.Set();
                    releaseFirst.Wait();
                });
                Assert(firstStarted.Wait(TimeSpan.FromSeconds(2)),
                    "The first persistence operation did not start.");

                var second = queue.RunAsync(() => secondStarted.Set());
                Assert(!secondStarted.Wait(TimeSpan.FromMilliseconds(200)),
                    "Two persistence operations ran concurrently.");

                releaseFirst.Set();
                Task.WhenAll(first, second).GetAwaiter().GetResult();
                Assert(secondStarted.IsSet,
                    "The queued persistence operation did not run.");
            }
        }

        private static void LegacyChatHistorySurvivesUpgrade()
        {
            var directory = CreateTestDirectory();
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                File.WriteAllText(
                    historyPath,
                    "[{\"Id\":\"legacy-id\",\"Title\":\"Existing chat\","
                        + "\"WorkingDirectory\":\"C:\\\\legacy\","
                        + "\"UpdatedUtc\":\"2026-07-01T12:00:00Z\","
                        + "\"Messages\":[{\"Author\":\"You\",\"Text\":\"Keep me\"}]}]");

                var conversation = new ChatHistoryStore(historyPath).Load().Single();
                AssertEqual("legacy-id", conversation.Id,
                    "An existing conversation ID changed during upgrade.");
                AssertEqual("Keep me", conversation.Messages.Single().Text,
                    "An existing message was lost during upgrade.");
                Assert(conversation.Messages.Single().ImagePaths != null,
                    "A field added by a newer version was not initialized.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatHistoryPreservesClaudeProvider()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "history.json");
            try
            {
                var store = new ChatHistoryStore(path);
                store.Save(new[]
                {
                    new ChatConversation
                    {
                        Provider = AgentCliProvider.Claude,
                        WorkingDirectory = directory,
                        SessionId = "claude-session"
                    }
                });
                var loaded = store.Load().Single();
                AssertEqual(AgentCliProvider.Claude, loaded.Provider,
                    "Chat history lost the Claude provider marker.");
                AssertEqual("claude-session", loaded.SessionId ?? string.Empty,
                    "Chat history lost the Claude session identifier.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void NullLegacyMessageFieldsAreNormalized()
        {
            var directory = CreateTestDirectory();
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                File.WriteAllText(
                    historyPath,
                    "[{\"Id\":\"legacy-null\",\"WorkingDirectory\":\"C:\\\\legacy\","
                        + "\"Messages\":[{\"Author\":null,\"Text\":null,\"ImagePaths\":null,\"FilePaths\":null}]}]");
                var message = new ChatHistoryStore(historyPath)
                    .Load()
                    .Single()
                    .Messages
                    .Single();
                AssertEqual(string.Empty, message.Author,
                    "A null legacy author was not normalized.");
                AssertEqual(string.Empty, message.Text,
                    "A null legacy message was not normalized.");
                Assert(message.ImagePaths != null && message.ImagePaths.Count == 0,
                    "A null legacy image list was not normalized.");
                Assert(message.FilePaths != null && message.FilePaths.Count == 0,
                    "A null legacy file list was not normalized.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatNavigationRemainsVisibleWhileScrolling()
        {
            var root = FindRepositoryRoot();
            var xaml = XDocument.Load(Path.Combine(
                root, "src", "CppPilot", "CppPilotToolWindowControl.xaml"));
            XElement Find(string name) => xaml.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name" && attribute.Value == name));

            var toolbar = Find("ChatHistoryPanel");
            var viewport = Find("PageScrollViewer");
            var actionBar = Find("ActionBar");
            Assert(!toolbar.Ancestors().Contains(viewport),
                "Chat navigation scrolls away with the transcript.");
            Assert(ReferenceEquals(toolbar.Parent, viewport.Parent)
                    && ReferenceEquals(toolbar.Parent, actionBar.Parent),
                "Chat navigation and the action bar should frame the scroll viewport.");
            AssertEqual("0", toolbar.Attribute("Grid.Row")?.Value ?? string.Empty,
                "Chat navigation is no longer above the scroll viewport.");
            AssertEqual("1", viewport.Attribute("Grid.Row")?.Value ?? string.Empty,
                "The chat viewport is no longer between the fixed bars.");
            var workingPanel = Find("ChatWorkingPanel");
            Assert(ReferenceEquals(workingPanel.Parent, viewport.Parent),
                "The working banner scrolls away with the transcript.");
            AssertEqual("2", workingPanel.Attribute("Grid.Row")?.Value ?? string.Empty,
                "The working banner is no longer right below the scroll viewport.");
            AssertEqual("3", actionBar.Attribute("Grid.Row")?.Value ?? string.Empty,
                "The action bar is no longer below the scroll viewport.");
            foreach (var name in new[]
            {
                "ChatHomeButton", "NewChatButton", "DeleteChatButton", "ChatHistoryCombo"
            })
            {
                Assert(Find(name).Ancestors().Contains(toolbar),
                    name + " is no longer in the fixed chat toolbar.");
            }

            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                var conversation = new ChatConversation();
                control.ShowChat(conversation, new[] { conversation });
                AssertEqual(System.Windows.Visibility.Visible.ToString(),
                    control.ChatHistoryPanel.Visibility.ToString(),
                    "The fixed chat toolbar is hidden while chatting.");
                AssertEqual(System.Windows.Visibility.Collapsed.ToString(),
                    control.OperationHomeButton.Visibility.ToString(),
                    "Chat displays a duplicate Home button in the scrolling header.");
            });
        }

        private static CppPilotToolWindowControl CreateChatControl(string userMessage)
        {
            var conversation = new ChatConversation
            {
                WorkingDirectory = Environment.CurrentDirectory,
                Messages = new List<ChatHistoryMessage>
                {
                    new ChatHistoryMessage
                    {
                        Author = "You",
                        Text = userMessage
                    }
                }
            };
            var control = new CppPilotToolWindowControl();
            control.ShowChat(conversation, new[] { conversation });
            return control;
        }

        private static void AppendChatMessage(
            CppPilotToolWindowControl control,
            ChatHistoryMessage message)
        {
            var method = typeof(CppPilotToolWindowControl).GetMethod(
                "AppendChatMessageIncrementally",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException(
                    "The incremental chat renderer was not found.");
            method.Invoke(control, new object[] { message });
        }

        private static string ReadDocumentText(CppPilotToolWindowControl control)
        {
            return new TextRange(
                control.ResultDocument.Document.ContentStart,
                control.ResultDocument.Document.ContentEnd).Text;
        }
    }
}

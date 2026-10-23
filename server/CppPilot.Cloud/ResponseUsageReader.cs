using System.Text;
using System.Text.Json;

namespace CppPilot.Cloud;

// Finds the token usage in a Responses API answer while it is relayed to the client, without
// keeping the answer: a streamed answer reports it in its final event, a plain JSON answer at
// its root.
public sealed class ResponseUsageReader
{
    private const int MaximumLineCharacters = 8 * 1024 * 1024;
    private readonly Decoder decoder = Encoding.UTF8.GetDecoder();
    private readonly StringBuilder line = new();
    private readonly StringBuilder? body;
    private bool lineTooLong;

    public ResponseUsageReader(bool streamed)
    {
        body = streamed ? null : new StringBuilder();
    }

    public TokenUsage? Usage { get; private set; }

    public void Append(ReadOnlySpan<byte> bytes)
    {
        var characters = new char[decoder.GetCharCount(bytes, flush: false)];
        decoder.GetChars(bytes, characters, flush: false);
        if (body != null)
        {
            if (body.Length + characters.Length <= MaximumLineCharacters)
            {
                body.Append(characters);
            }
            return;
        }

        foreach (var character in characters)
        {
            if (character == '\n')
            {
                if (!lineTooLong)
                {
                    ReadEventLine(line.ToString().TrimEnd('\r'));
                }
                line.Clear();
                lineTooLong = false;
            }
            else if (line.Length < MaximumLineCharacters)
            {
                line.Append(character);
            }
            else
            {
                lineTooLong = true;
            }
        }
    }

    public void Complete()
    {
        if (body != null)
        {
            Usage = ReadUsage(body.ToString(), "usage") ?? Usage;
        }
        else if (line.Length > 0 && !lineTooLong)
        {
            ReadEventLine(line.ToString());
        }
    }

    private void ReadEventLine(string text)
    {
        if (!text.StartsWith("data:", StringComparison.Ordinal)
            || !text.Contains("\"usage\"", StringComparison.Ordinal))
        {
            return;
        }
        Usage = ReadUsage(text.Substring(5).Trim(), "response") ?? Usage;
    }

    private static TokenUsage? ReadUsage(string json, string container)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            if (container == "response")
            {
                if (!root.TryGetProperty("response", out root) || root.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }
            }
            if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            var cached = usage.TryGetProperty("input_tokens_details", out var details)
                && details.ValueKind == JsonValueKind.Object
                && details.TryGetProperty("cached_tokens", out var cachedTokens)
                    ? cachedTokens.GetInt64()
                    : 0;
            return new TokenUsage(
                usage.GetProperty("input_tokens").GetInt64(),
                cached,
                usage.GetProperty("output_tokens").GetInt64());
        }
        catch (Exception exception) when (
            exception is JsonException || exception is InvalidOperationException
            || exception is KeyNotFoundException || exception is FormatException)
        {
            return null;
        }
    }
}

using System.Text;
using CppPilot.Cloud;

namespace CppPilot.Cloud.Tests;

public class ResponseUsageReaderTests
{
    private const string Usage =
        "{\"input_tokens\":1200,\"input_tokens_details\":{\"cached_tokens\":200},\"output_tokens\":300}";

    [Fact]
    public void ReadsTheFinalEventOfAStreamSplitAnywhere()
    {
        var stream = "event: response.created\ndata: {\"type\":\"response.created\",\"response\":{\"id\":\"r\"}}\n\n"
            + "event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"id\":\"r\",\"usage\":"
            + Usage + "}}\n\n";
        var bytes = Encoding.UTF8.GetBytes(stream);
        for (var split = 1; split < bytes.Length; split += 7)
        {
            var reader = new ResponseUsageReader(streamed: true);
            reader.Append(bytes.AsSpan(0, split));
            reader.Append(bytes.AsSpan(split));
            reader.Complete();
            Assert.Equal(new TokenUsage(1200, 200, 300), reader.Usage);
        }
    }

    [Fact]
    public void ReadsAPlainJsonAnswer()
    {
        var reader = new ResponseUsageReader(streamed: false);
        reader.Append(Encoding.UTF8.GetBytes("{\"id\":\"r\",\"output\":[],\"usage\":" + Usage + "}"));
        reader.Complete();
        Assert.Equal(new TokenUsage(1200, 200, 300), reader.Usage);
    }

    [Fact]
    public void ReportsNoUsageForAnInterruptedStream()
    {
        var reader = new ResponseUsageReader(streamed: true);
        reader.Append(Encoding.UTF8.GetBytes("data: {\"type\":\"response.output_text.delta\",\"delta\":\"\\\"usage\\\"\"}\n"));
        reader.Complete();
        Assert.Null(reader.Usage);
    }

    [Fact]
    public void PricesCachedInputSeparately()
    {
        var price = new ModelPrice { InputPerMillion = 2, CachedInputPerMillion = 0.2m, OutputPerMillion = 10 };
        Assert.Equal(0.00504m, price.Cost(new TokenUsage(1200, 200, 300)));
    }
}

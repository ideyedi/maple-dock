using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Tests;

/// <summary>입력과 기대값은 웹과 함께 쓰는 Fixtures/enhancement-odds.json 에 있다.</summary>
public class UsualRangeTests
{
    [Fact]
    public void 확률이_섞여도_보통_범위를_낸다()
    {
        using var samples = JsonDocument.Parse(Stub.Fixture("enhancement-odds"));
        foreach (var sample in samples.RootElement.GetProperty("ranges").EnumerateArray())
        {
            var tries = sample[0].EnumerateArray()
                .Select(item => (item[0].ValueKind == JsonValueKind.Null ? (double?)null : item[0].GetDouble(), item[1].GetInt32())).ToList();
            var expected = Read(sample[1]);
            Assert.Equal((sample.GetRawText(), expected), (sample.GetRawText(), UsualRange.Of(tries)));
            // 온 차례와 상관없다.
            Assert.Equal((sample.GetRawText(), expected), (sample.GetRawText(), UsualRange.Of(tries.AsEnumerable().Reverse())));
        }
    }

    [Fact]
    public void 양_끝이_같으면_하나만_적는다()
    {
        Assert.Equal("보통 9~23", new UsualRange(9, 23).Text);
        Assert.Equal("보통 0", new UsualRange(0, 0).Text);
    }

    internal static UsualRange? Read(JsonElement range) => range.ValueKind == JsonValueKind.Null ? null : new(range[0].GetInt32(), range[1].GetInt32());
}

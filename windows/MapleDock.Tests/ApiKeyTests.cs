using System.Text.Json;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class ApiKeyTests
{
    [Fact]
    public void 앞뒤_공백을_버리고_잘못된_값은_받지_않는다()
    {
        Assert.Equal("abc", ApiKey.Parse("  abc\r\n")?.Value);
        Assert.Null(ApiKey.Parse(" \n"));
        Assert.Null(ApiKey.Parse("a b"));
        Assert.Null(ApiKey.Parse("키"));
        Assert.NotNull(ApiKey.Parse(new string('a', 512)));
        Assert.Null(ApiKey.Parse(new string('a', 513)));
    }

    [Fact]
    public void 출력해도_값이_드러나지_않는다()
    {
        var key = ApiKey.Parse("super-secret")!;
        Assert.DoesNotContain("super-secret", $"{key} {JsonSerializer.Serialize(key)} {new { key }}");
    }
}

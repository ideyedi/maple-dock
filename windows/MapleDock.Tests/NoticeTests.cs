using System.Text.Json;

namespace MapleDock.Tests;

public class NoticeTests
{
    /// <summary>빌드에만 쓰거나, 같은 것이 .NET 에 들어 있어 배포 파일에는 들지 않는 패키지.</summary>
    private static readonly string[] NotShipped = ["Avalonia.BuildServices", "System.IO.Pipelines", "System.Memory"];

    [Theory]
    [InlineData("App.packages.lock.json")]
    [InlineData("App.packages.aot.lock.json")]
    [InlineData("Core.packages.lock.json")]
    [InlineData("Core.packages.aot.lock.json")]
    public void 함께_배포하는_패키지는_모두_고지에_같은_버전으로_있다(string lockFile)
    {
        var listed = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"))
            .Select(line => line.Split(" | "))
            .Where(cells => cells.Length == 3)
            .SelectMany(cells => cells[0].Split(", ").Select(name => (Name: name, Version: cells[1])))
            .ToArray();
        using var locked = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Locks", lockFile)));
        var packages = locked.RootElement.GetProperty("dependencies").EnumerateObject()
            .SelectMany(target => target.Value.EnumerateObject())
            .Where(package => package.Value.GetProperty("type").GetString() != "Project" && !NotShipped.Contains(package.Name))
            .Select(package => (package.Name, Version: package.Value.GetProperty("resolved").GetString()!))
            .Distinct()
            .ToArray();

        Assert.NotEmpty(packages);
        var missing = packages.Where(package => VersionOf(package.Name) != package.Version).ToArray();
        Assert.Empty(missing);

        // 이름이 그대로 적혀 있으면 그것을, 아니면 "이름.*" 줄을 따른다.
        string? VersionOf(string name) =>
            listed.FirstOrDefault(entry => entry.Name == name).Version
            ?? listed.FirstOrDefault(entry => entry.Name.EndsWith(".*", StringComparison.Ordinal)
                && name.StartsWith(entry.Name[..^1], StringComparison.Ordinal)).Version;
    }
}

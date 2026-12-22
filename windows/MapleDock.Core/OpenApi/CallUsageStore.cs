using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

public sealed record DailyUsage(GameDate Day, int Count);

/// <summary>앱을 껐다 켜도 그날 쓴 횟수가 이어지게 한다.</summary>
public interface ICallUsageStore
{
    DailyUsage? Load();
    void Save(DailyUsage usage);
}

public sealed class FileCallUsageStore(string path) : ICallUsageStore
{
    // 요청마다 읽으므로 한 번 읽은 뒤에는 들고 있는다.
    private DailyUsage? cached;

    public DailyUsage? Load() => cached ??= Read();

    public void Save(DailyUsage usage)
    {
        cached = usage;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""{"day":"{{usage.Day}}","count":{{usage.Count}}}""");
    }

    private DailyUsage? Read()
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonReading.Parse(File.ReadAllBytes(path), json =>
                GameDate.Parse(json.Text("day")) is { } day ? new DailyUsage(day, (int)json.Integer("count")) : null);
        }
        catch (JsonException)
        {
            // 쓰다가 꺼져 깨진 파일은 없는 것으로 본다.
            return null;
        }
    }
}

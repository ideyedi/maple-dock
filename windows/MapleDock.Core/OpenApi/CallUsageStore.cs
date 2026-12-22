using System.Text;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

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
        // 파일에 쓰지 못해도 켜 둔 동안에는 들고 있는 값으로 센다.
        cached = usage;
        SafeFile.TryWrite(path, Encoding.UTF8.GetBytes($$"""{"day":"{{usage.Day}}","count":{{usage.Count}}}"""));
    }

    private DailyUsage? Read()
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonReading.Parse(File.ReadAllBytes(path), json =>
                GameDate.Parse(json.Text("day")) is { } day ? new DailyUsage(day, json.Integer("count")) : null);
        }
        catch (JsonException)
        {
            // 깨진 파일은 없는 것으로 본다. 잠겨서 읽지 못한 것은 덮어쓰지 않게 오류로 둔다.
            return null;
        }
    }
}

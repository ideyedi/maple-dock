using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.App.Settings;

/// <summary>앱을 껐다 켜도 남는 설정. API 키는 여기에 두지 않는다.</summary>
internal sealed partial class AppSettings
{
    private string? path;

    public int PerSecond { get; set; } = CallLimits.Development.PerSecond;
    public int PerDay { get; set; } = CallLimits.Development.PerDay;

    /// <summary>사이드바에서 골라 둔 월드. 비어 있으면 전체.</summary>
    public string World { get; set; } = "";

    /// <summary>대표 캐릭터의 ocid. 설정하지 않았으면 비어 있다.</summary>
    public string MainCharacterOcid { get; set; } = "";

    /// <summary>키를 발급받은 계정의 식별자. 아직 모르면 null.</summary>
    public string? Account { get; set; }

    /// <summary>새 버전을 마지막으로 확인한 날과 그때 찾은 릴리스.</summary>
    public DateOnly? UpdateCheckedOn { get; set; }
    public string? UpdateTag { get; set; }
    public string? UpdatePage { get; set; }

    public static AppSettings Load(string path)
    {
        var settings = Read(path) ?? new AppSettings();
        settings.path = path;
        return settings;
    }

    /// <summary>쓰지 못해도 앱은 계속 돈다. 바뀐 값은 켜 둔 동안 남고 다음에 저장할 때 다시 쓴다.</summary>
    public void Save()
    {
        if (path is null) return;
        SafeFile.TryWrite(path, JsonSerializer.SerializeToUtf8Bytes(this, Json.Default.AppSettings));
    }

    private static AppSettings? Read(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(path), Json.Default.AppSettings);
        }
        catch (JsonException)
        {
            // 깨진 파일은 없는 것으로 본다. 잠겨서 읽지 못한 것은 덮어쓰지 않게 오류로 둔다.
            return null;
        }
    }

    [JsonSerializable(typeof(AppSettings))]
    private sealed partial class Json : JsonSerializerContext;
}

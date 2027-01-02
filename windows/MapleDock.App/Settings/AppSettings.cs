using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.App.Hexa;
using MapleDock.Core.Bosses;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.App.Settings;

/// <summary>앱을 껐다 켜도 남는 설정. API 키는 여기에 두지 않는다.</summary>
/// <summary>최대화하지 않았을 때의 창 자리(화면 픽셀)와 크기, 그리고 최대화 여부.</summary>
internal sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized)
{
    /// <summary>제목 표시줄을 잡을 수 있을 만큼 화면 안에 걸쳐 있는지. 모니터를 뗀 뒤 창이 화면 밖에 뜨지 않게 한다.</summary>
    public bool IsReachable(IEnumerable<(int X, int Y, int Width, int Height)> screens) => screens.Any(screen =>
        X + 120 <= screen.X + screen.Width && X + Width - 120 >= screen.X && Y >= screen.Y - 8 && Y + 40 <= screen.Y + screen.Height);
}

internal sealed partial class AppSettings
{
    private string? path;

    public int PerSecond { get; set; } = CallLimits.Development.PerSecond;
    public int PerDay { get; set; } = CallLimits.Development.PerDay;

    /// <summary>사이드바에서 골라 둔 월드. 비어 있으면 전체.</summary>
    public string World { get; set; } = "";

    /// <summary>즐겨찾기 가운데 마지막에 본 캐릭터의 ocid. 아직 없으면 비어 있다. 켤 때 이 캐릭터를 연다.</summary>
    public string MainCharacterOcid { get; set; } = "";

    /// <summary>즐겨찾기에 넣은 캐릭터의 ocid.</summary>
    public HashSet<string> FavoriteOcids { get; set; } = [];

    /// <summary>레벨이 낮아도 다시 보이게 한 캐릭터의 ocid. 직접 숨긴 것은 저장소의 숨김 표에 있다.</summary>
    public HashSet<string> ShownOcids { get; set; } = [];

    /// <summary>주간 보스에서 고른 캐릭터의 ocid. 키를 지우면 함께 지운다.</summary>
    public HashSet<string> WeeklyBossPicks { get; set; } = [];

    /// <summary>강화 통계에서 소울 잠재능력의 이력도 받는지. 키를 지우면 함께 끈다.</summary>
    public bool IncludesSoulPotential { get; set; }

    /// <summary>소식에서 마지막으로 본 목록마다 가장 늦은 등록 시각. 키를 지우면 함께 지운다.</summary>
    public Dictionary<string, DateTimeOffset> NewsSeen { get; set; } = [];

    /// <summary>키를 발급받은 계정의 식별자. 아직 모르면 null.</summary>
    public string? Account { get; set; }

    /// <summary>창을 닫을 때의 자리와 크기. 처음 켜면 null.</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>일정 탭의 "인게임 등록 항목만 보기"와 보스 필터. 모든 캐릭터가 함께 쓴다.</summary>
    public bool RegisteredOnly { get; set; }
    public BossFilter BossFilter { get; set; }

    /// <summary>보스컷에서 켠 물약(<see cref="Potion.Id"/>)을 켠 차례대로. 고른 적이 없으면 null 이고 흙도핑으로 본다.</summary>
    public List<string>? Potions { get; set; }

    /// <summary>켠 물약. 고른 적이 없으면 흙도핑이고, 저장한 뒤에 함께 쓸 수 없게 된 것은 거른다.</summary>
    [JsonIgnore]
    public IReadOnlyList<Potion> PickedPotions => Potion.Of(Potions ?? Potion.Cheap);

    /// <summary>캐릭터 옆에 웹 옥션을 나란히 열어 두었는지.</summary>
    public bool IsAuctionSplit { get; set; }

    /// <summary>새 버전을 마지막으로 확인한 날과 그때 찾은 릴리스.</summary>
    public DateOnly? UpdateCheckedOn { get; set; }
    public string? UpdateTag { get; set; }
    public string? UpdatePage { get; set; }

    public static AppSettings Load(string path)
    {
        var settings = Read(path) ?? new AppSettings();
        settings.path = path;
        // 대표 하나만 고르던 때(2026-12-30 전)의 설정이면 그 대표를 즐겨찾기로 옮긴다. 그 뒤로는 언제나 즐겨찾기 안의 것이다.
        if (settings.MainCharacterOcid.Length > 0) settings.FavoriteOcids.Add(settings.MainCharacterOcid);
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

using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Characters;

/// <summary>월드 하나의 캐릭터를 카드로 늘어놓은 화면.</summary>
internal sealed partial class CharacterPickerModel(ApiAccess access, SnapshotStore store, CharacterLibrary library) : ObservableObject
{
    private readonly Dictionary<string, Uri> images = new(StringComparer.Ordinal);

    /// <summary>이번에 켠 동안 그림을 받지 못한 캐릭터. 화면을 열 때마다 다시 부르지 않는다.</summary>
    private readonly HashSet<string> failed = new(StringComparer.Ordinal);
    private CancellationTokenSource? loading;

    [ObservableProperty]
    public partial WorldItem? World { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Tiles))]
    public partial IReadOnlyList<CharacterCard> Cards { get; private set; } = [];

    /// <summary>카드와, 키 없이 볼 때 맨 끝에 두는 키를 넣는 카드.</summary>
    public IReadOnlyList<object> Tiles => access.IsKeyless ? [.. Cards, new KeyCard(access.AskKeyCommand)] : Cards;

    /// <summary>키를 넣거나 지웠다.</summary>
    public void ShowAccess() => OnPropertyChanged(nameof(Tiles));

    [ObservableProperty]
    public partial IReadOnlyList<CharacterCard> HiddenCards { get; private set; } = [];

    /// <summary>제목의 수 옆에서 숨긴 캐릭터를 펼치거나 접는 버튼. 숨긴 캐릭터가 없으면 null.</summary>
    [ObservableProperty]
    public partial string? HiddenTitle { get; private set; }

    /// <summary>화면 읽기 프로그램에는 누르면 펼쳐지는지 접히는지까지 알린다.</summary>
    [ObservableProperty]
    public partial string? HiddenName { get; private set; }

    public void Update(WorldItem? world, IReadOnlyList<CharacterItem> shown, IReadOnlyList<CharacterItem> hidden, int hiddenCount, bool showsHidden, string? active)
    {
        World = world;
        Cards = [.. shown.Select(item => Card(item, active))];
        HiddenCards = [.. hidden.Select(item => Card(item, active))];
        HiddenTitle = hiddenCount > 0 ? $"숨김 {hiddenCount}명{(showsHidden ? " 접기" : "")}" : null;
        HiddenName = hiddenCount > 0 ? $"숨긴 캐릭터 {hiddenCount}명 {(showsHidden ? "접기" : "펼치기")}" : null;
    }

    /// <summary>
    /// 카드의 캐릭터 그림을 채운다. 그림 주소는 기본 정보에만 있어, 한 번도 열지 않은 캐릭터는 그것만 받는다(한 명에 한 건).
    /// 사용자가 누른 일보다 뒤에 부르고, 화면을 떠나면 멈춘다.
    /// </summary>
    public async Task LoadImagesAsync()
    {
        Stop();
        var current = loading = new CancellationTokenSource();
        var hasNew = false;
        try
        {
            var missing = new List<string>();
            foreach (var card in Cards.Concat(HiddenCards).ToList())
            {
                var ocid = card.Item.Character.Ocid;
                if (await store.LatestAsync(CharacterResource.Basic, ocid) is { Value.Image: { } image }) Show(ocid, image);
                else if (!card.Item.Character.IsHidden && !failed.Contains(ocid)) missing.Add(ocid);
                if (current.IsCancellationRequested) return;
            }
            if (access.Client is not { } client) return;
            var loader = new SnapshotLoader(client, store);
            foreach (var ocid in missing)
            {
                try
                {
                    await loader.RefreshAsync(CharacterResource.Basic, ocid, current.Token, CallPriority.Background);
                    hasNew = true;
                    if (await store.LatestAsync(CharacterResource.Basic, ocid) is { Value.Image: { } image }) Show(ocid, image);
                    else failed.Add(ocid);
                }
                catch (Exception error) when (SnapshotLoader.IsLimitedToCharacter(error))
                {
                    // 오래 접속하지 않은 캐릭터는 조회되지 않는다. 직업 그림을 그대로 두고 다음 캐릭터로 넘어간다.
                    failed.Add(ocid);
                }
            }
        }
        catch (Exception)
        {
            // 화면을 떠났거나 호출량을 넘었다. 사용자가 부른 일이 아니라 알리지 않고, 다음에 열 때 남은 것부터 받는다.
        }
        finally
        {
            if (loading == current) loading = null;
            current.Dispose();
        }
        // 기본 정보로 바뀐 레벨과 이름을 목록에도 맞춘다.
        if (hasNew) await library.ReloadQuietlyAsync();
    }

    public void Stop()
    {
        loading?.Cancel();
        loading = null;
    }

    private CharacterCard Card(CharacterItem item, string? active) => new(item, item.Character.Ocid == active) { Image = images.GetValueOrDefault(item.Character.Ocid) };

    private void Show(string ocid, Uri image)
    {
        images[ocid] = image;
        foreach (var card in Cards.Concat(HiddenCards)) if (card.Item.Character.Ocid == ocid) card.Image = image;
    }
}

/// <summary>누르면 키를 넣는 화면을 여는 카드.</summary>
internal sealed record KeyCard(System.Windows.Input.ICommand AskKeyCommand)
{
    public Avalonia.Media.IImage? Image => AppAssets.Empty(GuideArt.Character);
}

/// <param name="IsActive">마지막으로 보던 캐릭터.</param>
internal sealed partial class CharacterCard(CharacterItem item, bool isActive) : ObservableObject
{
    public CharacterItem Item { get; } = item;
    public bool IsActive { get; } = isActive;

    /// <summary>게임 속 모습. 받기 전에는 null 이고, 그동안 직업 그림을 보인다.</summary>
    [ObservableProperty]
    public partial Uri? Image { get; set; }

    public string LevelText => $"Lv. {Item.Character.Level}";
    public string StarGlyph => Item.IsFavorite ? "★" : "☆";
}

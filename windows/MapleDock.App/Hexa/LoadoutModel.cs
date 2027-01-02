using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <summary>세팅 탭. 탭을 열 때 받는 세팅과, 버튼을 눌러야 받는 유니온을 함께 보인다.</summary>
/// <param name="askKeyCommand">내 키가 없으면 받기 대신 키를 넣는 화면을 연다.</param>
internal sealed partial class LoadoutModel(Loadout loadout, UnionCheck union, ICommand fetchUnionCommand, ICommand askKeyCommand) : ObservableObject
{
    public ICommand FetchUnionCommand => NeedsKey ? askKeyCommand : fetchUnionCommand;

    /// <summary>유니온은 내 키로만 받는데 키가 없다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FetchUnionCommand), nameof(FetchUnionText), nameof(UnionNote))]
    public partial bool NeedsKey { get; private set; }

    /// <summary>유니온을 받기 전에 적는 글.</summary>
    public string UnionNote => NeedsKey ? "유니온은 넥슨을 네 번 더 불러야 해 내 API 키로만 받습니다." : UnionText.NotLoaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Guide), nameof(Hyper))]
    public partial Loadout Loadout { get; private set; } = loadout;

    /// <summary>상승량을 볼 하이퍼스탯 프리셋. 고르지 않았으면 적용 중인 것을 따른다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hyper))]
    private partial int? HyperPreset { get; set; }

    public HyperModel? Hyper => Loadout.HyperStat is { } stat ? HyperModel.Of(stat, HyperPreset ?? stat.FirstShown) : null;

    [RelayCommand]
    private void SelectHyperPreset(int number) => HyperPreset = number;

    [ObservableProperty]
    public partial UnionCheck Union { get; private set; } = union;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FetchUnionText))]
    public partial bool IsFetchingUnion { get; private set; }

    public string FetchUnionText => NeedsKey ? Shared.Guide.AskKeyText : IsFetchingUnion ? UnionText.Loading : UnionText.Fetch;

    /// <summary>세팅에 보일 것이 없을 때 대신 적는 글. 있으면 null.</summary>
    public string? Guide => Loadout.HasContent ? null : Loadout.IsComplete ? Loadout.EmptyText : Loadout.NotLoadedText;

    /// <summary>새로 받아도 보던 자리가 남게 내용만 바꾼다.</summary>
    public void Update(Loadout loadout, UnionCheck union, bool isFetchingUnion, bool needsKey = false)
    {
        NeedsKey = needsKey;
        Loadout = loadout;
        Union = union;
        IsFetchingUnion = isFetchingUnion;
    }
}

/// <summary>하이퍼스탯 표와, 고른 프리셋의 상승량.</summary>
internal sealed record HyperModel(IReadOnlyList<HyperPresetModel> Presets, IReadOnlyList<HyperRowModel> Rows, string IncreaseTitle)
{
    public static HyperModel Of(HyperStat stat, int shown) => new(
        [.. stat.Presets.Select(preset => new HyperPresetModel(preset, preset.Number == shown))],
        [.. stat.Rows.Select(row => new HyperRowModel(row.Name, [.. row.Cells.Select((cell, index) => new HyperCellModel(cell, index + 1 == shown))], row.Cells[shown - 1].Increase))],
        HyperStat.IncreaseTitle(shown));
}

internal sealed record HyperPresetModel(HyperStatPreset Preset, bool IsSelected)
{
    /// <summary>화면 읽기가 읽는 이름. 글자가 아닌 것을 담은 버튼이라 따로 준다.</summary>
    public string SpokenText => string.Join(", ", new[] { Preset.Title, Preset.RemainingText, IsSelected ? "선택됨" : "" }.Where(text => text.Length > 0));
}

internal sealed record HyperRowModel(string Name, IReadOnlyList<HyperCellModel> Cells, string Increase);

internal sealed record HyperCellModel(HyperStatCell Cell, bool IsSelected);

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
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
    [NotifyPropertyChangedFor(nameof(Guide))]
    public partial Loadout Loadout { get; private set; } = loadout;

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

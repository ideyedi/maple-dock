using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <summary>세팅 탭. 탭을 열 때 받는 세팅과, 버튼을 눌러야 받는 유니온을 함께 보인다.</summary>
internal sealed partial class LoadoutModel(Loadout loadout, UnionCheck union, ICommand fetchUnionCommand) : ObservableObject
{
    public ICommand FetchUnionCommand => fetchUnionCommand;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Guide))]
    public partial Loadout Loadout { get; private set; } = loadout;

    [ObservableProperty]
    public partial UnionCheck Union { get; private set; } = union;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FetchUnionText))]
    public partial bool IsFetchingUnion { get; private set; }

    public string FetchUnionText => IsFetchingUnion ? UnionText.Loading : UnionText.Fetch;

    /// <summary>세팅에 보일 것이 없을 때 대신 적는 글. 있으면 null.</summary>
    public string? Guide => Loadout.HasContent ? null : Loadout.IsComplete ? Loadout.EmptyText : Loadout.NotLoadedText;

    /// <summary>새로 받아도 보던 자리가 남게 내용만 바꾼다.</summary>
    public void Update(Loadout loadout, UnionCheck union, bool isFetchingUnion)
    {
        Loadout = loadout;
        Union = union;
        IsFetchingUnion = isFetchingUnion;
    }
}

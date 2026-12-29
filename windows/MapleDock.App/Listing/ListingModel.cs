using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.Core.Storage;

namespace MapleDock.App.Listing;

/// <summary>경매장 매물의 추가옵션이 몇 급인지 센다.</summary>
internal sealed partial class ListingModel : ObservableObject
{
    /// <summary>보던 캐릭터의 직업에 맞춘다. 화면을 열 때와 목록이 바뀔 때 부른다.</summary>
    public void Follow(SavedCharacter? character)
    {
    }
}

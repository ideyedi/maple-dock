using Avalonia.Media;
using MapleDock.App.Shared;
using MapleDock.Core.Storage;

namespace MapleDock.App.Characters;

/// <summary>사이드바의 한 줄이나 캐릭터 한 명. 고르면 오른쪽 화면이 바뀐다.</summary>
public abstract record SidebarItem
{
    /// <summary>화면 읽기 프로그램이 읽을 이름. 없으면 레코드의 내용이 통째로 읽힌다.</summary>
    public abstract string AccessibleName { get; }
}

/// <summary>월드 하나. 고르면 오른쪽에 그 월드의 캐릭터가 카드로 놓인다.</summary>
/// <param name="Name">비어 있으면 모든 월드.</param>
public sealed record WorldItem(string Name, int Count) : SidebarItem
{
    public string Title => Name.Length == 0 ? "전체" : Name;
    public Uri? Icon => MapleImage.World(Name);
    public override string AccessibleName => $"{Title}, 캐릭터 {Count}명";
}

public sealed record CharacterItem(SavedCharacter Character, bool IsFavorite = false) : SidebarItem
{
    public override string AccessibleName => $"{Character.Name}, {Character.World} {Character.Job}, 레벨 {Character.Level}";
    public string Affiliation => $"{Character.World} · {Character.Job}";
    public Uri? WorldImage => MapleImage.World(Character.World);
    public Uri? JobCard => MapleImage.JobCard(Character.Job);
    public string FavoriteText => IsFavorite ? "즐겨찾기 해제" : "즐겨찾기에 추가";
    public string FavoriteName => $"{Character.Name} {FavoriteText}";
    /// <summary>카드의 버튼. 메뉴보다 자리가 좁다.</summary>
    public string HideText => Character is { IsHidden: false, Origin: CharacterOrigin.Manual } ? "빼기" : MenuText;
    public string HideName => $"{Character.Name} {MenuText}";
    public string MenuText => Character switch
    {
        { IsHidden: true } => "다시 보이기",
        { Origin: CharacterOrigin.Manual } => "목록에서 빼기",
        _ => "숨기기",
    };
}

public sealed record PageItem(Destination Destination, string Title) : SidebarItem
{
    public override string AccessibleName => Title;

    public IImage Icon => AppAssets.Menu(Destination switch
    {
        Destination.News => "news",
        Destination.WeeklyBoss => "weekly-boss",
        Destination.Enhancement => "enhancement",
        Destination.Compare => "overview",
        Destination.Listing => "equipment",
        Destination.DummyDamage => "skills",
        Destination.Auction => "auction",
        _ => "settings",
    });

    public bool IsAuction => Destination == Destination.Auction;
}

public enum Destination { News, WeeklyBoss, Enhancement, Compare, DummyDamage, Listing, Auction, Settings }

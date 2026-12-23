using Avalonia.Media;
using MapleDock.App.Shared;
using MapleDock.Core.Storage;

namespace MapleDock.App.Characters;

/// <summary>사이드바의 한 줄.</summary>
public abstract record SidebarItem
{
    public virtual bool IsSelectable => true;

    /// <summary>누를 것이 없는 줄은 마우스를 올려도 반응하지 않는다.</summary>
    public virtual bool IsClickable => true;

    /// <summary>화면 읽기 프로그램이 읽을 이름. 없으면 레코드의 내용이 통째로 읽힌다.</summary>
    public abstract string AccessibleName { get; }
}

public sealed record HeaderItem(string Title) : SidebarItem
{
    public override string AccessibleName => Title;
    public override bool IsSelectable => false;
    public override bool IsClickable => false;
}

/// <summary>누르면 숨긴 캐릭터를 펼치거나 접는다.</summary>
public sealed record HiddenHeaderItem(int Count, bool IsExpanded) : SidebarItem
{
    public override bool IsSelectable => false;
    public override string AccessibleName => Title;
    public string Title => $"숨긴 캐릭터 ({Count}) {(IsExpanded ? "접기" : "펼치기")}";
}

public sealed record CharacterItem(SavedCharacter Character, bool IsMain = false) : SidebarItem
{
    public override string AccessibleName => $"{Character.Name}, {Character.World} {Character.Job}, 레벨 {Character.Level}";
    public string Affiliation => $"{Character.World} · {Character.Job}";
    public Uri? WorldImage => MapleImage.World(Character.World);
    public Uri? JobCard => MapleImage.JobCard(Character.Job);
    public string MainMenuText => IsMain ? "대표 캐릭터 해제" : "대표 캐릭터로 설정";
    public string MenuText => Character switch
    {
        { Origin: CharacterOrigin.Manual } => "목록에서 빼기",
        { IsHidden: true } => "다시 보이기",
        _ => "숨기기",
    };
}

public sealed record PageItem(Destination Destination, string Title) : SidebarItem
{
    public override string AccessibleName => Title;

    public IImage Icon => AppAssets.Menu(Destination switch
    {
        Destination.Enhancement => "enhancement",
        Destination.Auction => "auction",
        _ => "settings",
    });

    public bool IsAuction => Destination == Destination.Auction;
}

public enum Destination { Enhancement, Auction, Settings }

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.Listing;

internal sealed record MainStatTab(ItemOption Stat, string Title, bool IsSelected);

internal sealed record GearKindTab(bool IsWeapon, string Title, bool IsSelected);

/// <summary>숫자를 적는 칸 하나.</summary>
internal sealed partial class ListingField(Action changed) : ObservableObject
{
    [ObservableProperty]
    public partial string Label { get; set; } = "";

    [ObservableProperty]
    public partial string? Text { get; set; }

    public bool IsBlank => string.IsNullOrWhiteSpace(Text);

    /// <summary>비운 칸은 0 이다. 숫자가 아니면 null.</summary>
    public int? Number => IsBlank ? 0 : int.TryParse(Text!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    partial void OnTextChanged(string? value) => changed();
}

/// <summary>경매장 매물의 추가옵션이 몇 급인지 센다. 적은 숫자는 앱을 켜 둔 동안만 남고, 넥슨을 부르지 않는다.</summary>
internal sealed partial class ListingModel : ObservableObject
{
    private readonly ListingField[] gear, weapon;
    private ItemOption main = AdditionalGrade.MainStats[0];
    private bool isWeapon;
    /// <summary>주스탯을 맞춘 캐릭터.</summary>
    private string? followed;

    public ListingModel()
    {
        gear = [new(Count), new(Count), new(Count)];
        weapon = [new(Count), new(Count), new(Count)];
        Fields = gear;
        Show();
    }

    [ObservableProperty]
    public partial IReadOnlyList<MainStatTab> MainStats { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<GearKindTab> Kinds { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ListingField> Fields { get; private set; }

    /// <summary>적은 것이 없거나 셀 수 없으면 null.</summary>
    [ObservableProperty]
    public partial AdditionalGrade? Grade { get; private set; }

    /// <summary>숫자가 아닌 칸이 있을 때의 글.</summary>
    [ObservableProperty]
    public partial string? Wrong { get; private set; }

    /// <summary>추가옵션이 없거나 표에 없는 무기일 때의 글. 글이 바뀌어야 화면 읽기가 알리므로 아닐 때는 비운다.</summary>
    [ObservableProperty]
    public partial string? NotInTable { get; private set; }

    /// <summary>보던 캐릭터가 바뀌었으면 주스탯을 그 직업에 맞춘다. 셀 기준이 없는 직업이면 고른 것을 둔다. 화면을 열 때와 목록이 바뀔 때 부른다.</summary>
    public void Follow(SavedCharacter? character)
    {
        if (character is null || character.Ocid == followed) return;
        followed = character.Ocid;
        if (AdditionalGrade.MainStat(character.Job) is { } stat) SelectMain(stat);
    }

    [RelayCommand]
    private void SelectMain(ItemOption stat)
    {
        main = stat;
        Show();
    }

    [RelayCommand]
    private void SelectKind(bool weapon)
    {
        isWeapon = weapon;
        Show();
    }

    private void Show()
    {
        var (stat, attack) = (AdditionalGrade.StatName(main), AdditionalGrade.AttackOf(main).Name);
        (gear[0].Label, gear[1].Label, gear[2].Label) = ($"추가 {stat}", $"추가 {attack}", "추가 올스탯 %");
        (weapon[0].Label, weapon[1].Label, weapon[2].Label) = ("요구 레벨", $"기본 {attack}", $"추가 {attack}");
        MainStats = [.. AdditionalGrade.MainStats.Select(item => new MainStatTab(item, AdditionalGrade.StatName(item), item == main))];
        Kinds = [new(false, ListingText.Gear, !isWeapon), new(true, ListingText.Weapon, isWeapon)];
        Fields = isWeapon ? weapon : gear;
        Count();
    }

    private void Count()
    {
        var isEmpty = Fields.All(field => field.IsBlank);
        Wrong = Fields.FirstOrDefault(field => field.Number is null) is { } wrong ? $"{wrong.Label.Replace("%", "").Trim()} 칸에는 숫자만 적어 주세요." : null;
        Grade = !isEmpty && Fields is [{ Number: { } first }, { Number: { } second }, { Number: { } third }]
            ? isWeapon ? AdditionalGrade.OfWeapon(main, first, second, third) : AdditionalGrade.OfGear(main, first, second, third)
            : null;
        NotInTable = isWeapon && !isEmpty && Wrong is null && Grade is null ? ListingText.NoWeaponGrade(main, Fields[2].IsBlank ? null : Fields[2].Number) : null;
    }
}

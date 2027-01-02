using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <summary>심볼 탭. 하루에 얻는 수를 적으면 카드마다 며칠 걸리는지 적는다.</summary>
internal sealed partial class SymbolsPageModel : ObservableObject
{
    private readonly Action<SymbolDaily> save;
    private SymbolDaily daily;

    [ObservableProperty]
    public partial IReadOnlyList<SymbolGroupModel> Groups { get; private set; } = [];

    public SymbolsPageModel(SymbolEquipment equipment, SymbolDaily daily, Action<SymbolDaily> save)
    {
        (this.daily, this.save) = (daily, save);
        Update(equipment);
    }

    /// <summary>적던 칸을 새로 만들지 않게, 구역이 그대로면 카드만 바꾼다.</summary>
    public void Update(SymbolEquipment equipment)
    {
        var sections = new SymbolsModel(equipment).Sections;
        if (sections.Select(section => section.IsAuthentic).SequenceEqual(Groups.Select(group => group.Section.IsAuthentic)))
        {
            foreach (var (group, section) in Groups.Zip(sections)) group.Section = section;
            return;
        }
        Groups = [.. sections.Select(section => new SymbolGroupModel(section, section.IsAuthentic ? daily.Authentic : daily.Arcane, Save))];
    }

    private void Save(bool isAuthentic, string text)
    {
        daily = isAuthentic ? daily with { Authentic = text } : daily with { Arcane = text };
        save(daily);
    }
}

internal sealed partial class SymbolGroupModel : ObservableObject
{
    private readonly Action<bool, string> save;

    public SymbolGroupModel(SymbolSectionModel section, string daily, Action<bool, string> save)
    {
        this.save = save;
        Section = section;
        // 처음 넣는 값은 저장해 둔 것이라 다시 저장하지 않는다.
        isOpening = true;
        Daily = daily;
        isOpening = false;
    }

    private readonly bool isOpening;

    [ObservableProperty]
    public partial SymbolSectionModel Section { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SymbolGrowthModel> Cards { get; private set; } = [];

    /// <summary>적은 글자 그대로.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Guide))]
    public partial string? Daily { get; set; }

    /// <summary>무엇을 적는 칸인지. 읽을 수 있게 적었으면 카드가 말한다.</summary>
    public string? Guide => SymbolDaily.Read(Daily) is null ? SymbolDaily.Guide : null;

    partial void OnSectionChanged(SymbolSectionModel value)
    {
        Cards = [.. value.Items.Select(card => new SymbolGrowthModel(card))];
        ShowDays();
    }

    partial void OnDailyChanged(string? value)
    {
        ShowDays();
        if (!isOpening) save(Section.IsAuthentic, value ?? "");
    }

    private void ShowDays()
    {
        foreach (var card in Cards) card.DaysText = SymbolDaily.DaysText(card.Card.GrowthLeft, Daily);
    }
}

internal sealed partial class SymbolGrowthModel(SymbolCardModel card) : ObservableObject
{
    public SymbolCardModel Card => card;

    [ObservableProperty]
    public partial string? DaysText { get; set; }
}

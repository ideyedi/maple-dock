using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MapleDock.App.Shared;

/// <param name="Preset">null 이면 전체.</param>
internal sealed record PresetTab(int? Preset, string Title, bool IsSelected);

/// <summary>성장과 기록에서 어느 장비 프리셋을 볼지 고르는 칸.</summary>
internal sealed partial class PresetChoice(Action changed) : ObservableObject
{
    private IReadOnlyList<int> presets = [];

    /// <summary>고른 프리셋. 전체면 null.</summary>
    public int? Selected { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChoice))]
    public partial IReadOnlyList<PresetTab> Tabs { get; private set; } = [];

    public bool HasChoice => Tabs.Count > 0;

    /// <summary>고를 것이 없으면 칸을 두지 않는다. 고른 프리셋의 기록이 없어졌으면 전체로 돌아간다.</summary>
    public void Update(IReadOnlyList<int> choices)
    {
        presets = choices;
        if (Selected is { } selected && !presets.Contains(selected)) Selected = null;
        BuildTabs();
    }

    [RelayCommand]
    private void Select(int? preset)
    {
        if (Selected == preset) return;
        Selected = preset;
        BuildTabs();
        changed();
    }

    private void BuildTabs() => Tabs = presets.Count == 0
        ? []
        : [new(null, "전체", Selected is null), .. presets.Select(preset => new PresetTab(preset, $"프리셋 {preset}", Selected == preset))];
}

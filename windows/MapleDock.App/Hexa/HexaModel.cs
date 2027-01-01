using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <param name="Goal">목표를 두지 않으면 null.</param>
internal sealed record HexaGoalChoice(HexaGoal? Goal)
{
    public string Label => Goal is null ? HexaGoal.None : LabelOf(Goal.Level);

    public static string LabelOf(int level) => $"Lv. {level}";

    /// <summary>화면 읽기가 칸의 값으로 읽는다.</summary>
    public override string ToString() => Label;
}

/// <summary>모든 코어의 목표를 한꺼번에 고르는 버튼.</summary>
internal sealed record HexaGoalButton(string Text, int? Level)
{
    public string AccessibleName => $"모든 코어 {(Level is null ? "" : "목표 ")}{Text}";
}

internal sealed partial class HexaCoreCardModel : ObservableObject
{
    private readonly Action goalChanged;
    private HexaCore core;
    /// <summary>다 올렸거나 드는 수를 모르면 null.</summary>
    private HexaNextLevel? next;
    private HexaGoalChoice picked;

    /// <param name="goalChanged">새로 받아 바뀐 것이 아니라 골라서 바뀌었을 때 부른다.</param>
    public HexaCoreCardModel(HexaCore core, Action goalChanged)
    {
        this.goalChanged = goalChanged;
        (this.core, next, GoalChoices) = (core, HexaSpending.NextOf(core), ChoicesOf(core));
        picked = GoalChoices[0];
    }

    public string Name => core.Name;
    public string LevelText => core.LevelText;
    public double Progress => core.Progress;
    public IBrush AccentBrush => core.IsMaxed ? ThemeBrushes.Star : ThemeBrushes.Maple;
    public string? NextText => next?.Text;

    /// <summary>적은 조각으로 다음 레벨까지 올릴 수 있다.</summary>
    [ObservableProperty]
    public partial bool IsAffordable { get; private set; }

    public IReadOnlyList<HexaGoalChoice> GoalChoices { get; private set; }

    /// <summary>더 올릴 수 있고 드는 수를 안다.</summary>
    public bool HasGoals => GoalChoices.Count > 1;

    public string GoalName => $"{Name} {HexaGoal.Title}";

    public HexaGoalChoice? GoalChoice
    {
        get => picked;
        set
        {
            // 목록을 새로 놓는 동안 ComboBox 가 비우는 것은 사용자의 선택이 아니다.
            if (value is null || value == picked) return;
            picked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GoalText));
            goalChanged();
        }
    }

    public HexaGoal? Goal => picked.Goal;
    public string? GoalText => Goal?.Text;

    /// <summary>이미 그 레벨이거나 넘었으면 목표를 두지 않는다.</summary>
    public void Pick(int? level) => GoalChoice = Find(level);

    public void Show(long? owned) => IsAffordable = next is not null && next.Cost.Fragments <= owned;

    /// <summary>코어는 이름과 종류로 알아본다.</summary>
    public bool IsSame(HexaCore other) => (other.Name, other.Type) == (core.Name, core.Type);

    /// <summary>새로 받은 레벨로 바꾼다. 목표는 남기고, 레벨이 거기에 닿았으면 푼다.</summary>
    public void Update(HexaCore received)
    {
        // 그대로인데 목록을 새로 놓으면 펼쳐 둔 것이 닫힌다.
        if ((received.Level, received.EventLevel) == (core.Level, core.EventLevel)) return;
        var level = Goal?.Level;
        (core, next, GoalChoices) = (received, HexaSpending.NextOf(received), ChoicesOf(received));
        // ComboBox 는 목록이 바뀌면 고른 것을 비우고 여기의 값을 다시 읽어 둔다. 그 뒤에 바꿔야 새로 고른 것으로 알고 다시 놓는다.
        OnPropertyChanged(nameof(GoalChoices));
        picked = Find(level);
        OnPropertyChanged(string.Empty);
    }

    private static IReadOnlyList<HexaGoalChoice> ChoicesOf(HexaCore core) => [new(null), .. HexaSpending.GoalsOf(core).Select(goal => new HexaGoalChoice(goal))];

    private HexaGoalChoice Find(int? level) => GoalChoices.FirstOrDefault(choice => choice.Goal?.Level == level) ?? GoalChoices[0];
}

internal sealed record HexaCoreGroupModel(string Title, string CountText, IReadOnlyList<HexaCoreCardModel> Cores);

internal sealed record HexaStatLineModel(string Label, string Value);

internal sealed record HexaStatCardModel(string Title, string? GradeText, IReadOnlyList<HexaStatLineModel> Lines)
{
    public bool HasGrade => GradeText is not null;
}

internal sealed record HexaStatSectionModel(string Title, IReadOnlyList<HexaStatCardModel> Cores);

internal sealed partial class HexaModel : ObservableObject
{
    public const string OwnedLabel = "가진 조각";
    public const string AffordableText = "올릴 수 있음";

    public static IReadOnlyList<HexaGoalButton> GoalButtons { get; } =
        [.. HexaGoal.Milestones.Select(level => new HexaGoalButton(HexaGoalChoice.LabelOf(level), level)), new(HexaGoal.None, null)];

    private long? owned;
    private bool isPickingAll;
    /// <summary>받은 적이 있는 코어. 한 번 빠진 채로 와도 다시 오면 목표를 잇는다.</summary>
    private List<HexaCoreCardModel> known = [];

    /// <summary>코어에 쓴 솔 에르다와 조각. 코어가 없으면 null.</summary>
    [ObservableProperty]
    public partial HexaSpending? Spending { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<HexaStatSectionModel> ActiveStatSections { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<HexaCoreGroupModel> CoreGroups { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<HexaStatSectionModel> PresetStatSections { get; private set; } = [];

    /// <summary>더 올릴 코어가 있어 목표와 가진 조각을 적을 만하다.</summary>
    [ObservableProperty]
    public partial bool HasNext { get; private set; }

    /// <summary>적은 조각. 저장하지 않는다.</summary>
    [ObservableProperty]
    public partial string? OwnedFragments { get; set; }

    /// <summary>적은 조각으로 올릴 수 있는 코어의 수. 숫자를 적지 않았으면 null.</summary>
    [ObservableProperty]
    public partial string? AffordableSummary { get; private set; }

    /// <summary>고른 목표를 모두 더한 것. 고른 것이 없으면 null.</summary>
    [ObservableProperty]
    public partial string? GoalSummary { get; private set; }

    /// <summary>목표까지 모자란 조각. 목표나 가진 조각이 없으면 null.</summary>
    [ObservableProperty]
    public partial string? ShortageText { get; private set; }

    private IEnumerable<HexaCoreCardModel> Cores => CoreGroups.SelectMany(group => group.Cores);

    public HexaModel(HexaMatrix? matrix, HexaMatrixStat? stat) => Update(matrix, stat);

    /// <summary>적은 조각과 고른 목표는 남기고 나머지를 바꾼다.</summary>
    public void Update(HexaMatrix? matrix, HexaMatrixStat? stat)
    {
        Spending = HexaSpending.Of(matrix);
        ActiveStatSections = stat is { ActiveCores.Count: > 0 }
            ? [new HexaStatSectionModel("적용 중인 HEXA 스탯", [.. stat.ActiveCores.Select(core => ToStatCard(core, core.Title))])]
            : [];
        PresetStatSections = stat is { PresetCores.Count: > 0 }
            ? [new HexaStatSectionModel("프리셋 HEXA 스탯", [.. stat.PresetCores.Select(core => ToStatCard(core, core.PresetTitle))])]
            : [];

        List<HexaCoreCardModel> left = [.. known];
        IReadOnlyList<HexaCoreGroupModel> groups = matrix is null ? [] : [.. matrix.GroupCores().Select(group => new HexaCoreGroupModel(group.Title, $"{group.Cores.Count}개", [.. group.Cores.Select(CardOf)]))];
        // 그대로인데 새로 놓으면 쓰던 칸이 초점을 잃는다.
        if (!groups.SelectMany(group => group.Cores).SequenceEqual(Cores)) CoreGroups = groups;
        known = [.. Cores, .. left];
        HasNext = Cores.Any(core => core.NextText is not null);
        Count();

        HexaCoreCardModel CardOf(HexaCore core)
        {
            if (left.Find(card => card.IsSame(core)) is not { } card) return new HexaCoreCardModel(core, OnGoalChanged);
            left.Remove(card);
            card.Update(core);
            return card;
        }
    }

    [RelayCommand]
    private void PickAll(int? level)
    {
        // 하나씩 바뀔 때마다 더하면 화면 읽기가 중간 값까지 읽는다.
        isPickingAll = true;
        foreach (var core in known) core.Pick(level);
        isPickingAll = false;
        Count();
    }

    private void OnGoalChanged()
    {
        if (!isPickingAll) Count();
    }

    partial void OnOwnedFragmentsChanged(string? value)
    {
        owned = long.TryParse(value?.Trim(), NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number) ? number : null;
        Count();
    }

    private void Count()
    {
        foreach (var core in Cores) core.Show(owned);
        AffordableSummary = owned is null ? null : Cores.Count(core => core.IsAffordable) is > 0 and var count ? $"올릴 수 있는 코어 {count}개" : "올릴 수 있는 코어가 없습니다";
        List<HexaGoal> goals = [.. Cores.Select(core => core.Goal).OfType<HexaGoal>()];
        GoalSummary = HexaGoal.SummaryOf(goals);
        ShortageText = HexaGoal.ShortageOf(goals, owned);
    }

    private static HexaStatCardModel ToStatCard(HexaStatCore core, string title)
    {
        var lines = new List<HexaStatLineModel> { new($"메인 · {core.MainStatName}", $"Lv. {core.MainStatLevel}") };
        if (core.SubStatName1.Length > 0) lines.Add(new($"부가 · {core.SubStatName1}", $"Lv. {core.SubStatLevel1}"));
        if (core.SubStatName2.Length > 0) lines.Add(new($"부가 · {core.SubStatName2}", $"Lv. {core.SubStatLevel2}"));
        return new HexaStatCardModel(
            title,
            core.StatGrade > 0 ? $"등급 {core.StatGrade}" : null,
            lines);
    }
}

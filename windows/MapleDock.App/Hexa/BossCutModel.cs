using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <param name="Lands">지금 스탯으로 데미지가 들어가는지. 들어가지 않으면 기준으로 적을 수 없다.</param>
internal sealed record BossChoice(Boss Boss, bool Lands)
{
    public string Title => $"{SchedulerEntry.LabelOf(Boss.Difficulty)} {Boss.Name}";
}

/// <param name="Text">"노도핑 12분"처럼 짧게.</param>
internal sealed record BossCutLine(string Text, IBrush Brush);

/// <summary>보스 한 칸에 보일 보스컷.</summary>
/// <param name="Shortage">"포스 -180"처럼 짧게. 모자라지 않으면 null.</param>
internal sealed record BossCutCell(IReadOnlyList<BossCutLine> Lines, string Tip, string? Shortage, bool IsClearable);

/// <summary>한 도핑에서 혼자 잡아 본 보스와 걸린 시간을 적는 칸.</summary>
internal sealed partial class BossReferenceForm : ObservableObject
{
    private readonly Func<DopingKind, BossReference?, Task<bool>> save;
    private readonly CombatState state;
    private readonly DateTimeOffset statFetchedAt;

    public BossReferenceForm(
        DopingKind doping, IReadOnlyList<BossChoice> choices, CombatState state, DateTimeOffset statFetchedAt, BossReference? saved, Func<DopingKind, BossReference?, Task<bool>> save)
    {
        Doping = doping;
        Choices = choices;
        this.state = state;
        this.statFetchedAt = statFetchedAt;
        this.save = save;
        Saved = saved;
        Show(saved);
    }

    public DopingKind Doping { get; }
    public string Title => Label(Doping);
    public IReadOnlyList<BossChoice> Choices { get; }

    /// <summary>저장하거나 지웠을 때.</summary>
    public event Action? Changed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SavedText), nameof(HasSaved))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    public partial BossReference? Saved { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial BossChoice? Choice { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial decimal? Minutes { get; set; }

    public bool HasSaved => Saved is not null;

    public string? SavedText => Saved is not { } saved ? null
        : $"{saved.StatFetchedAt.ToLocalTime():M월 d일} 스탯 기준" + ((double)state.Power / saved.State.Power) switch
        {
            < 0.95 => " · 지금 전투력이 그때보다 낮습니다. 프리셋을 확인하세요",
            var ratio and > 1.2 => $" · 전투력이 그때보다 {(ratio - 1) * 100:0}% 높습니다. 강해진 것이 아니면 프리셋을 확인하세요",
            _ => "",
        };

    public static string Label(DopingKind doping) => doping == DopingKind.None ? "노도핑" : "흙도핑";

    private bool CanSave => Choice is { Lands: true } && Minutes > 0;

    /// <summary>지금 스탯과 함께 적는다. 나중에 강해지면 그만큼 줄여 어림한다.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Choice is not { } choice || Minutes is not { } minutes) return;
        var reference = new BossReference(Doping, choice.Boss.Name, choice.Boss.Difficulty, (double)minutes, state, statFetchedAt);
        if (!await save(Doping, reference)) return;
        Saved = reference;
        Changed?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private async Task ClearAsync()
    {
        // 지우는 사이 화면이 칸을 새로 만들며, 고치다 만 것이 있으면 옮겨 간다. 지울 것이 남지 않게 먼저 되돌린다.
        Show(Saved);
        if (!await save(Doping, null)) return;
        Saved = null;
        Show(null);
        Changed?.Invoke();
    }

    private void Show(BossReference? reference)
    {
        Choice = Find(reference?.Name, reference?.Difficulty);
        Minutes = (decimal?)reference?.Minutes;
    }

    /// <summary>스탯이나 일정을 새로 받아 칸을 다시 만들 때, 고치던 것을 옮긴다. 고치지 않았으면 저장된 것을 보인다.</summary>
    public void KeepEdits(BossReferenceForm old)
    {
        var isEdited = old.Choice?.Boss.Name != old.Saved?.Name || old.Choice?.Boss.Difficulty != old.Saved?.Difficulty || old.Minutes != (decimal?)old.Saved?.Minutes;
        if (!isEdited) return;
        Choice = Find(old.Choice?.Boss.Name, old.Choice?.Boss.Difficulty);
        Minutes = old.Minutes;
    }

    private BossChoice? Find(string? name, string? difficulty) =>
        Choices.FirstOrDefault(choice => choice.Boss.Name == name && choice.Boss.Difficulty == difficulty);
}

/// <summary>혼자 잡아 본 보스 하나로 나머지 보스에 걸릴 시간을 어림한다.</summary>
internal sealed partial class BossCutModel : ObservableObject
{
    private readonly BossTable table;
    private readonly CombatState state;

    public BossCutModel(
        BossTable table,
        IReadOnlyList<SchedulerEntry> bosses,
        CombatState state,
        DateTimeOffset statFetchedAt,
        IReadOnlyList<BossReference> references,
        Func<DopingKind, BossReference?, Task<bool>> save,
        IReadOnlyList<Boss>? picked = null)
    {
        this.table = table;
        this.state = state;
        // 데미지가 들어가지 않는 보스는 혼자 잡았을 수 없어 고를 수 없다. 이미 적었거나 고르던 보스는 늘 있어야 칸이 비지 않는다.
        BossChoice[] choices =
        [
            .. table.Bosses
                .Where(boss => picked?.Contains(boss) == true
                    || references.Any(reference => table.Find(reference.Name, reference.Difficulty) == boss)
                    || bosses.Any(entry => table.Find(entry.Name, entry.Difficulty) == boss) && state.Level >= boss.EntryLevel && BossEstimate.Lands(boss, state))
                .Select(boss => new BossChoice(boss, BossEstimate.Lands(boss, state))),
        ];
        Forms = [.. Enum.GetValues<DopingKind>().Select(doping =>
            new BossReferenceForm(doping, choices, state, statFetchedAt, references.FirstOrDefault(reference => reference.Doping == doping), save))];
        foreach (var form in Forms) form.Changed += OnFormChanged;
        Basis = $"스탯 {statFetchedAt.ToLocalTime():M월 d일 HH:mm} 조회 · 보스 표 {table.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
    }

    public IReadOnlyList<BossReferenceForm> Forms { get; }

    /// <summary>칸에서 골라 둔 보스. 아직 저장하지 않은 것도 있다.</summary>
    public IReadOnlyList<Boss> Picked => [.. Forms.Select(form => form.Choice?.Boss).OfType<Boss>()];

    public string Basis { get; }

    public static string BasisTip =>
        "입장 레벨과 제한 시간은 넥슨 공식 안내입니다.\n보스의 HP·방어율·포스는 MapleStory Wiki(CC BY-NC-SA 3.0)의 커뮤니티 추정치입니다. 익스트림 세렌 2페이즈의 HP만 mitemprice.kr의 값으로 셈했습니다.\n"
        + "스킬에만 붙은 방어율 무시는 셈에 없습니다. 방어율이 다른 보스끼리는 그만큼 어긋납니다.\n"
        + "HEXA와 스킬 레벨만 올랐으면 전투력에 나타나지 않으니 다시 잡아 보고 새로 적으세요.";

    public bool HasReference => Forms.Any(form => form.HasSaved);

    /// <summary>기록을 저장하거나 지웠을 때.</summary>
    public event Action? Changed;

    private void OnFormChanged()
    {
        OnPropertyChanged(nameof(HasReference));
        Changed?.Invoke();
    }

    /// <summary>표에 없는 보스는 null.</summary>
    public BossCutCell? Cell(SchedulerEntry entry)
    {
        if (table.Find(entry.Name, entry.Difficulty) is not { } boss) return null;
        if (state.Level < boss.EntryLevel)
        {
            return new BossCutCell([new BossCutLine($"입장 {boss.EntryLevel}", ThemeBrushes.Secondary)], $"레벨 {boss.EntryLevel}부터 들어갈 수 있습니다", null, false);
        }

        var tip = new List<string>();
        var lines = new List<BossCutLine>();
        var isClearable = false;
        if (!BossEstimate.Lands(boss, state))
        {
            tip.Add("스탯창의 방어율 무시로는 데미지가 들어가지 않는 보스입니다. 스킬에 붙은 방어율 무시는 스탯창에 없어 실제와 다를 수 있습니다");
            lines.Add(new BossCutLine("방무 부족", ThemeBrushes.Secondary));
        }
        else
        {
            foreach (var form in Forms)
            {
                if (form.Saved is not { } reference || BossEstimate.Make(boss, state, reference, table) is not { } estimate) continue;
                var isReference = reference.Name == boss.Name && reference.Difficulty == boss.Difficulty;
                var (brush, verdict) = estimate.Verdict switch
                {
                    BossVerdict.Likely => (ThemeBrushes.Gain, $"{table.Minutes}분 안에 잡을 만합니다"),
                    BossVerdict.Tight => (ThemeBrushes.Star, $"{table.Minutes}분에 빠듯합니다"),
                    _ => (ThemeBrushes.Secondary, $"{table.Minutes}분을 넘길 것 같습니다"),
                };
                isClearable |= Math.Round(estimate.Minutes) <= table.Minutes;
                lines.Add(new BossCutLine($"{form.Title} {Short(estimate.Minutes)}", brush));
                tip.Add($"{form.Title} 혼자 약 {Short(estimate.Low)}~{Short(estimate.High)} · {(isReference ? "기준으로 적은 보스" : verdict)}");
                if (!isReference && reference.Minutes < BossEstimate.ShortClear) tip.Add($"{form.Title} 기록이 {BossEstimate.ShortClear:0}분이 안 돼 실제로는 더 걸릴 수 있습니다");
            }
            tip.Add($"데미지가 {string.Join(" → ", boss.Phases.Select(phase => $"{BossEstimate.Landed(boss.Force, phase, state) * 100:0}%").Distinct())} 들어갑니다(레벨·방어율·포스)");
        }

        if (boss.Note is { } note) tip.Add(note);
        var required = boss.Phases.Max(phase => phase.Force);
        var owned = boss.Force == BossForce.Arcane ? state.Arcane : state.Authentic;
        if (boss.Force != BossForce.None) tip.Add($"{(boss.Force == BossForce.Arcane ? "아케인포스" : "어센틱포스")} {owned} / {required}");
        tip.Add($"HP 약 {HpText(boss.Hp)} · {table.Minutes}분 · 최대 {boss.Party}명");
        return new BossCutCell(lines, string.Join('\n', tip), boss.Force != BossForce.None && owned < required ? $"포스 -{required - owned}" : null, isClearable);
    }

    /// <summary>제한 시간의 세 배를 넘으면 숫자가 뜻을 잃는다.</summary>
    private string Short(double minutes) => minutes switch
    {
        < 1 => "1분 미만",
        _ when minutes > table.Minutes * 3 => $"{table.Minutes * 3}분+",
        _ => $"{minutes:0}분",
    };

    private static string HpText(double trillions) => trillions switch
    {
        >= 10_000 => $"{(trillions / 10_000).ToString("0.##", CultureInfo.InvariantCulture)}경",
        >= 1 => $"{trillions.ToString(trillions < 100 ? "0.#" : "#,0", CultureInfo.InvariantCulture)}조",
        _ => $"{trillions * 10_000:#,0}억",
    };
}

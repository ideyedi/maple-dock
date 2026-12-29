using System.Windows.Input;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;

namespace MapleDock.App.Potions;

/// <summary>물약 하나의 칸. 하나를 켜면 다른 것이 꺼지기도 하므로 켜졌는지는 모델이 정한다.</summary>
internal sealed class PotionCheck(Potion potion, Action<string> toggle) : ObservableObject
{
    private bool isOn;
    private PotionGain? gain;

    public string Name => potion.Name;
    public bool TakesSlot => potion.TakesSlot;
    /// <summary>"+4.0%". 셈하지 않은 것이면 null 이고, 까닭은 <see cref="Detail"/> 에 있다.</summary>
    public string? GainText => gain is { IsCounted: true } ? gain.Text : null;
    /// <summary>효과. 셈하지 않은 것이면 까닭을 붙인다.</summary>
    public string Detail => gain is { IsCounted: false } ? $"{potion.Effect} · {gain.Text}" : potion.Effect;
    public string HelpText => GainText is { } text ? $"{text} {Detail}" : Detail;
    public Uri? Address => MapleImage.Potion(potion.Id);
    /// <summary>주소가 없는 물약의 그림.</summary>
    public Bitmap? Picture => Address is null ? AppAssets.Potion(potion.Id) : null;
    /// <summary>그림을 받지 못하면 대신 둔다. 앞말을 떼지 않으면 "반"과 "고"가 여럿이라 가리지 못한다.</summary>
    public string Initial => Name.Replace("반짝이는 ", "").Replace("고급 ", "")[..1];

    public bool IsOn
    {
        get => isOn;
        set
        {
            if (value != isOn) toggle(potion.Id);
        }
    }

    public void ShowPicked(IReadOnlyList<Potion> picked) => SetProperty(ref isOn, picked.Contains(potion), nameof(IsOn));

    /// <param name="gainOf">이 물약 하나만 먹었을 때 늘어나는 정도. 셈할 스탯이 없으면 null 을 돌려주고, 효과만 보인다.</param>
    public void ShowGain(Func<Potion, PotionGain?> gainOf)
    {
        if (!SetProperty(ref gain, gainOf(potion), nameof(GainText))) return;
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HelpText));
    }
}

/// <summary>물약을 켜고 끄는 칸. 켠 것은 설정에 두어 모든 캐릭터와 화면이 함께 쓴다.</summary>
internal sealed partial class PotionPickerModel : ObservableObject
{
    private readonly AppSettings settings;
    private readonly Action changed;

    /// <param name="rules">함께 고를 수 있는 것과 셈하는 법.</param>
    /// <param name="source">효과의 출처와 계산 근거.</param>
    /// <param name="changed">켠 물약이 바뀌어 설정에 저장한 뒤에 부른다.</param>
    public PotionPickerModel(AppSettings settings, string rules, string source, Action changed)
    {
        this.settings = settings;
        this.changed = changed;
        Rules = rules;
        Source = source;
        Potions = [.. Potion.All.Select(potion => new PotionCheck(potion, Toggle))];
    }

    public IReadOnlyList<PotionCheck> Potions { get; }
    public IEnumerable<PotionCheck> FreePotions => Potions.Where(potion => !potion.TakesSlot);
    public IEnumerable<PotionCheck> SlotPotions => Potions.Where(potion => potion.TakesSlot);
    public string Rules { get; }
    public string Source { get; }

    /// <summary>칸을 펼쳐 두었다. 새로 받거나 화면을 다시 열어도 남는다.</summary>
    public bool IsOpen { get; set; }

    /// <summary>물약마다의 숫자가 무엇인지, 없으면 왜 없는지.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>셈에 쓴 공격력%.</summary>
    [ObservableProperty]
    public partial string? Basis { get; private set; }

    /// <summary>더 정확히 셈하려면 할 일.</summary>
    [ObservableProperty]
    public partial string? Hint { get; private set; }

    /// <summary>모자란 스탯이나 장비를 받는 버튼의 글. 받을 것이 없거나 받지 않는 화면이면 null 이고 버튼이 없다.</summary>
    [ObservableProperty]
    public partial string? ReceiveText { get; private set; }

    public ICommand? ReceiveCommand { get; init; }

    /// <summary>방금 누른 물약 때문에 저절로 꺼진 것과 그 까닭. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>증가율과 글을 새로 넣고 체크를 설정에 맞춘다. 지난 알림은 지운다.</summary>
    public void Show(Func<Potion, PotionGain?> gainOf, string? note, string? basis, string? hint = null, string? receive = null)
    {
        ShowPicked();
        foreach (var potion in Potions) potion.ShowGain(gainOf);
        (Note, Basis, Hint, ReceiveText, Notice) = (note, basis, hint, receive, null);
    }

    [RelayCommand]
    private void PickCheap() => Pick(Potion.Cheap);

    [RelayCommand]
    private void PickNone() => Pick([]);

    private void Toggle(string id)
    {
        IReadOnlyList<string> before = [.. settings.PickedPotions.Select(potion => potion.Id)];
        var after = Potion.Toggle(before, id);
        Pick(after, TurnedOff(id, before.Except(after)));
    }

    /// <summary>겹치는 것이 꺼지면 자리가 나므로 까닭은 하나다. 스스로 끈 것은 알리지 않는다.</summary>
    /// <param name="off">누른 뒤 꺼진 것.</param>
    private static string? TurnedOff(string id, IEnumerable<string> off)
    {
        List<Potion> others = [.. off.Where(other => other != id).Select(Find)];
        if (others.Count == 0) return null;
        var isOverlapping = others[0].Kinds.Intersect(Find(id).Kinds).Any();
        return $"{(isOverlapping ? "함께 먹을 수 없어 꺼졌습니다" : "둘까지라 먼저 고른 것이 꺼졌습니다")}: {string.Join(", ", others.Select(potion => potion.Name))}";

        static Potion Find(string id) => Potion.All.Single(potion => potion.Id == id);
    }

    private void Pick(IReadOnlyList<string> ids, string? notice = null)
    {
        settings.Potions = [.. ids];
        settings.Save();
        ShowPicked();
        changed();
        // 바뀐 것을 받은 쪽이 Show 를 불러도 지워지지 않게 마지막에 넣는다.
        Notice = notice;
    }

    private void ShowPicked()
    {
        var picked = settings.PickedPotions;
        foreach (var potion in Potions) potion.ShowPicked(picked);
    }
}

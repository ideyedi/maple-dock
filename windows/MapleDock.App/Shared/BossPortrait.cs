using Avalonia;
using Avalonia.Controls;

namespace MapleDock.App.Shared;

/// <summary>보스의 얼굴. 그림이 없는 보스면 비어 있다.</summary>
public sealed class BossPortrait : Image
{
    public static readonly StyledProperty<string?> BossProperty = AvaloniaProperty.Register<BossPortrait, string?>(nameof(Boss));

    public string? Boss
    {
        get => GetValue(BossProperty);
        set => SetValue(BossProperty, value);
    }

    // Image 의 스타일을 그대로 쓴다.
    protected override Type StyleKeyOverride => typeof(Image);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BossProperty) return;
        Source = null;
        LoadIfMissing();
    }

    /// <summary>아직 그림이 없으면 받는다. 전에 받지 못한 것도 다시 받는다.</summary>
    public async void LoadIfMissing()
    {
        if (Source is not null || Boss is not { } boss) return;
        var face = await BossArt.Load(boss);
        // 받는 사이에 다른 보스로 바뀌었으면 버린다.
        if (Boss == boss) Source = face;
    }
}

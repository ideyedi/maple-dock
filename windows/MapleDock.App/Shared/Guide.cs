using System.Windows.Input;
using Avalonia.Media;
using MapleDock.App.Settings;

namespace MapleDock.App.Shared;

/// <summary>안내에 곁들이는 그림. 처음 쓰거나 막혔을 때만 두고, 불러오는 중이나 조건에 맞는 것이 없을 때는 글자만 보인다.</summary>
public enum GuideArt
{
    None,
    Character,
    History,
    Offline,
}

/// <summary>보여 줄 내용이 없을 때의 안내.</summary>
public sealed record Guide(string Title, string? Text = null, GuideArt Art = GuideArt.None, GuideAction? Action = null)
{
    public IImage? Image => AppAssets.Empty(Art);

    /// <summary>네트워크에 닿지 못했고 저장된 값도 없을 때의 안내.</summary>
    public static Guide Offline(ICommand retry) => new(
        "연결하지 못했습니다", "네트워크를 확인하고 다시 받아 주세요.", GuideArt.Offline, new GuideAction("다시 받기", retry));

    /// <summary>넥슨이 답하지 않았거나 거절했을 때의 안내. 까닭은 알림이나 목록 아래에 적는다.</summary>
    public static Guide Failed(string title, ICommand retry) => new(title, Art: GuideArt.Offline, Action: new GuideAction("다시 받기", retry));

    /// <summary>새 버전에서 처음 열어, 저장된 기록에서 보일 값을 다시 뽑는 동안의 안내.</summary>
    public static Guide Rebuilding { get; } = new("기록을 정리하는 중입니다", "앱이 새로워져 저장된 기록을 다시 읽고 있습니다. 한 번만 하고, 새로 받지는 않습니다.");

    /// <summary>키가 없어 부를 수 없을 때의 안내. 키가 있으면 null.</summary>
    public static Guide? ForKey(KeyState state) => state switch
    {
        KeyState.Loading => new Guide("불러오는 중"),
        KeyState.Missing => new Guide("API 키를 넣어 주세요", "왼쪽 설정에서 NEXON Open API 키를 넣으면 계정의 캐릭터를 불러옵니다."),
        KeyState.Unavailable => new Guide("저장된 키를 읽지 못했습니다", "설정에서 키를 다시 저장해 보세요."),
        _ => null,
    };
}

public sealed record GuideAction(string Text, ICommand Command);

using System.Windows.Input;
using Avalonia.Media;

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
}

public sealed record GuideAction(string Text, ICommand Command);

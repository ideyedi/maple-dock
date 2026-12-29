using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MapleDock.App.Shared;

/// <summary>앱에 넣은 그림(Assets). 게임 그림은 주소로 부르고(<see cref="MapleImage"/>), 주소가 없는 물약만 넣는다.</summary>
internal static class AppAssets
{
    private static readonly ConcurrentDictionary<string, Bitmap> Loaded = new();

    public static Bitmap Menu(string name) => Load($"Menu/{name}.png");

    /// <summary>주소가 없는 물약(<see cref="MapleImage.Potion"/> 이 null)의 그림.</summary>
    public static Bitmap Potion(string id) => Load($"Potion/{id}.png");

    public static Bitmap? Empty(GuideArt art) => art switch
    {
        GuideArt.Character => Load("Empty/character.webp"),
        GuideArt.History => Load("Empty/history.webp"),
        GuideArt.Offline => Load("Empty/offline.webp"),
        _ => null,
    };

    /// <summary>배너 배경. 모르는 계열이면 어느 직업에나 맞는 것.</summary>
    public static Bitmap Hero(JobBranch branch) => Load($"Hero/{branch switch
    {
        JobBranch.Warrior => "warrior",
        JobBranch.Magician => "magician",
        JobBranch.Bowman => "bowman",
        JobBranch.Thief => "thief",
        JobBranch.Pirate => "pirate",
        _ => "default",
    }}.webp");

    private static Bitmap Load(string path) => Loaded.GetOrAdd(path, static path =>
    {
        using var file = AssetLoader.Open(new Uri($"avares://MapleDock/Assets/{path}"));
        return new Bitmap(file);
    });
}

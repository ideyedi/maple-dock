using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using MapleDock.App.Characters;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;

namespace MapleDock.Tests.App;

public class AssetTests
{
    [Theory]
    [InlineData("히어로", 1, JobBranch.Warrior)]
    [InlineData("제로", 12, JobBranch.Warrior)]
    [InlineData("아크메이지(불, 독)", 13, JobBranch.Magician)]
    [InlineData("키네시스", 22, JobBranch.Magician)]
    [InlineData("보우마스터", 23, JobBranch.Bowman)]
    [InlineData("카인", 29, JobBranch.Bowman)]
    [InlineData("나이트로드", 30, JobBranch.Thief)]
    [InlineData("듀얼블레이더", 32, JobBranch.Thief)]
    [InlineData("제논", 34, JobBranch.Thief)]
    [InlineData("호영", 38, JobBranch.Thief)]
    [InlineData("바이퍼", 39, JobBranch.Pirate)]
    [InlineData("캐논마스터", 41, JobBranch.Pirate)]
    [InlineData("은월", 45, JobBranch.Pirate)]
    [InlineData("아크", 47, JobBranch.Pirate)]
    [InlineData("렌", 48, JobBranch.Warrior)]
    [InlineData("레테", 49, JobBranch.Magician)]
    public void 직업마다_그림_주소와_계열이_있다(string job, int number, JobBranch branch)
    {
        Assert.Equal($"https://lwi.nexon.com/maplestory/guide/char_info/char{number}.png", MapleImage.JobCard(job)?.ToString());
        Assert.Equal($"https://lwi.nexon.com/maplestory/guide/char_info/char_view/char{number}.jpg", MapleImage.JobIllustration(job)?.ToString());
        Assert.Equal(branch, MapleImage.Branch(job));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("초보자")]
    public void 모르는_직업은_그림이_없다(string job)
    {
        Assert.Null(MapleImage.JobCard(job));
        Assert.Null(MapleImage.JobIllustration(job));
        Assert.Equal(JobBranch.Unknown, MapleImage.Branch(job));
    }

    /// <summary>넥슨 주소가 있으면 주소로 부르고, 없는 것만 파일로 둔다.</summary>
    [AvaloniaFact]
    public void 물약마다_그림이_주소나_파일_하나로_있다() => Assert.All(Potion.All, potion =>
        Assert.True(MapleImage.Potion(potion.Id) is null == AssetLoader.Exists(new Uri($"avares://MapleDock/Assets/Potion/{potion.Id}.png")), potion.Name));

    [AvaloniaFact]
    public void 앱에_넣은_메뉴_그림이_모두_읽힌다()
    {
        foreach (var destination in Enum.GetValues<Destination>()) Assert.NotNull(new PageItem(destination, "").Icon);
    }

    [AvaloniaFact]
    public void 넣은_메이플스토리_서체를_찾는다()
    {
        Assert.True(Application.Current!.TryGetResource("MapleFont", null, out var family));
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface((FontFamily)family!, weight: FontWeight.Bold), out var face));
        Assert.Equal("Maplestory", face.FamilyName);
    }
}

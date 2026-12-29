using Avalonia;
using MapleDock.App.Characters;
using MapleDock.App.Shared;

namespace MapleDock.Tests.App;

public class BannerTests
{
    // 글자 크기 1 일 때의 폭. 전투력은 "1억 2345만 6780" 과 "9999억 9999만 9999" 쯤이다.
    private static readonly BannerText Short = new(5, 15, 7.6);
    private static readonly BannerText Long = new(10, 15, 9.6);
    // " · 12월 23일 16:54 조회" 쯤이다.
    private const double Note = 10;
    // 발은 300×300 원본의 200번째 줄에 있다.
    private static readonly PixelRect Body = new(120, 120, 60, 80);
    // 칼을 왼쪽 아래로 늘어뜨린 캐릭터. 칼끝이 발보다 아래에 있다.
    private static readonly PixelRect Sword = new(86, 130, 92, 92);
    private static readonly Point Face = MapleImage.JobFace("비숍");

    [Fact]
    public void 자리가_넉넉하면_일러스트는_오른쪽_끝에_있고_내_캐릭터가_글자와_떨어져_있다()
    {
        var layout = BannerLayout.Full(1000, Short, Face, Body);

        Assert.False(layout.IsStacked);
        Assert.Equal(1000 - 26, layout.Illustration!.Value.Right, 0.01);
        Assert.True(layout.Character!.Value.Left > layout.TextRight);
        Assert.True(layout.Character.Value.Right < layout.Illustration.Value.Left);
        Assert.Equal(new Size(120, 160), layout.Character.Value.Size);
    }

    [Fact]
    public void 자리가_모자라면_일러스트를_민_뒤에야_내_캐릭터를_숨긴다()
    {
        var pushed = BannerLayout.Full(768, Short, Face, Sword);
        var hidden = BannerLayout.Full(768, Long, Face, Sword);

        Assert.True(pushed.Illustration!.Value.Right > 768 - 26);
        Assert.True(pushed.Character!.Value.Left > pushed.TextRight);
        Assert.Null(hidden.Character);
    }

    [Theory]
    [InlineData(368)]
    [InlineData(479)]
    [InlineData(520)]
    [InlineData(600)]
    [InlineData(768)]
    [InlineData(1300)]
    public void 일러스트는_글자와_겹치지_않거나_위아래로_나뉜다(double width)
    {
        foreach (var text in new[] { Short, Long, Short with { Note = Note }, Long with { Note = Note } })
        {
            var layout = BannerLayout.Full(width, text, Face, Body);
            Assert.True(layout.IsStacked || layout.Illustration!.Value.Left >= layout.TextRight);
            Assert.True(!layout.IsStacked || layout.Character is null);
            Assert.True(text.CombatPower * layout.PowerSize <= width - layout.TextMargin.Left);

            var thin = BannerLayout.Thin(width, text, Face);
            Assert.True(thin.Illustration is not { } picture || picture.Left >= thin.TextRight);
        }
    }

    [Theory]
    // 직업이나 길드가 길어 옆에 두면 내 캐릭터가 설 자리가 없는 폭에서는 아랫줄로 내린다.
    [InlineData(1300, 26, false, 250), InlineData(768, 15, false, 250), InlineData(768, 26, true, 250), InlineData(368, 15, true, 270)]
    public void 조회_시각은_옆에_두고_자리가_모자라면_아랫줄로_내린다(double width, double affiliation, bool isBelow, double height)
    {
        var text = Short with { Affiliation = affiliation };
        var before = BannerLayout.Full(width, text, Face, Body);
        var layout = BannerLayout.Full(width, text with { Note = Note }, Face, Body);

        Assert.Equal((isBelow, height), (layout.IsNoteBelow, layout.Height));
        // 시각을 적느라 내 캐릭터가 사라지거나 위아래로 나뉘지 않는다.
        Assert.Equal((before.Character is null, before.IsStacked), (layout.Character is null, layout.IsStacked));
        Assert.Equal((false, BannerLayout.FullHeight), (before.IsNoteBelow, before.Height));
    }

    [Fact]
    public void 폭이_480_보다_좁으면_위아래로_나눈다() => Assert.True(BannerLayout.Full(479, Short, Face, character: null).IsStacked);

    [Fact]
    public void 탭_줄은_버튼_탭_여백_차례로_줄어든다()
    {
        double[] tabs = [24, 24, 24, 24, 34, 24, 24, 24, 24, 24];
        double[] actions = [23, 64];
        var steps = Enumerable.Range(360, 700).Select(width => TabBar.Fit(width, tabs, 1, actions)).ToList();

        Assert.Equal([TabBarFit.Tight, TabBarFit.TabIcons, TabBarFit.ActionIcons, TabBarFit.Full], steps.Distinct());
        // 처음 켠 창, 가장 작은 창과, 그 창에서 옥션을 나란히 열었을 때.
        Assert.Equal(TabBarFit.Full, TabBar.Fit(960, tabs, 1, actions));
        Assert.Equal(TabBarFit.ActionIcons, TabBar.Fit(800, tabs, 1, actions));
        Assert.Equal(TabBarFit.Tight, TabBar.Fit(400, tabs, 1, actions));
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void 모르는_직업이면_방패_없이_기본_배경을_쓴다()
    {
        var banner = new BannerModel { Name = "a", Affiliation = "b", Job = "없는직업" };

        Assert.False(banner.HasShield);
        Assert.Null(banner.JobIllustration);
        Assert.Same(AppAssets.Hero(JobBranch.Unknown), banner.Backdrop);
    }

    [Fact]
    public void 발은_풀밭에_맞추고_칼끝은_그_아래로_내려간다()
    {
        foreach (var body in new[] { Body, Sword })
        {
            var place = BannerLayout.Full(928, Short, Face, body).Character!.Value;
            Assert.Equal(BannerLayout.Ground, place.Top + (CharacterSprite.Feet - body.Y) * BannerLayout.CharacterZoom);
        }
    }

    [Fact]
    public void 가장_작은_창에서도_칼을_든_캐릭터가_일러스트의_효과_앞에_선다()
    {
        var face = MapleImage.JobFace("아크메이지(불,독)");
        var layout = BannerLayout.Full(768, new BannerText(3, 15, 6), face, Sword);
        var (mine, picture) = (layout.Character!.Value, layout.Illustration!.Value);

        Assert.True(mine.Left > layout.TextRight);
        Assert.InRange(mine.Right, picture.Left, picture.Left + face.X * picture.Width);
    }

    public static TheoryData<string> JobNames => [.. MapleImage.Jobs.Select(job => job.Name).Where(name => name.Length > 0)];

    [Theory]
    [MemberData(nameof(JobNames))]
    public void 어느_직업이든_일러스트의_얼굴이_보인다(string job)
    {
        var face = MapleImage.JobFace(job);
        foreach (var width in new[] { 368.0, 448, 768, 928, 1300 })
        {
            var thin = BannerLayout.Thin(width, Short, face);
            if (thin.Illustration is { } small) Assert.Equal(BannerLayout.ThinHeight / 2, small.Y + face.Y * small.Height, 0.01);

            foreach (var body in new[] { Body, Sword })
            {
                var layout = BannerLayout.Full(width, Short, face, body);
                var picture = layout.Illustration!.Value;
                var center = picture.X + face.X * picture.Width;
                Assert.InRange(center, 0, width - 0.1 * picture.Width);
                Assert.InRange(picture.Y + face.Y * picture.Height, 0, layout.IsStacked ? 80 : 190);
                Assert.True(layout.Character is not { } mine || (mine.Left > layout.TextRight && mine.Right < center - 0.1 * picture.Width));
            }
        }
    }
}

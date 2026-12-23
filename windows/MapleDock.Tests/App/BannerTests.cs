using Avalonia;
using MapleDock.App.Characters;
using MapleDock.App.Shared;

namespace MapleDock.Tests.App;

public class BannerTests
{
    // 글자 크기 1 일 때의 폭. 전투력은 "1억 2345만 6780" 과 "9999억 9999만 9999" 쯤이다.
    private static readonly BannerText Short = new(5, 15, 7.6);
    private static readonly BannerText Long = new(10, 15, 9.6);
    private static readonly PixelSize Body = new(60, 80);

    [Fact]
    public void 자리가_넉넉하면_일러스트는_오른쪽_끝에_있고_내_캐릭터가_글자와_떨어져_있다()
    {
        var layout = BannerLayout.Full(928, Short, Body);

        Assert.False(layout.IsStacked);
        Assert.Equal(928 - 26, layout.Illustration!.Value.Right, 0.01);
        Assert.True(layout.Character!.Value.Left > layout.TextRight);
        Assert.Equal(2, layout.CharacterZoom);
    }

    [Fact]
    public void 자리가_모자라면_일러스트를_민_뒤에야_내_캐릭터를_숨긴다()
    {
        var pushed = BannerLayout.Full(768, Short, Body);
        var hidden = BannerLayout.Full(768, Long, Body);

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
        foreach (var text in new[] { Short, Long })
        {
            var layout = BannerLayout.Full(width, text, Body);
            Assert.True(layout.IsStacked || layout.Illustration!.Value.Left >= layout.TextRight);
            Assert.True(!layout.IsStacked || layout.Character is null);
            Assert.True(text.CombatPower * layout.PowerSize <= width - layout.TextMargin.Left);

            var thin = BannerLayout.Thin(width, text);
            Assert.True(thin.Illustration is not { } picture || picture.Left >= thin.TextRight);
        }
    }

    [Fact]
    public void 폭이_480_보다_좁으면_위아래로_나눈다() => Assert.True(BannerLayout.Full(479, Short, character: null).IsStacked);

    [Fact]
    public void 탭_줄은_버튼_탭_여백_차례로_줄어든다()
    {
        double[] tabs = [24, 24, 24, 24, 34, 24, 24, 24, 24];
        double[] actions = [23, 64];
        var steps = Enumerable.Range(360, 700).Select(width => TabBar.Fit(width, tabs, 1, actions)).ToList();

        Assert.Equal([TabBarFit.Tight, TabBarFit.TabIcons, TabBarFit.ActionIcons, TabBarFit.Full], steps.Distinct());
        // 가장 작은 창과, 그 창에서 옥션을 나란히 열었을 때.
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

    [Theory]
    [InlineData(60, 80, 2)]
    // 2배로는 배너보다 높거나, 무기와 날개가 넓어 일러스트를 너무 밀게 된다.
    [InlineData(60, 130, 1)]
    [InlineData(170, 90, 1)]
    public void 내_캐릭터는_2배로_그리고_너무_크면_1배로_둔다(int width, int height, int zoom)
    {
        var layout = BannerLayout.Full(928, Short, new PixelSize(width, height));

        Assert.Equal(zoom, layout.CharacterZoom);
        Assert.Equal(new Size(width * zoom, height * zoom), layout.Character!.Value.Size);
        Assert.Equal(BannerLayout.Ground, layout.Character.Value.Bottom);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using MapleDock.App.Characters;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;

namespace MapleDock.Tests.App;

public class BannerTests
{
    // 글자 크기 1 일 때의 폭. 전투력은 "1억 2345만 6780" 과 "9999억 9999만 9999" 쯤이다.
    private static readonly BannerText Short = new(5, 15, 7.6);
    private static readonly BannerText Long = new(10, 15, 9.6);
    // " · 12월 23일 16:54 조회" 쯤이다.
    private const double Note = 10;
    // "실전 예상 DPS 약 130억~170억" 과 "내 허수딜 10.37조 · 2025년 12월 28일 측정" 쯤이다.
    private const double Dps = 13;
    private const double LongDps = 17.4;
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
    public void 자리가_모자라면_일러스트를_민_뒤에야_줄이고_그래도_모자라면_글자_위에_작게_세운다()
    {
        var pushed = BannerLayout.Full(768, Short, Face, Sword);
        var shrunk = BannerLayout.Full(768, Long, Face, Sword);
        var above = BannerLayout.Full(600, Long, Face, Sword);

        Assert.True(pushed.Illustration!.Value.Right > 768 - 26);
        Assert.True(pushed.Character!.Value.Left > pushed.TextRight);
        Assert.Equal([(44, 326, 2), (34, 240, 2), (34, 240, 1)],
            new[] { pushed, shrunk, above }.Select(layout => (layout.PowerSize, layout.Illustration!.Value.Height, layout.CharacterZoom)));
        Assert.True(shrunk.Character!.Value.Left > shrunk.TextRight);
        Assert.Equal((28, Sword.Size), (above.Character!.Value.Left, PixelSize.FromSize(above.Character.Value.Size, 1)));
    }

    /// <summary>웹의 배너 시험과 같은 폭과 글자다. 조회 시각은 웹에 없는 아랫줄까지 본다.</summary>
    [Fact]
    public void 어느_폭에서도_내_캐릭터가_서고_글자와_얼굴을_가리지_않는다()
    {
        // 무기까지 든 흔한 폭이다.
        var body = new PixelRect(104, 120, 92, 80);
        Point[] faces = [new(0.23, 0.58), new(0.42, 0.35), new(0.56, 0.36)];
        for (var width = 328; width <= 1700; width += 4)
        {
            foreach (var face in faces)
            foreach (var name in new[] { 2, 6, 12 })
            foreach (var (note, dps) in new[] { (0, 0), (0, 14), (Note, 0), (Note, 14) })
            {
                var layout = BannerLayout.Full(width, new BannerText(name, 14, 6, note, dps), face, body);
                var seen = $"{width} {face} {name} {note} {dps}";
                var picture = layout.Illustration!.Value;
                var faceLeft = picture.X + (face.X - 0.14) * picture.Width;
                Assert.True(layout.IsStacked || (picture.X >= layout.TextRight && faceLeft + 0.28 * picture.Width <= width), $"일러스트 {seen}");
                Assert.True(layout.Character is not null, $"내 캐릭터가 없음 {seen}");
                var mine = layout.Character.Value;
                Assert.True(mine.Right <= faceLeft + 1, $"얼굴을 가림 {seen}");
                var isShrunk = layout.PowerSize < 44;
                Assert.Equal(250 + (isShrunk && layout.IsNoteBelow ? 20 : 0) + (isShrunk && dps > 0 ? 26 : 0), layout.Height);
                if (layout.CharacterZoom == 2)
                {
                    Assert.True(mine.Left >= layout.TextRight, $"글자를 가림 {seen}");
                    Assert.Equal(layout.Height - 18, mine.Bottom);
                }
                else Assert.Equal(layout.IsStacked ? 96 : 88, mine.Bottom);
            }
        }
    }

    [Fact]
    public void 글자_위에_세우면_얼굴을_가릴_만큼_넓은_그림은_숨긴다()
    {
        var wide = new PixelRect(20, 120, 250, 80);
        Assert.Null(BannerLayout.Full(368, Short, Face, wide).Character);
        Assert.NotNull(BannerLayout.Full(1300, Short, Face, wide).Character);
    }

    /// <summary>줄이 높거나 배너를 덜 높이면 글자 위에 선 발이 이름에 닿는다.</summary>
    [AvaloniaTheory]
    [InlineData(368, 96), InlineData(479, 96), InlineData(480, 88), InlineData(599, 88)]
    public void 좁은_배너의_글자는_내_캐릭터의_발_아래에서_시작한다(double width, double feet)
    {
        foreach (var note in new[] { "", "12월 23일 16:54 조회" })
        foreach (var dps in new[] { null, DpsLine.Expected(98_000_000) })
        {
            var banner = new CharacterBanner
            {
                VerticalAlignment = VerticalAlignment.Top,
                DataContext = new BannerModel { Name = "시험캐릭터", Affiliation = "스카니아 · 비숍", Job = "비숍", CombatPower = "1억 2345만 6780", SummaryText = "", Note = note, Dps = dps },
            };
            var window = new Window { Width = width, Height = 400, Content = banner };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var words = banner.FindControl<StackPanel>("Words")!;
            var top = words.TranslatePoint(default, banner)!.Value.Y;
            Assert.True(top >= feet, $"{note} {dps?.Text}: {top}");
            window.Close();
        }
    }

    /// <summary>DPS 줄이 있는 배너를 폭마다 그린다. MAPLEDOCK_SHOTS 에 폴더를 주었을 때만 돈다(<see cref="ScreenCaptures"/>).</summary>
    [AvaloniaFact]
    public async Task 좁은_배너_캡처()
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var rows = new StackPanel { Spacing = 10, Margin = new(10) };
        foreach (var width in new[] { 368, 448, 480, 599, 600, 700, 768 })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            foreach (var (name, image) in new[] { ("시험캐릭터", "person"), ("아주긴이름의시험캐릭터", "person-wide") })
            {
                var banner = new BannerModel
                {
                    Name = name, Affiliation = "스카니아 · 비숍 · 시험길드 길드", Job = "비숍", CombatPower = "1억 2345만 6780", SummaryText = "",
                    CharacterImage = new($"https://open.api.nexon.com/{image}.png"), Dps = DpsLine.Expected(123_456_780),
                };
                row.Children.Add(new CharacterBanner { Width = width, DataContext = banner });
                row.Children.Add(new CharacterBanner { Width = width, DataContext = banner with { Note = "12월 23일 16:54 조회" } });
            }
            rows.Children.Add(row);
        }
        var window = new Window { Width = 3150, Height = 2150, Content = rows };
        window.Show();
        await ScreenCaptures.Settle();
        ScreenCaptures.Save(window, folder, "banner-narrow");
        window.Close();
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
        foreach (var text in new[] { Short, Long, Short with { Note = Note }, Long with { Note = Note }, Short with { Dps = LongDps }, Long with { Note = Note, Dps = LongDps } })
        {
            var layout = BannerLayout.Full(width, text, Face, Body);
            Assert.True(layout.IsStacked || layout.Illustration!.Value.Left >= layout.TextRight);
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

    /// <summary>좁으면 글자가 얼굴이나 내 캐릭터 아래에 쌓여, 높이지 않으면 거기에 붙는다.</summary>
    [Theory]
    [InlineData(368), InlineData(479), InlineData(520), InlineData(600), InlineData(768), InlineData(1300)]
    public void DPS_한_줄은_좁을_때만_배너를_높인다(double width)
    {
        foreach (var note in new[] { 0, Note })
        {
            var layout = BannerLayout.Full(width, Short with { Note = note, Dps = Dps }, Face, Body);
            Assert.Equal(width < 480, layout.IsStacked);
            Assert.Equal(width >= 768 ? 250 : layout.IsNoteBelow ? 296 : 276, layout.Height);
        }
    }

    [Fact]
    public void 전투력보다_긴_DPS_줄도_내_캐릭터와_겹치지_않는다()
    {
        var text = new BannerText(3, 10, 4, Dps: LongDps);
        var layout = BannerLayout.Full(1000, text, Face, Body);

        // 물음표까지 센 폭이다.
        Assert.Equal(layout.TextMargin.Left + LongDps * BannerLayout.DpsSize + 26, layout.TextRight, 0.01);
        Assert.True(layout.Character!.Value.Left > layout.TextRight);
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

    [AvaloniaFact]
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
            var layout = BannerLayout.Full(928, Short, Face, body);
            Assert.Equal(BannerLayout.Ground, layout.Character!.Value.Top + (CharacterSprite.Feet - body.Y) * layout.CharacterZoom);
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

            foreach (var (body, text) in new[] { (Body, Short), (Sword, Short), (Body, Short with { Note = Note, Dps = Dps }), (Sword, Short with { Dps = LongDps }) })
            {
                var layout = BannerLayout.Full(width, text, face, body);
                var picture = layout.Illustration!.Value;
                var center = picture.X + face.X * picture.Width;
                Assert.InRange(center, 0, width - 0.1 * picture.Width);
                Assert.InRange(picture.Y + face.Y * picture.Height, 0, layout.IsStacked ? 80 : 190);
                Assert.True(layout.Character is not { } mine || (mine.Right < center - 0.1 * picture.Width && (layout.CharacterZoom == 1 || mine.Left > layout.TextRight)));
            }
        }
    }
}

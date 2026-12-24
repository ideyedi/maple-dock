using Avalonia;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using SkiaSharp;

namespace MapleDock.Tests.App;

public class BossArtTests
{
    [Fact]
    public void 보스컷이_있는_보스는_모두_얼굴이_있고_자리가_겹치지_않는다()
    {
        string[] names = [.. BossTable.Current.Bosses.Select(boss => boss.Name).Distinct()];
        Assert.DoesNotContain(names, name => BossArt.Find(name) is null);
        var arts = names.Append("자쿰").Append("시즌 보스 힐데").Select(name => BossArt.Find(name)!.Value).ToList();
        Assert.Equal(arts.Count, arts.Distinct().Count());
        Assert.All(arts, art => Assert.Equal(("https", "lwi.nexon.com"), (art.Address.Scheme, art.Address.Host)));
        Assert.Null(BossArt.Find("시험 보스"));
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png), InlineData(SKEncodedImageFormat.Jpeg)]
    public void 그림에서_얼굴만_자르고_자리가_없으면_버린다(SKEncodedImageFormat format)
    {
        using var source = new SKBitmap(60, 90);
        source.Erase(SKColors.Black);
        source.Erase(SKColors.Red, new SKRectI(5, 40, 25, 60));
        source.Erase(SKColors.Blue, new SKRectI(30, 50, 60, 90));
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(format, 90);
        PixelRect[] faces = [new(5, 40, 20, 20), new(30, 50, 30, 40)];
        var cut = BossArt.Cut(data.ToArray(), faces)!;
        Assert.Equal([20 * 20 * 4, 30 * 40 * 4], faces.Select(face => cut[face].Length));
        // 파랑·초록·빨강 차례. JPEG 는 색이 조금 달라지고 경계가 번져 가운데만 본다.
        Assert.True(cut[faces[0]].AsSpan((10 * 20 + 10) * 4, 3) is [< 40, < 40, > 215]);
        Assert.True(cut[faces[1]].AsSpan((20 * 30 + 15) * 4, 3) is [> 215, < 40, < 40]);
        Assert.Null(BossArt.Cut(data.ToArray(), [new(50, 0, 20, 20)]));
        Assert.Null(BossArt.Cut([1, 2, 3], faces));
    }
}

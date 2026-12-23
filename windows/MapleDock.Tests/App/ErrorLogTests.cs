using MapleDock.App.Settings;
using MapleDock.App.Shared;

namespace MapleDock.Tests.App;

public class ErrorLogTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}");

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void 오류를_이어_적고_커지면_새로_쓴다()
    {
        var log = new ErrorLog(Path.Combine(folder, "error.log"));
        log.Write("화면", null);
        Assert.False(File.Exists(log.Path));

        log.Write("화면", new InvalidOperationException("첫째"));
        log.Write("백그라운드 작업", new InvalidOperationException("둘째"));
        var text = File.ReadAllText(log.Path);
        Assert.Contains("] 화면\nSystem.InvalidOperationException: 첫째", text);
        Assert.Contains("] 백그라운드 작업\nSystem.InvalidOperationException: 둘째", text);

        // 같은 오류가 끝없이 되풀이돼도 파일은 한도 안에 머문다.
        for (var i = 0; i < 40; i++)
        {
            log.Write("화면", new InvalidOperationException(new string('x', 10_000)));
            Assert.True(new FileInfo(log.Path).Length <= ErrorLog.MaxBytes);
        }
        log.Write("화면", new InvalidOperationException("셋째"));
        text = File.ReadAllText(log.Path);
        Assert.DoesNotContain("첫째", text);
        Assert.Contains("셋째", text);
    }

    [Fact]
    public void 한_건이_아무리_길어도_한도를_넘지_않는다()
    {
        var log = new ErrorLog(Path.Combine(folder, "error.log"));
        log.Write("화면", new InvalidOperationException("먼저"));
        // 한글은 글자 하나가 3바이트다. 두 칸짜리 글자가 잘리는 자리에 걸려도 깨진 글자를 남기지 않는다.
        log.Write("화면", new InvalidOperationException(new string('가', ErrorLog.MaxBytes)));
        log.Write("화면", new InvalidOperationException(string.Concat(Enumerable.Repeat("😀", ErrorLog.MaxEntryLength))));
        log.Write("화면", new InvalidOperationException("a" + string.Concat(Enumerable.Repeat("😀", ErrorLog.MaxEntryLength))));
        var text = File.ReadAllText(log.Path);
        Assert.True(new FileInfo(log.Path).Length < ErrorLog.MaxBytes);
        Assert.Contains("먼저", text);
        Assert.Contains("(뒤는 줄였습니다)", text);
        Assert.DoesNotContain("\uFFFD", text);
    }

    [Fact]
    public void 적을_수_없어도_오류를_내지_않는다()
    {
        Directory.CreateDirectory(folder);
        var blocker = Path.Combine(folder, "blocker");
        File.WriteAllText(blocker, "");
        new ErrorLog(Path.Combine(blocker, "error.log")).Write("화면", new InvalidOperationException());
    }

    [Fact]
    public void 설정은_다_쓴_뒤에_바꿔치기하고_쓰지_못해도_오류를_내지_않는다()
    {
        var path = Path.Combine(folder, "settings.json");
        var settings = AppSettings.Load(path);
        settings.World = "스카니아";
        settings.Save();
        Assert.Equal(["settings.json"], Directory.GetFiles(folder).Select(Path.GetFileName));
        Assert.Equal("스카니아", AppSettings.Load(path).World);

        // 폴더가 있어야 할 자리에 파일이 있다. 값은 켜 둔 동안 남는다.
        var blocked = AppSettings.Load(Path.Combine(path, "settings.json"));
        blocked.World = "크로아";
        blocked.Save();
        Assert.Equal("크로아", blocked.World);
    }
}

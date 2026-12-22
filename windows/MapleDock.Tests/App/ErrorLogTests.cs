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

        log.Write("화면", new InvalidOperationException(new string('x', ErrorLog.MaxBytes)));
        log.Write("화면", new InvalidOperationException("셋째"));
        text = File.ReadAllText(log.Path);
        Assert.DoesNotContain("첫째", text);
        Assert.Contains("셋째", text);
        Assert.True(new FileInfo(log.Path).Length < ErrorLog.MaxBytes);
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

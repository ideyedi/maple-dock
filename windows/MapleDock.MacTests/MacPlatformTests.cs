using System.Runtime.InteropServices;
using MapleDock.App.Platform;

namespace MapleDock.MacTests;

public sealed class MacPlatformTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("MapleDock-").FullName;

    [Fact]
    public void 같은_자료_폴더로는_하나만_뜨고_놓으면_자리가_난다()
    {
        var path = Path.Combine(folder, "instance.lock");
        using (var first = new MacSingleInstance(path))
        {
            Assert.True(first.IsFirst);
            using var second = new MacSingleInstance(path);
            Assert.False(second.IsFirst);
            using var other = new MacSingleInstance(path + ".other");
            Assert.True(other.IsFirst);
        }
        using var next = new MacSingleInstance(path);
        Assert.True(next.IsFirst);
    }

    [Fact]
    public void 웹뷰_라이브러리가_앱_옆에_있고_부를_함수가_모두_있다()
    {
        var library = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "libMapleDockWeb.dylib"));
        foreach (var name in new[] { "start", "view", "open", "back", "reload", "keeps_login", "keep_login", "clear" })
        {
            Assert.True(NativeLibrary.TryGetExport(library, $"auction_{name}", out _), name);
        }
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}

using MapleDock.App.Auction;
using MapleDock.App.Overview;
using MapleDock.App.Settings;

namespace MapleDock.Tests.App;

public class SettingsTests : StoreTests
{
    [Fact]
    public async Task 키를_저장하면_입력_칸을_비우고_지울_때는_한_번_더_묻는다()
    {
        var access = new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), new AppSettings());
        var model = new SettingsModel(access, new AuctionModel(new FakeBrowsers()), TestApp.NoUpdate());
        Assert.False(model.SaveCommand.CanExecute(null));
        model.KeyText = "키 아님";
        await model.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("키 형식이 아닙니다", model.Error);

        model.KeyText = " dummy ";
        await model.SaveCommand.ExecuteAsync(null);
        Assert.True(model.HasKey);
        Assert.Null(model.KeyText);
        Assert.Null(model.Error);

        model.AskDeleteCommand.Execute(null);
        Assert.True(model.IsConfirmingDelete);
        Assert.True(model.HasKey);
        await model.DeleteCommand.ExecuteAsync(null);
        Assert.False(model.HasKey);
        Assert.Null(access.Client);
    }

    [Fact]
    public async Task 저장소가_고장_나면_알린다()
    {
        var access = new ApiAccess(new MemoryKeyStore { IsBroken = true }, new MemoryUsageStore(), new AppSettings());
        await access.LoadAsync();
        Assert.Equal(KeyState.Unavailable, access.KeyState);
        var model = new SettingsModel(access, new AuctionModel(new FakeBrowsers()), TestApp.NoUpdate()) { KeyText = "dummy" };
        await model.SaveCommand.ExecuteAsync(null);
        Assert.Equal("키를 저장하지 못했습니다.", model.Error);
        Assert.Equal("dummy", model.KeyText);
    }

    [Fact]
    public void 한도와_월드는_다시_켜도_남는다()
    {
        var settings = AppSettings.Load(File);
        var model = new SettingsModel(new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), settings), new AuctionModel(new FakeBrowsers()), TestApp.NoUpdate());
        Assert.False(model.ApplyCommand.CanExecute(null));
        model.PerDay = 500;
        model.ApplyCommand.Execute(null);
        settings.World = "루나";
        settings.Save();
        var reopened = AppSettings.Load(File);
        Assert.Equal((5, 500, "루나"), (reopened.PerSecond, reopened.PerDay, reopened.World));

        System.IO.File.WriteAllText(File, "{");
        Assert.Equal(1000, AppSettings.Load(File).PerDay);
    }

    [Theory]
    [InlineData("75.00", "%", "75%"), InlineData("12.34", "%", "12.34%"), InlineData("12345678", "", "1234만 5678")]
    [InlineData("50000", "", "50,000"), InlineData(null, "%", "-"), InlineData("없음", "", "없음")]
    public void 스탯_표기(string? value, string unit, string expected) => Assert.Equal(expected, StatGroup.Text(value, unit));
}

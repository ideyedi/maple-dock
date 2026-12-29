using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Settings;
using MapleDock.Core.Storage;

namespace MapleDock.App.Dummy;

/// <summary>노도핑으로 잰 허수딜을 캐릭터마다 하나 적어 둔다. 다른 화면으로 옮겨 가도 저장이 이어지도록 앱에서 하나만 둔다.</summary>
internal sealed partial class DummyModel : ObservableObject
{
    public DummyModel(ApiAccess access, SnapshotStore store, AppSettings settings)
    {
    }

    /// <summary>개요 보기를 누른 캐릭터를 연다.</summary>
    public Action<string>? OpenOverview { get; init; }

    /// <summary>기록을 저장하거나 지운 캐릭터를 알린다. 저장소에 쓴 뒤 화면 스레드에서 부른다.</summary>
    public Action<string>? Changed { get; init; }

    /// <summary>열 때와 목록이 바뀔 때 부른다. 잇달아 와도 마지막 것만 남고, 적던 글자는 지우지 않는다.</summary>
    /// <param name="active">보던 캐릭터의 ocid.</param>
    public Task ShowAsync(IReadOnlyList<SavedCharacter> characters, string? active) => Task.CompletedTask;
}

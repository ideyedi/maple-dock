using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Characters;

/// <summary>목록에 올려 둔 캐릭터들.</summary>
internal sealed partial class CharacterLibrary(ApiAccess access, SnapshotStore store) : ObservableObject
{
    [ObservableProperty]
    public partial IReadOnlyList<SavedCharacter> Characters { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>마지막으로 부른 일이 네트워크에 닿지 못해 실패했다.</summary>
    public bool IsOffline { get; private set; }

    public Task LoadAsync() => Perform(() => Task.CompletedTask);

    /// <summary>키를 발급받은 계정의 캐릭터를 불러온다.</summary>
    public Task SyncAccountAsync() => Perform(async () =>
    {
        if (access.Client is not { } client) return;
        var list = Endpoint.CharacterList.Decode(await client.GetAsync(Endpoint.CharacterList));
        await store.ReplaceAccountCharactersAsync([.. list.Accounts.SelectMany(account => account.Characters).Select(SavedCharacter.From)]);
    });

    /// <summary>닉네임으로 찾아 목록에 넣고 ocid 를 돌려준다. 실패하면 null.</summary>
    public async Task<string?> AddAsync(string name)
    {
        string? added = null;
        await Perform(async () =>
        {
            if (access.Client is not { } client) return;
            var endpoint = Endpoint.CharacterId(name);
            var ocid = endpoint.Decode(await client.GetAsync(endpoint)).Ocid;
            // 이미 계정 캐릭터로 있으면 그대로 두고, 숨겨 두었으면 다시 보인다.
            await store.SetHiddenAsync(false, ocid);
            if ((await store.CharactersAsync()).All(character => character.Ocid != ocid))
            {
                await new SnapshotLoader(client, store).RefreshAsync(CharacterResource.Basic, ocid);
                if (await store.LatestAsync(CharacterResource.Basic, ocid) is not { Value: var basic }) return;
                await store.SaveCharacterAsync(SavedCharacter.From(ocid, basic, CharacterOrigin.Manual));
            }
            added = ocid;
        });
        return added;
    }

    /// <summary>기본 정보를 새로 받아 이름·레벨이 바뀌었으면 목록을 다시 읽는다. 사용자가 부른 일이 아니라 받는 중 표시와 오류는 건드리지 않는다.</summary>
    public async Task ReloadQuietlyAsync()
    {
        try
        {
            var current = await store.CharactersAsync();
            if (!current.SequenceEqual(Characters)) Characters = current;
        }
        catch (Exception)
        {
            // 보이던 목록을 그대로 둔다.
        }
    }

    public Task RemoveAsync(SavedCharacter character) => Perform(() => store.RemoveCharacterAsync(character.Ocid));

    public Task SetHiddenAsync(bool isHidden, SavedCharacter character) => Perform(() => store.SetHiddenAsync(isHidden, character.Ocid));

    private async Task Perform(Func<Task> action)
    {
        IsLoading = true;
        IsOffline = false;
        try
        {
            await action();
            Characters = await store.CharactersAsync();
            Error = null;
        }
        catch (OperationCanceledException)
        {
            // 그 사이에 키가 바뀌었다.
        }
        catch (Exception error)
        {
            Error = ErrorMessage.For(error);
            IsOffline = error is OpenApiException { Failure: OpenApiFailure.Network };
        }
        finally
        {
            IsLoading = false;
        }
    }
}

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

    /// <summary>마지막으로 부른 일이 실패한 까닭. 넥슨 API 의 오류가 아니면 null.</summary>
    public OpenApiFailure? Failure { get; private set; }

    /// <summary>마지막으로 받은 계정 목록이 비어 있었다. 닉네임으로 더하고 빼는 일의 성패와는 따로다.</summary>
    public bool IsAccountEmpty { get; private set; }

    /// <summary>계정 목록을 받으려다 받지 못했다.</summary>
    public bool IsAccountFailed { get; private set; }

    /// <summary>계정 목록을 받지 못한 까닭. 뒤에 닉네임으로 찾다 실패해도 바뀌지 않는다.</summary>
    public string? AccountError { get; private set; }

    public Task LoadAsync() => Perform(() => Task.CompletedTask);

    /// <summary>키를 발급받은 계정의 캐릭터를 불러온다.</summary>
    public Task SyncAccountAsync() => Perform(async () =>
    {
        (IsAccountEmpty, IsAccountFailed, AccountError) = (false, false, null);
        if (access.Client is not { } client) return;
        IsAccountFailed = true;
        var list = Endpoint.CharacterList.Decode(access.TakeCheckedList() ?? await client.GetAsync(Endpoint.CharacterList));
        await store.ReplaceAccountCharactersAsync([.. list.Accounts.SelectMany(account => account.Characters).Select(SavedCharacter.From)]);
        (IsAccountEmpty, IsAccountFailed) = (list.Accounts.All(account => account.Characters.Count == 0), false);
        await UnsealAsync(client);
    });

    /// <summary>키 없이 추가한 캐릭터의 ocid 는 우리 서버만 안다. 내 키가 있으면 닉네임으로 다시 찾아 바꾼다. 찾지 못한 것은 두었다가 다음에 다시 찾는다.</summary>
    public Task UnsealAsync() => Characters.Any(character => KeylessLookup.IsSealed(character.Ocid)) && access.Client is { } client
        ? Perform(() => UnsealAsync(client))
        : Task.CompletedTask;

    /// <summary>ocid 를 바꿨다. 목록을 새로 읽기 바로 전에 부른다.</summary>
    public event Action<IReadOnlyDictionary<string, string>>? Renamed;

    private async Task UnsealAsync(OpenApiClient client)
    {
        var listed = await store.CharactersAsync();
        var renamed = new Dictionary<string, string>();
        try
        {
            foreach (var character in listed.Where(character => KeylessLookup.IsSealed(character.Ocid)))
            {
                try
                {
                    // 계정의 캐릭터를 닉네임으로도 추가했으면 넥슨에 묻지 않는다.
                    var ocid = listed.FirstOrDefault(other => !KeylessLookup.IsSealed(other.Ocid) && (other.Name, other.World) == (character.Name, character.World))?.Ocid
                        ?? await FindAsync(client, character.Name);
                    await store.RenameCharacterAsync(character.Ocid, ocid);
                    renamed[character.Ocid] = ocid;
                }
                catch (Exception error) when (SnapshotLoader.IsLimitedToCharacter(error))
                {
                    // 이름을 바꿨거나 사라진 캐릭터다. 나머지를 마저 찾는다.
                }
            }
        }
        finally
        {
            if (renamed.Count > 0) Renamed?.Invoke(renamed);
        }
    }

    /// <summary>닉네임으로 찾아 목록에 넣고 ocid 를 돌려준다. 실패하면 null. 목록에 같은 이름이 하나뿐이면 넥슨에 묻지 않는다.</summary>
    public async Task<string?> AddAsync(string name)
    {
        string? added = null;
        await Perform(async () =>
        {
            if (access.Viewer is not { } client) return;
            var ocid = Characters.Where(character => character.Name == name).Take(2).ToList() is [var listed] ? listed.Ocid : await FindAsync(client, name);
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

    private static async Task<string> FindAsync(OpenApiClient client, string name)
    {
        var endpoint = Endpoint.CharacterId(name);
        return endpoint.Decode(await client.GetAsync(endpoint)).Ocid;
    }

    private async Task Perform(Func<Task> action)
    {
        IsLoading = true;
        Failure = null;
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
            Failure = (error as OpenApiException)?.Failure;
            if (IsAccountFailed) AccountError ??= Error;
        }
        finally
        {
            IsLoading = false;
        }
    }
}

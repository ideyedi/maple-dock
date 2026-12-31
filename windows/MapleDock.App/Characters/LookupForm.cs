using MapleDock.App.Settings;

namespace MapleDock.App.Characters;

/// <summary>키도 캐릭터도 없을 때의 첫 화면. 닉네임으로 찾거나 키를 넣는 화면으로 간다. 입력과 찾기는 사이드바의 추가와 같은 것을 쓴다.</summary>
internal sealed record LookupForm(MainModel Main, ApiAccess Access);

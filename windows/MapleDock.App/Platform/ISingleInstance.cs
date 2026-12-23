namespace MapleDock.App.Platform;

/// <summary>앱을 하나만 띄운다. 놓을 때까지 자리를 지킨다.</summary>
internal interface ISingleInstance : IDisposable
{
    bool IsFirst { get; }

    /// <summary>먼저 떠 있던 앱에 창을 앞으로 꺼내 달라고 알린다.</summary>
    void CallFirst();

    /// <summary>앱을 한 번 더 켠 쪽이 알려 올 때마다 부른다. 화면 스레드가 아니다.</summary>
    void OnCalled(Action called);
}

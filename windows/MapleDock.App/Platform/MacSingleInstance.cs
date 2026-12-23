namespace MapleDock.App.Platform;

/// <summary>자료 폴더의 파일을 잠가 자리를 맡는다. 앱이 죽으면 운영체제가 잠금을 푼다.</summary>
internal sealed class MacSingleInstance : ISingleInstance
{
    private readonly FileStream? hold;

    public MacSingleInstance(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            hold = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // 먼저 뜬 앱이 잠그고 있다.
        }
    }

    public bool IsFirst => hold is not null;

    /// <summary>앱을 다시 열면 macOS 가 떠 있는 앱을 앞으로 꺼내므로 따로 알리지 않는다.</summary>
    public void CallFirst() { }

    public void OnCalled(Action called) { }

    public void Dispose() => hold?.Dispose();
}

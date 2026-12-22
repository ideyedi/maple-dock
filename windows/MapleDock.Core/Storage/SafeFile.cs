namespace MapleDock.Core.Storage;

/// <summary>작은 설정 파일을 쓰다가 꺼져도 앞서 저장한 내용이 깨지지 않게 쓴다.</summary>
public static class SafeFile
{
    /// <summary>옆에 다 쓴 뒤에 바꿔치기한다. 쓰지 못하면 false 를 돌려주고 원래 파일은 그대로 둔다.</summary>
    public static bool TryWrite(string path, byte[] content)
    {
        var draft = path + ".new";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(draft, content);
            File.Move(draft, path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // 백신이나 동기화 프로그램이 잠깐 잡고 있을 수 있다. 다음에 저장할 때 다시 쓴다.
            return false;
        }
    }
}

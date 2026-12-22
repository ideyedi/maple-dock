using System.Globalization;
using System.Text;

namespace MapleDock.App.Shared;

/// <summary>잡지 못한 오류를 이 PC 의 파일에만 남긴다. 어디로도 보내지 않는다.</summary>
/// <remarks>오류 내용에는 경로나 캐릭터 식별자가 섞일 수 있어 화면에는 보이지 않고, 사용자가 직접 열어 볼 때만 쓰인다.</remarks>
internal sealed class ErrorLog(string path, TimeProvider? time = null)
{
    /// <summary>넘으면 앞의 기록을 버리고 새로 쓴다. 같은 오류가 되풀이돼도 디스크를 채우지 않는다.</summary>
    internal const int MaxBytes = 256 * 1024;

    private readonly Lock gate = new();
    private readonly TimeProvider time = time ?? TimeProvider.System;

    public string Path => path;

    /// <summary>기록하다 난 오류는 삼킨다. 오류를 적으려다 앱이 꺼지면 안 된다.</summary>
    public void Write(string source, Exception? error)
    {
        if (error is null) return;
        var entry = string.Create(CultureInfo.InvariantCulture, $"[{time.GetLocalNow():yyyy-MM-dd HH:mm:ss}] {source}\n{error}\n\n");
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length + Encoding.UTF8.GetByteCount(entry) > MaxBytes) File.Delete(path);
                File.AppendAllText(path, entry, Encoding.UTF8);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}

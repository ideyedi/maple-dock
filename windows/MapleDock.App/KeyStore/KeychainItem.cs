using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace MapleDock.App.KeyStore;

/// <summary>`/usr/bin/security` 를 거쳐 쓰는 로그인 키체인 항목. 옥션 쿠키를 다루는 `KeychainItem.swift` 와 규칙이 같다.</summary>
/// <remarks>
/// 팀 ID 없이 서명한 앱이 Keychain API 를 직접 쓰면 다시 빌드할 때마다 키체인이 다른 앱으로 본다.
/// 항목을 만들고 읽는 주체를 `security` 로 고정해 이 문제를 피한다.
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed class KeychainItem(string service, string account)
{
    private const int ItemNotFound = 44;

    public string Service => service;
    public string Account => account;

    public string Tool { get; init; } = "/usr/bin/security";

    /// <summary>키체인 창이 뜨면 `security` 가 응답을 기다리며 멈추므로 이만큼만 기다린다.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>인자로 넘기면 다른 프로세스가 ps 로 볼 수 있어 표준 입력으로 명령을 보낸다.</summary>
    public Task SaveAsync(string text) =>
        RunAsync(["-i"], $"add-generic-password -U -s {service} -a {account} -X {Convert.ToHexStringLower(Encoding.UTF8.GetBytes(text))}\n");

    /// <summary>없으면 null.</summary>
    public Task<string?> LoadAsync() => RunAsync(["find-generic-password", "-s", service, "-a", account, "-w"]);

    /// <summary>없어도 오류가 아니다.</summary>
    public Task DeleteAsync() => RunAsync(["delete-generic-password", "-s", service, "-a", account]);

    /// <summary>항목이 없으면 null.</summary>
    private async Task<string?> RunAsync(string[] arguments, string input = "")
    {
        using var process = Process.Start(new ProcessStartInfo(Tool, arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        using var limit = new CancellationTokenSource(Timeout);
        try
        {
            await process.StandardInput.BaseStream.WriteAsync(Encoding.UTF8.GetBytes(input), limit.Token);
            process.StandardInput.Close();
            var output = await process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return process.ExitCode switch
            {
                0 => output,
                ItemNotFound => null,
                var status => throw new IOException($"security 가 {status} 로 끝났습니다."),
            };
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            throw new TimeoutException("키체인이 응답하지 않습니다.");
        }
    }
}

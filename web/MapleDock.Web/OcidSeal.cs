using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using MapleDock.Core.OpenApi;

namespace MapleDock.Web;

/// <summary>
/// 기본 키로 받은 ocid 를 브라우저에 줄 때 봉한다. ocid 에는 그것을 받은 키의 뒷부분이 들어 있을 수 있다(docs/design.md).
/// 봉하는 비밀을 기본 키에서 만들어 저장할 것이 없고, 서버가 다시 떠도 풀린다. 키를 바꾸면 풀리지 않는다. 같은 ocid 는 늘 같은 글자가 되어 브라우저가 같은 캐릭터로 안다.
/// </summary>
internal sealed class OcidSeal
{
    private const int NonceSize = 12, TagSize = 16, KeySize = 32, IdSize = 4;

    private readonly byte[] nonceKey, sealKey;
    private readonly string prefix;

    public OcidSeal(ApiKey key)
    {
        var secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(key.Value), 2 * KeySize + IdSize, info: "maple-dock ocid"u8.ToArray());
        (nonceKey, sealKey) = (secret[..KeySize], secret[KeySize..(2 * KeySize)]);
        Id = Convert.ToHexStringLower(secret.AsSpan(2 * KeySize));
        prefix = $"{KeylessLookup.SealedPrefix}{Id}.";
    }

    /// <summary>어느 키로 봉했는지 가리는 이름. 첫 화면의 data-lookup 에 적어, 키를 바꾸면 브라우저가 앞서 받은 것을 버리고 닉네임으로 다시 찾게 한다(nexon.js 의 isUsable). 키로 되돌릴 수 없다.</summary>
    public string Id { get; }

    public string Seal(string ocid)
    {
        var text = Encoding.UTF8.GetBytes(ocid);
        var bytes = new byte[NonceSize + text.Length + TagSize];
        var nonce = bytes.AsSpan(0, NonceSize);
        // 무작위로 하면 찾을 때마다 다른 글자가 된다. 내용에서 만들면 다른 ocid 에 같은 것을 두 번 쓰지 않는다.
        HMACSHA256.HashData(nonceKey, text).AsSpan(0, NonceSize).CopyTo(nonce);
        using var aes = new AesGcm(sealKey, TagSize);
        aes.Encrypt(nonce, text, bytes.AsSpan(NonceSize, text.Length), bytes.AsSpan(NonceSize + text.Length));
        return prefix + Base64Url.EncodeToString(bytes);
    }

    /// <summary>이 서버가 이 키로 봉한 것이 아니면 null.</summary>
    public string? Open(string value)
    {
        if (!value.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var letters = value.AsSpan(prefix.Length);
        var bytes = new byte[Base64Url.GetMaxDecodedLength(letters.Length)];
        if (Base64Url.DecodeFromChars(letters, bytes, out _, out var written) != OperationStatus.Done || written <= NonceSize + TagSize) return null;
        var opened = bytes.AsSpan(0, written);
        var text = new byte[written - NonceSize - TagSize];
        try
        {
            using var aes = new AesGcm(sealKey, TagSize);
            aes.Decrypt(opened[..NonceSize], opened[NonceSize..^TagSize], opened[^TagSize..], text);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        return Encoding.UTF8.GetString(text);
    }
}

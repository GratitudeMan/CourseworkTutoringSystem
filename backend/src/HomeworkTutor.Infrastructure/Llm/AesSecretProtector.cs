using System.Security.Cryptography;
using System.Text;
using HomeworkTutor.Infrastructure.Auth;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Llm;

public class AesSecretProtector(
    IOptions<LlmSettingsOptions> llmOptions,
    IOptions<JwtOptions> jwtOptions) : ISecretProtector
{
    public string Protect(string plainText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plainText);
        var key = ResolveKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(plainText);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        var payload = new byte[nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, payload, nonce.Length + tag.Length, cipher.Length);
        return Convert.ToBase64String(payload);
    }

    public string Unprotect(string cipherText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cipherText);
        var payload = Convert.FromBase64String(cipherText);
        if (payload.Length < 12 + 16 + 1)
            throw new CryptographicException("Invalid cipher payload");
        var key = ResolveKey();
        var nonce = payload.AsSpan(0, 12);
        var tag = payload.AsSpan(12, 16);
        var cipher = payload.AsSpan(28);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    private byte[] ResolveKey()
    {
        var configured = llmOptions.Value.EncryptionKey?.Trim();
        if (!string.IsNullOrEmpty(configured))
        {
            var raw = Convert.FromBase64String(configured);
            if (raw.Length != 32)
                throw new InvalidOperationException("LlmSettings:EncryptionKey must be Base64 of 32 bytes");
            return raw;
        }

        // 空字符串不能当“未配置”——否则 Worker 缺 Jwt 时会落到另一套密钥，解密失败却无感。
        var seed = jwtOptions.Value.SigningKey?.Trim();
        if (string.IsNullOrEmpty(seed))
            seed = "CHANGE_ME-DEV-SEED-MIN-32-CHARS-REPLACE-ME";
        return SHA256.HashData(Encoding.UTF8.GetBytes("llm-settings:" + seed));
    }
}

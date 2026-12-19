using System.Security.Cryptography;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Google.Apis.Util.Store;

namespace ContentFactory.GoogleServices.Infrastructure;

/// <summary>Stores Google OAuth tokens as DPAPI-protected files, decryptable only by the current Windows user.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiTokenDataStore : IDataStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ContentFactory.GoogleServices.OAuth.v1");
    private readonly string _directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ContentFactory", "GoogleServices", "OAuth");

    public async Task StoreAsync<T>(string key, T value)
    {
        Directory.CreateDirectory(_directory);
        var path = GetPath<T>(key);
        var temporary = path + ".tmp";
        var plain = JsonSerializer.SerializeToUtf8Bytes(value);
        var protectedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        try
        {
            await File.WriteAllBytesAsync(temporary, protectedBytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public async Task<T?> GetAsync<T>(string key)
    {
        var path = GetPath<T>(key);
        if (!File.Exists(path))
        {
            return default;
        }

        var protectedBytes = await File.ReadAllBytesAsync(path);
        byte[] plain;
        try
        {
            plain = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            File.Delete(path);
            return default;
        }
        try
        {
            return JsonSerializer.Deserialize<T>(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public Task DeleteAsync<T>(string key)
    {
        var path = GetPath<T>(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        return Task.CompletedTask;
    }

    private string GetPath<T>(string key)
    {
        var value = Encoding.UTF8.GetBytes($"{typeof(T).FullName}:{key}");
        var hash = Convert.ToHexString(SHA256.HashData(value));
        return Path.Combine(_directory, hash + ".dpapi");
    }
}

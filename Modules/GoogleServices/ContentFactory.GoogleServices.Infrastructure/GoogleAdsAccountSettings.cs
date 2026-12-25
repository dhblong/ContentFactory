using System.Text.Json;
using ContentFactory.GoogleServices.Application;
using Google.Apis.Util.Store;

namespace ContentFactory.GoogleServices.Infrastructure;

public sealed class GoogleAdsAccountSettings(IDataStore store, IHttpClientFactory clients) : IGoogleAdsAccountSettings
{
    internal const string StoreKey = "ads-account";
    private readonly GoogleApiClient _api = new(store, clients);

    public Task<GoogleAdsAccount?> GetAsync(CancellationToken ct) => store.GetAsync<GoogleAdsAccount?>(StoreKey);

    public Task SaveAsync(GoogleAdsAccount account, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(account);
        var normalized = new GoogleAdsAccount(
            Normalize(account.CustomerId) ?? throw new ArgumentException("Hãy nhập mã tài khoản Google Ads.", nameof(account)),
            Normalize(account.LoginCustomerId));
        return store.StoreAsync(StoreKey, normalized);
    }

    public async Task<IReadOnlyList<string>> ListAccessibleCustomersAsync(CancellationToken ct)
    {
        var token = await _api.GetAccessTokenAsync(ct);
        using var request = _api.CreateRequest(HttpMethod.Get, $"{GoogleKeywordPlanner.AdsApiBase}/customers:listAccessibleCustomers", token);
        using var response = await _api.SendAsync(request, ct);
        using var document = await GoogleApiClient.ReadJsonAsync(response, "Google Ads", ct);
        return document.RootElement.TryGetProperty("resourceNames", out var names) && names.ValueKind == JsonValueKind.Array
            ? [.. names.EnumerateArray().Select(n => n.GetString() ?? "").Select(n => n.Replace("customers/", "", StringComparison.Ordinal)).Where(n => n.Length > 0)]
            : [];
    }

    /// <summary>Bỏ dấu gạch và khoảng trắng; mã phải đúng 10 chữ số.</summary>
    private static string? Normalize(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var digits = new string([.. id.Where(c => c is not ('-' or ' '))]);
        return digits.Length == 10 && digits.All(char.IsAsciiDigit)
            ? digits
            : throw new ArgumentException($"Mã tài khoản Google Ads \"{id.Trim()}\" phải có 10 chữ số, ví dụ 123-456-7890.", nameof(id));
    }
}

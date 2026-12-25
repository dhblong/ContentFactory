using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Application;

public static class KeywordImportPreview
{
    public static IReadOnlyList<KeywordCandidate> Build(
        IEnumerable<(string Text, KeywordMetrics? Metrics, SearchStats? Search)> items,
        IReadOnlySet<string> existingKeys,
        KeywordMetricsLookup? lookup)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(existingKeys);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<KeywordCandidate>();
        foreach (var (text, metrics, search) in items)
        {
            var cleaned = KeywordText.Clean(text);
            if (!KeywordText.IsValid(cleaned))
            {
                result.Add(new KeywordCandidate(text, KeywordMetrics.Empty, CandidateStatus.Invalid, null, search));
                continue;
            }

            var key = KeywordText.Key(cleaned);
            if (!seen.Add(key))
            {
                continue;
            }

            if (existingKeys.Contains(key))
            {
                result.Add(new KeywordCandidate(cleaned, metrics ?? Lookup(lookup, key), CandidateStatus.Existing, null, search));
            }
            else if (KeywordJunk.IsStrange(cleaned))
            {
                result.Add(new KeywordCandidate(cleaned, metrics ?? KeywordMetrics.Empty, CandidateStatus.Strange, null, search));
            }
            else if (lookup is not null && lookup.MergedInto.TryGetValue(key, out var representative))
            {
                result.Add(new KeywordCandidate(cleaned, KeywordMetrics.Empty, CandidateStatus.Merged, representative, search));
            }
            else
            {
                result.Add(new KeywordCandidate(cleaned, metrics ?? Lookup(lookup, key), CandidateStatus.New, null, search));
            }
        }

        return result;
    }

    private static KeywordMetrics Lookup(KeywordMetricsLookup? lookup, string key) =>
        lookup is not null && lookup.ByKey.TryGetValue(key, out var found) ? found : KeywordMetrics.Empty;
}

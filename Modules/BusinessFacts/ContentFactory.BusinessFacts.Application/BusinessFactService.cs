using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.BusinessFacts.Domain;

namespace ContentFactory.BusinessFacts.Application;

public interface IBusinessFactService
{
    /// <summary>Ngày trên máy người dùng, dùng để biết mục nào đã quá hạn kiểm tra lại.</summary>
    DateOnly Today { get; }

    IReadOnlyList<AiModelChoice> ListAiModels();

    Task<IReadOnlyList<BusinessProfileDto>> ListAsync(CancellationToken ct);

    /// <summary>Hồ sơ kèm mọi mục, để chọn mục cho từng bài; null khi hồ sơ đã bị xóa.</summary>
    Task<ProfileFacts?> LoadAsync(Guid id, CancellationToken ct);

    Task<Result<BusinessProfileDto>> CreateAsync(string name, CancellationToken ct);

    /// <summary>Trả về tên đã làm sạch.</summary>
    Task<Result<string>> RenameAsync(Guid id, string name, CancellationToken ct);

    Task<Result<BusinessInfo>> SaveInfoAsync(Guid id, BusinessInfo info, CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<FactDto>> ListFactsAsync(Guid profileId, CancellationToken ct);

    Task<Result<FactDto>> AddFactAsync(Guid profileId, FactInput input, CancellationToken ct);

    Task<Result<FactDto>> UpdateFactAsync(Guid id, FactInput input, CancellationToken ct);

    Task DeleteFactAsync(Guid id, CancellationToken ct);

    Result CheckDocument(string document);

    /// <summary>Nhờ AI tách tài liệu thành từng mục; tài liệu dài chia nhiều phần, phần lỗi không làm dừng phần sau. Không lưu gì.</summary>
    IAsyncEnumerable<ExtractionLot> ExtractAsync(string document, AiModelChoice model, CancellationToken ct);
}

public sealed partial class BusinessFactService(
    IBusinessFactRepository repository, IFactExtractor extractor, IEnabledAiModels models, TimeProvider clock) : IBusinessFactService
{
    public const int MaxCharsPerPart = 12_000;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public IReadOnlyList<AiModelChoice> ListAiModels() => models.ListEnabled();

    public Task<IReadOnlyList<BusinessProfileDto>> ListAsync(CancellationToken ct) => repository.ListAsync(ct);

    public async Task<ProfileFacts?> LoadAsync(Guid id, CancellationToken ct) =>
        (await repository.ListAsync(ct)).FirstOrDefault(p => p.Id == id) is { } profile
            ? new ProfileFacts(profile.Name, profile.Info, await repository.ListFactsAsync(id, ct), Today)
            : null;

    public async Task<Result<BusinessProfileDto>> CreateAsync(string name, CancellationToken ct)
    {
        var checkedName = await CheckNameAsync(null, name, ct);
        if (checkedName.IsFailure)
        {
            return Result.Failure<BusinessProfileDto>(checkedName.Error);
        }

        var profile = new BusinessProfileDto(Guid.NewGuid(), checkedName.Value, BusinessInfo.Empty, 0);
        await repository.AddAsync(profile.Id, profile.Name, Now, ct);
        return Result.Success(profile);
    }

    public async Task<Result<string>> RenameAsync(Guid id, string name, CancellationToken ct)
    {
        var checkedName = await CheckNameAsync(id, name, ct);
        return checkedName.IsFailure || await repository.RenameAsync(id, checkedName.Value, Now, ct)
            ? checkedName
            : Result.Failure<string>(BusinessFactErrors.NotFound);
    }

    public async Task<Result<BusinessInfo>> SaveInfoAsync(Guid id, BusinessInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(info);
        var clean = new BusinessInfo(
            BusinessFactRules.CleanText(info.Brand),
            BusinessFactRules.CleanText(info.Offer),
            BusinessFactRules.CleanText(info.Area),
            BusinessFactRules.CleanText(info.Strengths),
            BusinessFactRules.CleanText(info.Contact),
            BusinessFactRules.CleanText(info.Avoid));
        string[] fields = [clean.Brand, clean.Offer, clean.Area, clean.Strengths, clean.Contact, clean.Avoid];
        if (fields.Any(f => f.Length > BusinessFactRules.MaxInfoLength))
        {
            return Result.Failure<BusinessInfo>(BusinessFactErrors.InfoTooLong);
        }

        return await repository.SaveInfoAsync(id, clean, Now, ct) ? Result.Success(clean) : Result.Failure<BusinessInfo>(BusinessFactErrors.NotFound);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct) => repository.DeleteAsync(id, ct);

    public Task<IReadOnlyList<FactDto>> ListFactsAsync(Guid profileId, CancellationToken ct) => repository.ListFactsAsync(profileId, ct);

    public async Task<Result<FactDto>> AddFactAsync(Guid profileId, FactInput input, CancellationToken ct)
    {
        var clean = Clean(input);
        if (clean.IsFailure)
        {
            return Result.Failure<FactDto>(clean.Error);
        }

        if ((await repository.ListAsync(ct)).All(p => p.Id != profileId))
        {
            return Result.Failure<FactDto>(BusinessFactErrors.NotFound);
        }

        var fact = new FactDto(Guid.NewGuid(), clean.Value);
        await repository.AddFactAsync(profileId, fact, Now, ct);
        return Result.Success(fact);
    }

    public async Task<Result<FactDto>> UpdateFactAsync(Guid id, FactInput input, CancellationToken ct)
    {
        var clean = Clean(input);
        if (clean.IsFailure)
        {
            return Result.Failure<FactDto>(clean.Error);
        }

        var fact = new FactDto(id, clean.Value);
        return await repository.UpdateFactAsync(fact, Now, ct) ? Result.Success(fact) : Result.Failure<FactDto>(BusinessFactErrors.NotFound);
    }

    public Task DeleteFactAsync(Guid id, CancellationToken ct) => repository.DeleteFactAsync(id, ct);

    public Result CheckDocument(string document) => BusinessFactRules.CleanText(document).Length switch
    {
        0 => Result.Failure(BusinessFactErrors.DocumentRequired),
        > BusinessFactRules.MaxDocumentLength => Result.Failure(BusinessFactErrors.DocumentTooLong),
        _ => Result.Success(),
    };

    public async IAsyncEnumerable<ExtractionLot> ExtractAsync(string document, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        var text = BusinessFactRules.CleanText(document);
        var parts = BusinessFactRules.SplitDocument(text, MaxCharsPerPart);
        // Câu gốc và con số có thể nằm vắt qua chỗ chia nên đối chiếu với cả tài liệu.
        var plain = Plain(text);
        var numbers = BusinessFactRules.Numbers(text).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            List<ExtractedFact> facts = [];
            var dropped = 0;
            string? error = null;
            try
            {
                foreach (var suggestion in await extractor.ExtractAsync(parts[i], model, ct))
                {
                    if (Check(suggestion, plain, numbers) is { } fact)
                    {
                        facts.Add(fact);
                    }
                    else
                    {
                        dropped++;
                    }
                }
            }
            catch (AiException ex)
            {
                error = ex.Message;
            }

            yield return new ExtractionLot(i + 1, parts.Count, facts, dropped, error);
        }
    }

    /// <summary>null khi mục thiếu phần chính hoặc câu gốc không có thật trong tài liệu.</summary>
    private static ExtractedFact? Check(FactSuggestion suggestion, string document, HashSet<string> numbers)
    {
        var name = Shorten(BusinessFactRules.CleanLine(suggestion.Name), BusinessFactRules.MaxFactNameLength);
        var content = BusinessFactRules.CleanText(suggestion.Content);
        var quote = Plain(suggestion.Quote);
        // Câu gốc chỉ một từ thì tài liệu nào cũng có, không chứng minh được gì.
        if (name.Length == 0 || content.Length == 0 || !quote.Contains(' ', StringComparison.Ordinal) || !document.Contains(quote, StringComparison.Ordinal))
        {
            return null;
        }

        var phrases = new List<string>();
        foreach (var phrase in BusinessFactRules.Phrases(string.Join(',', suggestion.UsedFor)))
        {
            if (phrases.Sum(p => p.Length + 2) + phrase.Length <= BusinessFactRules.MaxUsedForLength)
            {
                phrases.Add(phrase);
            }
        }

        content = Shorten(content, BusinessFactRules.MaxContentLength);
        return new ExtractedFact(
            suggestion.Kind, name, content, string.Join(", ", phrases), BusinessFactRules.CleanLine(suggestion.Quote),
            [.. BusinessFactRules.Numbers($"{name}\n{content}").Where(n => !numbers.Contains(n))]);
    }

    private static string Shorten(string text, int max) => text.Length > max ? text[..max].TrimEnd() : text;

    /// <summary>Bỏ dấu Markdown, dấu nháy và khoảng trắng thừa để so câu trích với tài liệu.</summary>
    private static string Plain(string text) => BusinessFactRules.CleanLine(Marks().Replace(text, "")).ToLowerInvariant();

    private async Task<Result<string>> CheckNameAsync(Guid? id, string name, CancellationToken ct)
    {
        var clean = BusinessFactRules.CleanLine(name);
        if (clean.Length == 0)
        {
            return Result.Failure<string>(BusinessFactErrors.NameRequired);
        }

        if (clean.Length > BusinessFactRules.MaxProfileNameLength)
        {
            return Result.Failure<string>(BusinessFactErrors.NameTooLong);
        }

        return (await repository.ListAsync(ct)).Any(p => p.Id != id && string.Equals(p.Name, clean, StringComparison.OrdinalIgnoreCase))
            ? Result.Failure<string>(BusinessFactErrors.NameTaken)
            : Result.Success(clean);
    }

    private static Result<FactInput> Clean(FactInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var clean = input with
        {
            Name = BusinessFactRules.CleanLine(input.Name),
            Content = BusinessFactRules.CleanText(input.Content),
            UsedFor = string.Join(", ", BusinessFactRules.Phrases(input.UsedFor)),
            Link = string.IsNullOrWhiteSpace(input.Link) ? null : input.Link.Trim(),
        };
        Error? error =
            clean.Name.Length == 0 ? BusinessFactErrors.FactNameRequired
            : clean.Name.Length > BusinessFactRules.MaxFactNameLength ? BusinessFactErrors.FactNameTooLong
            : clean.Content.Length == 0 ? BusinessFactErrors.ContentRequired
            : clean.Content.Length > BusinessFactRules.MaxContentLength ? BusinessFactErrors.ContentTooLong
            : clean.UsedFor.Length > BusinessFactRules.MaxUsedForLength ? BusinessFactErrors.UsedForTooLong
            : clean.Link is not null && !IsLink(clean.Link) ? BusinessFactErrors.LinkInvalid
            : null;
        return error is null ? Result.Success(clean) : Result.Failure<FactInput>(error);
    }

    private static bool IsLink(string link) =>
        link.Length <= BusinessFactRules.MaxLinkLength && Uri.TryCreate(link, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    [GeneratedRegex(@"[*_`#>|""“”‘’'\\]")]
    private static partial Regex Marks();
}

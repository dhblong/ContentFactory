using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.WritingStyles.Domain;

namespace ContentFactory.WritingStyles.Application;

public sealed class WritingStyleService(
    IWritingStyleRepository repository,
    IStyleAnalyzer analyzer,
    IArticleReader reader,
    IArticlePageSource pages,
    IEnabledAiModels models,
    TimeProvider clock) : IWritingStyleService
{
    /// <summary>Giới hạn chữ gửi AI, để vừa cửa sổ ngữ cảnh của model nhỏ và không tốn tiền ngoài ý muốn.</summary>
    public const int MaxCharsPerSample = 12_000;
    public const int MaxCharsPerAnalysis = 60_000;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public IReadOnlyList<AiModelChoice> ListAiModels() => models.ListEnabled();

    public Task<IReadOnlyList<WritingStyleDto>> ListAsync(CancellationToken ct) => repository.ListAsync(ct);

    public async Task<Result<WritingStyleDto>> CreateAsync(string name, CancellationToken ct)
    {
        var checkedName = await CheckNameAsync(null, name, ct);
        if (checkedName.IsFailure)
        {
            return Result.Failure<WritingStyleDto>(checkedName.Error);
        }

        var style = new WritingStyleDto(Guid.NewGuid(), checkedName.Value, StyleGuide.Empty, 0);
        await repository.AddAsync(style.Id, style.Name, Now, ct);
        return Result.Success(style);
    }

    public async Task<Result<string>> RenameAsync(Guid id, string name, CancellationToken ct)
    {
        var checkedName = await CheckNameAsync(id, name, ct);
        return checkedName.IsFailure || await repository.RenameAsync(id, checkedName.Value, Now, ct)
            ? checkedName
            : Result.Failure<string>(WritingStyleErrors.NotFound);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct) => repository.DeleteAsync(id, ct);

    public async Task<Result<StyleGuide>> SaveGuideAsync(Guid id, StyleGuide guide, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(guide);
        var clean = new StyleGuide(
            WritingStyleRules.CleanText(guide.Address),
            WritingStyleRules.CleanText(guide.Tone),
            WritingStyleRules.CleanText(guide.Sentences),
            WritingStyleRules.CleanText(guide.Opening),
            WritingStyleRules.CleanText(guide.Closing),
            WritingStyleRules.CleanText(guide.Headings),
            WritingStyleRules.CleanText(guide.PreferredWords),
            WritingStyleRules.CleanText(guide.AvoidWords),
            WritingStyleRules.CleanText(guide.Examples));
        string[] fields = [clean.Address, clean.Tone, clean.Sentences, clean.Opening, clean.Closing, clean.Headings, clean.PreferredWords, clean.AvoidWords, clean.Examples];
        if (fields.Any(f => f.Length > WritingStyleRules.MaxFieldLength))
        {
            return Result.Failure<StyleGuide>(WritingStyleErrors.FieldTooLong);
        }

        return await repository.SaveGuideAsync(id, clean, Now, ct)
            ? Result.Success(clean)
            : Result.Failure<StyleGuide>(WritingStyleErrors.NotFound);
    }

    public Task<IReadOnlyList<SampleDto>> ListSamplesAsync(Guid styleId, CancellationToken ct) => repository.ListSamplesAsync(styleId, ct);

    public async Task<Result<SampleDto>> AddSampleAsync(Guid styleId, SampleInput input, CancellationToken ct)
    {
        var clean = Clean(input);
        if (clean.IsFailure)
        {
            return Result.Failure<SampleDto>(clean.Error);
        }

        if ((await repository.ListAsync(ct)).All(s => s.Id != styleId))
        {
            return Result.Failure<SampleDto>(WritingStyleErrors.NotFound);
        }

        var (title, content, source) = clean.Value;
        var sample = new SampleDto(Guid.NewGuid(), title, content, source, true, WritingStyleRules.CountWords(content));
        await repository.AddSampleAsync(styleId, sample, Now, ct);
        return Result.Success(sample);
    }

    public async Task<Result> UpdateSampleAsync(Guid id, SampleInput input, CancellationToken ct)
    {
        var clean = Clean(input);
        if (clean.IsFailure)
        {
            return clean;
        }

        return await repository.UpdateSampleAsync(id, clean.Value, WritingStyleRules.CountWords(clean.Value.Content), Now, ct)
            ? Result.Success()
            : Result.Failure(WritingStyleErrors.NotFound);
    }

    public async Task<Result> SetIncludedAsync(Guid id, bool included, CancellationToken ct) =>
        await repository.SetIncludedAsync(id, included, ct) ? Result.Success() : Result.Failure(WritingStyleErrors.NotFound);

    public Task DeleteSampleAsync(Guid id, CancellationToken ct) => repository.DeleteSampleAsync(id, ct);

    public Task<Result<SampleInput>> ReadFileAsync(string path, CancellationToken ct) => reader.ReadFileAsync(path, ct);

    public async Task<Result<SampleInput>> ReadUrlAsync(string url, CancellationToken ct)
    {
        var text = (url ?? "").Trim();
        if (text.Length > 0 && !text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !uri.Host.Contains('.', StringComparison.Ordinal))
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.UrlInvalid);
        }

        var page = await pages.LoadAsync(uri, ct);
        return page.IsSuccess ? reader.ReadPage(page.Value) : Result.Failure<SampleInput>(page.Error);
    }

    public async Task<Result<StyleAnalysis>> AnalyzeAsync(Guid styleId, AiModelChoice model, CancellationToken ct)
    {
        var samples = (await repository.ListSamplesAsync(styleId, ct)).Where(s => s.Included).Select(s => s.Content).ToList();
        if (samples.Count == 0)
        {
            return Result.Failure<StyleAnalysis>(WritingStyleErrors.NoSamples);
        }

        var limit = Math.Min(MaxCharsPerSample, MaxCharsPerAnalysis / samples.Count);
        try
        {
            var guide = await analyzer.AnalyzeAsync([.. samples.Select(s => WritingStyleRules.Excerpt(s, limit))], model, ct);
            return Result.Success(new StyleAnalysis(guide, samples.Count, samples.Count(s => s.Length > limit)));
        }
        catch (AiException ex)
        {
            return Result.Failure<StyleAnalysis>(WritingStyleErrors.Ai(ex.Message));
        }
    }

    public async Task<Result<StyleGuide>> SuggestAsync(StyleBrief brief, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var description = WritingStyleRules.CleanText(brief.Description);
        if (description.Length > WritingStyleRules.MaxBriefLength)
        {
            return Result.Failure<StyleGuide>(WritingStyleErrors.BriefTooLong);
        }

        try
        {
            return Result.Success(await analyzer.SuggestAsync(brief with { Description = description }, model, ct));
        }
        catch (AiException ex)
        {
            return Result.Failure<StyleGuide>(WritingStyleErrors.Ai(ex.Message));
        }
    }

    private async Task<Result<string>> CheckNameAsync(Guid? id, string name, CancellationToken ct)
    {
        var clean = WritingStyleRules.CleanLine(name);
        if (clean.Length == 0)
        {
            return Result.Failure<string>(WritingStyleErrors.NameRequired);
        }

        if (clean.Length > WritingStyleRules.MaxNameLength)
        {
            return Result.Failure<string>(WritingStyleErrors.NameTooLong);
        }

        return (await repository.ListAsync(ct)).Any(s => s.Id != id && string.Equals(s.Name, clean, StringComparison.OrdinalIgnoreCase))
            ? Result.Failure<string>(WritingStyleErrors.NameTaken)
            : Result.Success(clean);
    }

    private static Result<SampleInput> Clean(SampleInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var content = WritingStyleRules.CleanText(input.Content);
        if (WritingStyleRules.CountWords(content) == 0)
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.ContentRequired);
        }

        if (content.Length > WritingStyleRules.MaxContentLength)
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.ContentTooLong);
        }

        // Không đặt tiêu đề thì lấy dòng đầu của bài.
        var title = WritingStyleRules.CleanLine(input.Title);
        if (title.Length == 0)
        {
            title = WritingStyleRules.CleanLine(content.Split('\n')[0].TrimStart('#', ' '));
        }

        title = title.Length > WritingStyleRules.MaxTitleLength ? title[..WritingStyleRules.MaxTitleLength].TrimEnd() : title;
        var source = string.IsNullOrWhiteSpace(input.Source) ? null : input.Source.Trim();
        return Result.Success(new SampleInput(title, content, source));
    }
}

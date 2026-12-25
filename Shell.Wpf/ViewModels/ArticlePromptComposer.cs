using System.IO;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.PromptEngine.Application;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed record ComposedPrompt(TopicItemViewModel Article, int Variant, int Variants, string System, string User, string FullText)
{
    /// <summary>Mục hồ sơ dùng cho bài; null khi chiến dịch không có hồ sơ.</summary>
    public ArticleFacts? Facts { get; init; }

    private const int MaxFileTitleLength = 80;

    public string Label => $"{Article.Number}. {Article.Text}" + (Variants > 1 ? $" · bản {Variant + 1}" : "");

    /// <summary>Tên tệp chưa có đuôi, xếp theo số thứ tự bài.</summary>
    public string FileName
    {
        get
        {
            var title = string.Concat(Article.Text.Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? ' ' : c));
            title = title.Length > MaxFileTitleLength ? title[..MaxFileTitleLength] : title;
            return $"{Article.Number:000}{(Variants > 1 ? $"-{Variant + 1}" : "")} {title.Trim().TrimEnd('.')}";
        }
    }
}

/// <param name="Error">Có giá trị khi không ghép được; khi đó danh sách rỗng.</param>
public sealed record ComposedPrompts(IReadOnlyList<ComposedPrompt> Items, string? Warning, string? Error)
{
    /// <summary>Văn phong của chiến dịch; null khi chưa chọn hoặc đã bị xóa.</summary>
    public StyleGuide? Guide { get; init; }

    /// <summary>Hồ sơ thông tin của chiến dịch; null khi chưa chọn hoặc đã bị xóa.</summary>
    public ProfileFacts? Profile { get; init; }
}

/// <summary>Ghép prompt của mọi bài từ thiết lập chiến dịch, kế hoạch bài, văn phong và hồ sơ thông tin. Không gọi AI.</summary>
public sealed class ArticlePromptComposer(IArticlePromptBuilder builder, IWritingStyleService styles, IBusinessFactService facts)
{
    /// <summary>Các quy tắc văn phong ảnh hưởng tới tiêu đề gợi ý; trống khi chưa có.</summary>
    public async Task<string> TitleStyleAsync(Guid? styleId, CancellationToken ct)
    {
        var guide = styleId is null ? null : (await styles.ListAsync(ct)).FirstOrDefault(s => s.Id == styleId)?.Guide;
        return guide is null ? "" : string.Join('\n', Rules(guide)
            .Where(r => r.Key is "Xưng hô" or "Giọng điệu" or "Tiêu đề" or "Từ nên tránh" && !string.IsNullOrWhiteSpace(r.Value))
            .Select(r => $"- {r.Key}: {r.Value.Trim().ReplaceLineEndings("; ")}"));
    }

    public async Task<ComposedPrompts> ComposeAsync(PromptSource campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        try
        {
            var details = campaign.Details;
            string? warning = null;
            StyleGuide? guide = null;
            if (details.WritingStyleId is { } styleId)
            {
                guide = (await styles.ListAsync(CancellationToken.None)).FirstOrDefault(s => s.Id == styleId)?.Guide;
                warning = guide is null ? "Văn phong của chiến dịch đã bị xóa nên prompt chưa có quy tắc văn phong."
                    : Rules(guide).All(r => string.IsNullOrWhiteSpace(r.Value)) ? "Văn phong đang chọn chưa có quy tắc nào. Hãy phân tích ở mục Bài viết mẫu."
                    : null;
            }
            else
            {
                warning = "Chiến dịch chưa chọn văn phong nên prompt chưa có quy tắc văn phong.";
            }

            var profile = details.BusinessProfileId is { } profileId ? await facts.LoadAsync(profileId, CancellationToken.None) : null;
            var selected = campaign.Articles.Select(a => profile?.Select(Topic(a))).ToList();
            if (details.BusinessProfileId is not null && profile is null)
            {
                warning = Join(warning, "Hồ sơ thông tin của chiến dịch đã bị xóa nên bài chưa có thông tin thật.");
            }
            else if (selected.SelectMany(f => f?.Expired ?? []).Select(f => f.Data.Name).Distinct().ToList() is { Count: > 0 } expired)
            {
                warning = Join(warning, $"Mục đã quá ngày kiểm tra lại nên không được đưa vào bài: {string.Join(", ", expired)}. Hãy cập nhật ở trang Hồ sơ thông tin.");
            }

            var settings = new ArticlePromptSettings(
                Enum.Parse<ArticlePromptKind>(details.ContentType.ToString()),
                details.Language, details.Goal, details.Tone, guide is null ? [] : Rules(guide), details.VariantsPerTopic, campaign.CampaignId.ToString("N"));
            List<ArticlePromptInput> articles = [.. campaign.Articles.Select((a, i) => Input(a) with { Facts = selected[i]?.Text })];
            var result = await Task.Run(() => builder.BuildAsync(settings, articles, CancellationToken.None));
            return result.IsFailure
                ? new ComposedPrompts([], null, result.Error.Message)
                : new ComposedPrompts(
                    [.. result.Value.Select(p => new ComposedPrompt(campaign.Articles[p.Article], p.Variant, details.VariantsPerTopic, p.System, p.User, p.FullText) { Facts = selected[p.Article] })],
                    articles.Count == 0 ? null : warning,
                    null)
                {
                    Guide = guide,
                    Profile = profile,
                };
        }
        catch (Exception ex)
        {
            return new ComposedPrompts([], null, $"Không ghép được prompt: {ex.Message}");
        }
    }

    private static string Join(string? first, string second) => first is null ? second : $"{first} {second}";

    private static ArticleTopic Topic(TopicItemViewModel article) => new(
        article.Text, article.Plan?.MainKeyword, article.Plan?.SecondaryKeywords ?? [], article.Facts?.Pinned ?? [], article.Facts?.Excluded ?? []);

    private static ArticlePromptInput Input(TopicItemViewModel article) => article.Plan is not { } plan
        ? new ArticlePromptInput(article.Text)
        : new ArticlePromptInput(
            article.Text, plan.MainKeyword, plan.SecondaryKeywords, Enum.Parse<ArticlePromptIntent>(plan.Intent.ToString()), plan.Reader, plan.WordCount, plan.Notes);

    private static KeyValuePair<string, string>[] Rules(StyleGuide guide) =>
    [
        new("Xưng hô", guide.Address),
        new("Giọng điệu", guide.Tone),
        new("Câu và đoạn", guide.Sentences),
        new("Mở bài", guide.Opening),
        new("Kết bài", guide.Closing),
        new("Tiêu đề", guide.Headings),
        new("Từ hay dùng", guide.PreferredWords),
        new("Từ nên tránh", guide.AvoidWords),
        new("Câu ví dụ", guide.Examples),
    ];
}

/// <summary>Ghi nhiều tệp văn bản vào thư mục người dùng chọn.</summary>
internal static class FolderExport
{
    /// <returns>Câu báo kết quả, hoặc null khi người dùng dừng hay có lỗi (đã báo).</returns>
    public static async Task<string?> WriteAsync(Services.IDialogService dialogs, IReadOnlyList<(string FileName, Func<string> Text)> files)
    {
        if (dialogs.PickFolder() is not { } folder)
        {
            return null;
        }

        var existing = files.Count(f => File.Exists(Path.Combine(folder, f.FileName)));
        if (existing > 0 && !dialogs.Confirm($"Thư mục đã có {existing} tệp trùng tên. Ghi đè các tệp đó?"))
        {
            return null;
        }

        var written = 0;
        try
        {
            foreach (var (name, text) in files)
            {
                await File.WriteAllTextAsync(Path.Combine(folder, name), text());
                written++;
            }

            return $"Đã xuất {written} tệp vào {folder}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError($"Mới xuất được {written}/{files.Count} tệp: {ex.Message}");
            return null;
        }
    }
}

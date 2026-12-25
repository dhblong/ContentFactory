using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.WritingStyles.Application;

public interface IWritingStyleRepository
{
    Task<IReadOnlyList<WritingStyleDto>> ListAsync(CancellationToken ct);

    Task AddAsync(Guid id, string name, DateTime now, CancellationToken ct);

    /// <summary>Các lệnh sửa trả về false khi dòng không còn tồn tại.</summary>
    Task<bool> RenameAsync(Guid id, string name, DateTime now, CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<bool> SaveGuideAsync(Guid id, StyleGuide guide, DateTime now, CancellationToken ct);

    Task<IReadOnlyList<SampleDto>> ListSamplesAsync(Guid styleId, CancellationToken ct);

    Task AddSampleAsync(Guid styleId, SampleDto sample, DateTime now, CancellationToken ct);

    Task<bool> UpdateSampleAsync(Guid id, SampleInput input, int wordCount, DateTime now, CancellationToken ct);

    Task<bool> SetIncludedAsync(Guid id, bool included, CancellationToken ct);

    Task DeleteSampleAsync(Guid id, CancellationToken ct);
}

public interface IStyleAnalyzer
{
    /// <exception cref="AiException">AI lỗi hoặc trả lời không dùng được.</exception>
    Task<StyleGuide> AnalyzeAsync(IReadOnlyList<string> samples, AiModelChoice model, CancellationToken ct);

    /// <summary>Không có bài mẫu nên mục câu ví dụ luôn trống.</summary>
    /// <exception cref="AiException">AI lỗi hoặc trả lời không dùng được.</exception>
    Task<StyleGuide> SuggestAsync(StyleBrief brief, AiModelChoice model, CancellationToken ct);
}

/// <summary>Lấy tiêu đề và nội dung bài viết từ tệp hoặc trang web.</summary>
public interface IArticleReader
{
    Task<Result<SampleInput>> ReadFileAsync(string path, CancellationToken ct);

    Result<SampleInput> ReadPage(ArticlePage page);
}

/// <summary>Tải một trang web theo link; Shell nối vào bộ tải trang của Crawler.</summary>
public interface IArticlePageSource
{
    Task<Result<ArticlePage>> LoadAsync(Uri url, CancellationToken ct);
}

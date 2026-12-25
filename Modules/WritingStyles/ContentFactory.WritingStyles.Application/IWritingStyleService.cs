using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.WritingStyles.Application;

public interface IWritingStyleService
{
    IReadOnlyList<AiModelChoice> ListAiModels();

    Task<IReadOnlyList<WritingStyleDto>> ListAsync(CancellationToken ct);

    Task<Result<WritingStyleDto>> CreateAsync(string name, CancellationToken ct);

    /// <summary>Trả về tên đã làm sạch.</summary>
    Task<Result<string>> RenameAsync(Guid id, string name, CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<Result<StyleGuide>> SaveGuideAsync(Guid id, StyleGuide guide, CancellationToken ct);

    Task<IReadOnlyList<SampleDto>> ListSamplesAsync(Guid styleId, CancellationToken ct);

    Task<Result<SampleDto>> AddSampleAsync(Guid styleId, SampleInput input, CancellationToken ct);

    Task<Result> UpdateSampleAsync(Guid id, SampleInput input, CancellationToken ct);

    Task<Result> SetIncludedAsync(Guid id, bool included, CancellationToken ct);

    Task DeleteSampleAsync(Guid id, CancellationToken ct);

    /// <summary>Đọc bài từ tệp để người dùng xem lại; chưa lưu.</summary>
    Task<Result<SampleInput>> ReadFileAsync(string path, CancellationToken ct);

    /// <summary>Lấy bài từ link để người dùng xem lại; chưa lưu.</summary>
    Task<Result<SampleInput>> ReadUrlAsync(string url, CancellationToken ct);

    /// <summary>Nhờ AI rút ra văn phong từ các bài đang tick; không lưu gì.</summary>
    Task<Result<StyleAnalysis>> AnalyzeAsync(Guid styleId, AiModelChoice model, CancellationToken ct);

    /// <summary>Nhờ AI soạn quy tắc từ tên văn phong, mô tả ngắn và các mục đã điền; không cần bài mẫu, không lưu gì.</summary>
    Task<Result<StyleGuide>> SuggestAsync(StyleBrief brief, AiModelChoice model, CancellationToken ct);
}

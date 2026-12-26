using System.Text.RegularExpressions;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

/// <summary>Một phần của mẫu prompt mà người dùng thấy: khối chữ, hoặc hướng biến thể với mỗi dòng một giá trị.</summary>
/// <param name="IsLocked">Chỉ xem, vì app dựa vào phần này để đọc bài AI trả về.</param>
public sealed record PromptPart(
    Guid Id, string Name, bool IsVariation, bool IsLocked, IReadOnlyList<ArticlePromptKind> Kinds, string DefaultText, string Text)
{
    public bool IsCustom => Text != DefaultText;
}

/// <summary>Bản đang sửa, chưa lưu, dùng thay cho phần cùng mã khi xem trước.</summary>
public sealed record PromptDraft(Guid PartId, string Text);

public interface IPromptTemplateService
{
    /// <summary>Mọi phần của mọi loại bài, theo thứ tự ghép vào prompt; hướng biến thể ở cuối.</summary>
    Task<IReadOnlyList<PromptPart>> ListAsync(CancellationToken ct);

    /// <summary>Các biến chèn được vào phần này; rỗng với hướng biến thể.</summary>
    IReadOnlyList<PromptVariable> Variables(PromptPart part);

    /// <returns>Lý do không lưu được, hoặc null khi hợp lệ.</returns>
    string? Check(PromptPart part, string text);

    /// <returns>Tên các thông tin mà bản mặc định đưa vào bài nhưng <paramref name="text"/> đã bỏ.</returns>
    IReadOnlyList<string> Losses(PromptPart part, string text);

    /// <summary>Lưu bản sửa. Giống bản mặc định thì quay về mặc định, để bản cập nhật app sau này vẫn có tác dụng.</summary>
    Task<Result> SaveAsync(PromptPart part, string text, CancellationToken ct);
}

public sealed partial class PromptTemplateService(IPromptLibrary library) : IPromptTemplateService
{
    public const int MaxLength = 10_000;

    public async Task<IReadOnlyList<PromptPart>> ListAsync(CancellationToken ct)
    {
        var blocks = await library.ListBlocksAsync(ct);
        var axes = await library.ListAxesAsync(ct);
        return
        [
            .. blocks.OrderBy(b => b.Slot).Select(b => new PromptPart(
                b.Id, SlotName(b.Slot), false, b.Slot == PromptSlot.OutputFormat, Kinds(b.ContentTypes), Clean(b.DefaultContent), Clean(b.Content))),
            .. axes.Select(a => new PromptPart(
                a.Id, a.Name, true, false, Kinds(a.ContentTypes), string.Join('\n', a.DefaultValues), string.Join('\n', a.Values))),
        ];
    }

    public IReadOnlyList<PromptVariable> Variables(PromptPart part) =>
        part.IsVariation || part.IsLocked ? [] : [.. PromptVariables.All.Where(v => v.Name != PromptVariables.Facts || TakesFacts(part))];

    public string? Check(PromptPart part, string text)
    {
        text = Clean(text);
        if (part.IsLocked)
        {
            return "Phần này chỉ xem được, vì app dựa vào nó để đọc bài AI trả về.";
        }

        if (text.Length == 0)
        {
            return "Nội dung không được để trống.";
        }

        if (text.Length > MaxLength)
        {
            return $"Nội dung dài {text.Length} ký tự, tối đa {MaxLength}.";
        }

        return part.IsVariation ? CheckValues(text) : CheckTemplate(part, text);
    }

    public IReadOnlyList<string> Losses(PromptPart part, string text)
    {
        if (part.IsVariation)
        {
            return [];
        }

        var before = Used(part.DefaultText);
        var after = Used(text);
        return [.. PromptVariables.All.Where(v => before.Contains(v.Name) && !after.Contains(v.Name)).Select(v => v.Label)];
    }

    public async Task<Result> SaveAsync(PromptPart part, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (Check(part, text) is { } problem)
        {
            return Result.Failure(PromptEngineErrors.InvalidTemplate(problem));
        }

        if (part.IsVariation)
        {
            var values = Values(text);
            await library.SaveAxisAsync(part.Id, string.Join('\n', values) == part.DefaultText ? null : values, ct);
        }
        else
        {
            var content = Clean(text);
            await library.SaveBlockAsync(part.Id, content == part.DefaultText ? null : content, ct);
        }

        return Result.Success();
    }

    internal static string Clean(string? text) => (text ?? "").ReplaceLineEndings("\n").Trim();

    internal static IReadOnlyList<string> Values(string text) =>
        Clean(text).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static string? CheckValues(string text)
    {
        var values = Values(text);
        return values.Count < 2 ? "Cần ít nhất 2 giá trị, mỗi dòng một giá trị."
            : values.GroupBy(v => v, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } same ? $"Giá trị \"{same.Key}\" bị lặp lại."
            : null;
    }

    private static string? CheckTemplate(PromptPart part, string text)
    {
        string? open = null;
        var openLine = 0;
        foreach (Match token in TokenPattern().Matches(text))
        {
            var line = text.AsSpan(0, token.Index).Count('\n') + 1;
            var content = token.Groups["content"].Value;
            if (!token.Value.EndsWith("}}", StringComparison.Ordinal) || !token.Value.StartsWith("{{", StringComparison.Ordinal))
            {
                return $"Dòng {line}: dấu ngoặc {{{{ }}}} chưa đủ cặp.";
            }

            var isOpen = content.StartsWith("#if:", StringComparison.Ordinal);
            var isClose = content.StartsWith("/if:", StringComparison.Ordinal);
            var name = isOpen || isClose ? content[4..] : content;
            if (PromptVariables.All.All(v => v.Name != name))
            {
                return $"Dòng {line}: không có biến {token.Value}.";
            }

            if (name == PromptVariables.Facts && !TakesFacts(part))
            {
                return $"Dòng {line}: thông tin thật chỉ đặt được ở phần Nhiệm vụ hoặc Yêu cầu, vì AI chấm bài chỉ đối chiếu với hai phần đó.";
            }

            if (isOpen && open is not null)
            {
                return $"Dòng {line}: không đặt điều kiện {token.Value} bên trong điều kiện {{{{#if:{open}}}}}.";
            }

            if (isClose && open != name)
            {
                return $"Dòng {line}: {token.Value} không có phần mở tương ứng.";
            }

            if (isOpen)
            {
                (open, openLine) = (name, line);
            }
            else if (isClose)
            {
                open = null;
            }
        }

        return open is null ? null : $"Dòng {openLine}: điều kiện {{{{#if:{open}}}}} chưa đóng bằng {{{{/if:{open}}}}}.";
    }

    private static HashSet<string> Used(string text) => [.. TokenPattern().Matches(text).Select(m => m.Groups["content"].Value)];

    private static bool TakesFacts(PromptPart part) => part.Name == SlotName(PromptSlot.Task) || part.Name == SlotName(PromptSlot.Constraints);

    private static IReadOnlyList<ArticlePromptKind> Kinds(IReadOnlySet<PromptContentType> types) =>
        [.. Enum.GetValues<ArticlePromptKind>().Where(k => types.Contains(Enum.Parse<PromptContentType>(k.ToString())))];

    private static string SlotName(PromptSlot slot) => slot switch
    {
        PromptSlot.Role => "Vai trò",
        PromptSlot.Context => "Bối cảnh",
        PromptSlot.Tone => "Văn phong",
        PromptSlot.Task => "Nhiệm vụ",
        PromptSlot.Constraints => "Yêu cầu",
        PromptSlot.OutputFormat => "Định dạng",
        _ => "Ví dụ",
    };

    // Biến đúng cú pháp, hoặc một cặp ngoặc lẻ.
    [GeneratedRegex(@"\{\{(?<content>[^{}]*)\}\}|\{\{|\}\}")]
    private static partial Regex TokenPattern();
}

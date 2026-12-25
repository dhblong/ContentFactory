using System.Text;
using System.Text.RegularExpressions;
using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Campaigns.Domain;

public sealed partial class Campaign
{
    public const int MaxNameLength = 200;
    public const int MaxGoalLength = 1000;
    public const int MaxToneLength = 1000;
    public const int MaxTopicLength = 500;
    public const int MinVariants = 1;
    public const int MaxVariants = 20;

    private static readonly Dictionary<CampaignStatus, CampaignStatus[]> AllowedTransitions = new()
    {
        [CampaignStatus.Draft] = [CampaignStatus.Ready, CampaignStatus.Cancelled],
        [CampaignStatus.Ready] = [CampaignStatus.Draft, CampaignStatus.Running, CampaignStatus.Cancelled],
        [CampaignStatus.Running] = [CampaignStatus.Paused, CampaignStatus.Completed, CampaignStatus.Cancelled],
        [CampaignStatus.Paused] = [CampaignStatus.Running, CampaignStatus.Draft, CampaignStatus.Cancelled],
        [CampaignStatus.Completed] = [CampaignStatus.Draft],
        [CampaignStatus.Cancelled] = [],
    };

    private readonly List<CampaignTopic> _topics;

    private Campaign(Guid id, CampaignDetails details, CampaignStatus status, IEnumerable<CampaignTopic> topics, DateTimeOffset createdAt, DateTimeOffset updatedAt, int version)
    {
        Id = id;
        Name = details.Name;
        Goal = details.Goal;
        ContentType = details.ContentType;
        Language = details.Language;
        Tone = details.Tone;
        VariantsPerTopic = details.VariantsPerTopic;
        WritingStyleId = details.WritingStyleId;
        BusinessProfileId = details.BusinessProfileId;
        Status = status;
        _topics = [.. topics.OrderBy(t => t.Position)];
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        Version = version;
    }

    public Guid Id { get; }

    public string Name { get; private set; }

    public string? Goal { get; private set; }

    public ContentType ContentType { get; private set; }

    public string Language { get; private set; }

    public string? Tone { get; private set; }

    public int VariantsPerTopic { get; private set; }

    /// <summary>Văn phong đã chọn; có thể trỏ tới văn phong đã bị xóa ở module Bài viết mẫu.</summary>
    public Guid? WritingStyleId { get; private set; }

    /// <summary>Hồ sơ thông tin đã chọn; có thể trỏ tới hồ sơ đã bị xóa.</summary>
    public Guid? BusinessProfileId { get; private set; }

    public CampaignStatus Status { get; private set; }

    public IReadOnlyList<CampaignTopic> Topics => _topics;

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; }

    public bool CanDelete => Status is CampaignStatus.Draft or CampaignStatus.Cancelled;

    public static Result<Campaign> Create(CampaignDetails details, TimeProvider clock)
    {
        var validated = Validate(details);
        if (validated.IsFailure)
        {
            return Result.Failure<Campaign>(validated.Error);
        }

        var now = clock.GetUtcNow();
        return Result.Success(new Campaign(Guid.NewGuid(), validated.Value, CampaignStatus.Draft, [], now, now, version: 0));
    }

    public static Campaign Rehydrate(Guid id, CampaignDetails details, CampaignStatus status, IEnumerable<CampaignTopic> topics, DateTimeOffset createdAt, DateTimeOffset updatedAt, int version) =>
        new(id, details, status, topics, createdAt, updatedAt, version);

    public Result UpdateDetails(CampaignDetails details, TimeProvider clock)
    {
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure(CampaignErrors.NotEditable);
        }

        var validated = Validate(details);
        if (validated.IsFailure)
        {
            return validated;
        }

        (Name, Goal, ContentType, Language, Tone, VariantsPerTopic, WritingStyleId, BusinessProfileId) = validated.Value;
        Touch(clock);
        return Result.Success();
    }

    public Result<TopicImport> AddTopics(string text, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure<TopicImport>(CampaignErrors.NotEditable);
        }

        var lines = text.Split('\n').Select(l => l.Replace("\r", string.Empty).Replace("\uFEFF", string.Empty).Trim()).ToList();
        if (lines.Any(l => l.Length > MaxTopicLength))
        {
            return Result.Failure<TopicImport>(CampaignErrors.TopicTooLong);
        }

        var seen = new HashSet<string>(_topics.Select(t => DedupeKey(t.Text)), StringComparer.OrdinalIgnoreCase);
        int added = 0, duplicates = 0, blank = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                blank++;
            }
            else if (!seen.Add(DedupeKey(line)))
            {
                duplicates++;
            }
            else
            {
                _topics.Add(new CampaignTopic(Guid.NewGuid(), line, _topics.Count));
                added++;
            }
        }

        Touch(clock);
        return Result.Success(new TopicImport(added, duplicates, blank));
    }

    /// <summary>Thêm tất cả hoặc không thêm bài nào.</summary>
    public Result AddArticles(IReadOnlyList<(string Title, ArticlePlan Plan)> articles, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(articles);
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure(CampaignErrors.NotEditable);
        }

        var added = new List<CampaignTopic>(articles.Count);
        foreach (var (title, plan) in articles)
        {
            var topic = CheckArticle(Guid.NewGuid(), title, plan, _topics.Count + added.Count, _topics.Concat(added));
            if (topic.IsFailure)
            {
                return topic;
            }

            added.Add(topic.Value);
        }

        _topics.AddRange(added);
        Touch(clock);
        return Result.Success();
    }

    public Result UpdateArticle(Guid topicId, string title, ArticlePlan plan, TimeProvider clock)
    {
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure(CampaignErrors.NotEditable);
        }

        var index = _topics.FindIndex(t => t.Id == topicId);
        if (index < 0)
        {
            return Result.Failure(CampaignErrors.TopicNotFound);
        }

        var topic = CheckArticle(topicId, title, plan, _topics[index].Position, _topics.Where(t => t.Id != topicId));
        if (topic.IsFailure)
        {
            return topic;
        }

        _topics[index] = topic.Value with { Facts = _topics[index].Facts };
        Touch(clock);
        return Result.Success();
    }

    public Result SetTopicFacts(Guid topicId, IReadOnlyList<Guid> pinned, IReadOnlyList<Guid> excluded, TimeProvider clock)
    {
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure(CampaignErrors.NotEditable);
        }

        var index = _topics.FindIndex(t => t.Id == topicId);
        if (index < 0)
        {
            return Result.Failure(CampaignErrors.TopicNotFound);
        }

        // Vừa ghim vừa bỏ thì lấy theo bỏ, để không gửi thông tin người dùng không muốn.
        List<Guid> removed = [.. excluded.Distinct()];
        List<Guid> kept = [.. pinned.Distinct().Except(removed)];
        _topics[index] = _topics[index] with { Facts = kept.Count + removed.Count == 0 ? null : new TopicFacts(kept, removed) };
        Touch(clock);
        return Result.Success();
    }

    private static Result<CampaignTopic> CheckArticle(Guid id, string title, ArticlePlan plan, int position, IEnumerable<CampaignTopic> others)
    {
        title = string.Join(' ', (title ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (title.Length is 0 or > MaxTopicLength)
        {
            return Result.Failure<CampaignTopic>(title.Length == 0 ? CampaignErrors.TitleRequired : CampaignErrors.TopicTooLong);
        }

        if (others.Any(t => string.Equals(DedupeKey(t.Text), DedupeKey(title), StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Failure<CampaignTopic>(CampaignErrors.DuplicateTitle(title));
        }

        var clean = ArticlePlan.Clean(plan);
        return clean.IsSuccess
            ? Result.Success(new CampaignTopic(id, title, position, clean.Value))
            : Result.Failure<CampaignTopic>(clean.Error);
    }

    public Result RemoveTopic(Guid topicId, TimeProvider clock)
    {
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure(CampaignErrors.NotEditable);
        }

        if (_topics.RemoveAll(t => t.Id == topicId) == 0)
        {
            return Result.Failure(CampaignErrors.TopicNotFound);
        }

        for (var i = 0; i < _topics.Count; i++)
        {
            _topics[i] = _topics[i] with { Position = i };
        }

        Touch(clock);
        return Result.Success();
    }

    public Result ClearTopics(TimeProvider clock)
    {
        if (Status != CampaignStatus.Draft)
        {
            return Result.Failure(CampaignErrors.NotEditable);
        }

        _topics.Clear();
        Touch(clock);
        return Result.Success();
    }

    public Result MarkReady(TimeProvider clock) =>
        Status == CampaignStatus.Draft && _topics.Count == 0
            ? Result.Failure(CampaignErrors.NoTopics)
            : MoveTo(CampaignStatus.Ready, clock);

    public Result BackToDraft(TimeProvider clock) => MoveTo(CampaignStatus.Draft, clock);

    public Result Start(TimeProvider clock) => Status == CampaignStatus.Ready ? MoveTo(CampaignStatus.Running, clock) : Invalid();

    public Result Pause(TimeProvider clock) => MoveTo(CampaignStatus.Paused, clock);

    public Result Resume(TimeProvider clock) => Status == CampaignStatus.Paused ? MoveTo(CampaignStatus.Running, clock) : Invalid();

    public Result Complete(TimeProvider clock) => MoveTo(CampaignStatus.Completed, clock);

    public Result Cancel(TimeProvider clock) => MoveTo(CampaignStatus.Cancelled, clock);

    private static Result Invalid() => Result.Failure(CampaignErrors.InvalidTransition);

    private Result MoveTo(CampaignStatus target, TimeProvider clock)
    {
        if (!AllowedTransitions[Status].Contains(target))
        {
            return Invalid();
        }

        Status = target;
        Touch(clock);
        return Result.Success();
    }

    private void Touch(TimeProvider clock) => UpdatedAt = clock.GetUtcNow();

    private static string DedupeKey(string text) => text.Normalize(NormalizationForm.FormC);

    private static Result<CampaignDetails> Validate(CampaignDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        var name = details.Name?.Trim() ?? string.Empty;
        var goal = NullIfBlank(details.Goal);
        var tone = NullIfBlank(details.Tone);
        var language = details.Language?.Trim() ?? string.Empty;

        Error? error = name switch
        {
            "" => CampaignErrors.NameRequired,
            { Length: > MaxNameLength } => CampaignErrors.NameTooLong,
            _ when goal?.Length > MaxGoalLength => CampaignErrors.GoalTooLong,
            _ when tone?.Length > MaxToneLength => CampaignErrors.ToneTooLong,
            _ when !LanguagePattern().IsMatch(language) => CampaignErrors.LanguageInvalid,
            _ when details.VariantsPerTopic is < MinVariants or > MaxVariants => CampaignErrors.VariantsOutOfRange,
            _ => null,
        };

        return error is null
            ? Result.Success(details with { Name = name, Goal = goal, Tone = tone, Language = language })
            : Result.Failure<CampaignDetails>(error);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[A-Za-z]{2}[A-Za-z-]{0,8}$")]
    private static partial Regex LanguagePattern();
}

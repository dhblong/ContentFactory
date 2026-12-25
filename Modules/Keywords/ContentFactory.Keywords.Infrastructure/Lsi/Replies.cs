namespace ContentFactory.Keywords.Infrastructure.Lsi;

// Dạng trả lời của từng prompt; khóa JSON là tên thuộc tính viết kiểu camelCase.
public sealed class LsiReply
{
    public List<string> Lsi { get; set; } = [];
}

public sealed class KeywordJudgeReply
{
    public List<int> Keep { get; set; } = [];

    public List<int> Junk { get; set; } = [];

    public List<int> OffTopic { get; set; } = [];
}

public sealed class GroupNamesReply
{
    public List<string> Groups { get; set; } = [];
}

public sealed class GroupAssignmentsReply
{
    public List<GroupAssignment> Assignments { get; set; } = [];
}

public sealed class GroupAssignment
{
    public int Group { get; set; }

    public List<int> Keywords { get; set; } = [];
}

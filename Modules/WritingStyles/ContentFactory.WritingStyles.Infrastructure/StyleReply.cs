namespace ContentFactory.WritingStyles.Infrastructure;

/// <summary>Dạng trả lời của AI khi phân tích văn phong.</summary>
public sealed class StyleReply
{
    public string Address { get; set; } = "";

    public string Tone { get; set; } = "";

    public string Sentences { get; set; } = "";

    public string Opening { get; set; } = "";

    public string Closing { get; set; } = "";

    public string Headings { get; set; } = "";

    public List<string> PreferredWords { get; set; } = [];

    public List<string> AvoidWords { get; set; } = [];

    public List<string> Examples { get; set; } = [];
}

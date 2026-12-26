using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Crawler.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class WritingStylesViewModelTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", true);
    private readonly FakeWritingStyleService _service = new();
    private readonly FakeDialogService _dialogs = new();

    private async Task<WritingStylesViewModel> PageAsync()
    {
        _service.AiModels.Add(Gemini);
        var page = new WritingStylesViewModel(_service, _dialogs, EditorVm.NoReview());
        await page.LoadCommand.ExecuteAsync(null);
        return page;
    }

    [Fact]
    public async Task Loading_opens_the_first_style_with_its_samples()
    {
        _service.Seed("Tư vấn", null, "a", "b");
        _service.Seed("Bán hàng");

        var page = await PageAsync();

        Assert.Equal(["Tư vấn", "Bán hàng"], page.Styles.Select(s => s.Name));
        Assert.Equal("Tư vấn", page.Selected!.Name);
        Assert.Equal(["a", "b"], page.Selected.Samples.Select(s => s.Title));
        Assert.Equal("Mới có 2 bài được tick. Nên có 3–5 bài, ít hơn thì kết quả dễ lệch.", page.Selected.SampleWarning);
        Assert.False(page.Styles[1].AnalyzeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Adding_renaming_and_deleting_styles_tells_the_campaign_form()
    {
        var page = await PageAsync();
        var changes = 0;
        page.StylesChanged += (_, _) => changes++;
        Assert.False(page.AddStyleCommand.CanExecute(null));

        page.NewName = "Tư vấn";
        await page.AddStyleCommand.ExecuteAsync(null);
        page.Selected!.EditedName = "Tư vấn 2";
        await page.Selected.RenameCommand.ExecuteAsync(null);
        Assert.Equal(("Tư vấn 2", "", 2), (page.Selected.Name, page.NewName, changes));

        _dialogs.ConfirmAnswer = false;
        await page.DeleteStyleCommand.ExecuteAsync(null);
        Assert.Single(page.Styles);
        _dialogs.ConfirmAnswer = true;
        await page.DeleteStyleCommand.ExecuteAsync(null);
        Assert.Empty(page.Styles);
        Assert.Null(page.Selected);
        Assert.Equal(3, changes);

        _service.NextError = new Error("x", "Đã có văn phong tên này.");
        page.NewName = "Trùng";
        await page.AddStyleCommand.ExecuteAsync(null);
        Assert.Equal(["Đã có văn phong tên này."], _dialogs.Errors);
        Assert.Equal("Trùng", page.NewName);
    }

    [Fact]
    public async Task A_sample_read_from_a_link_is_shown_before_saving()
    {
        _service.Seed("Tư vấn");
        var style = (await PageAsync()).Selected!;
        style.NewSampleCommand.Execute(null);
        style.SampleUrl = "f20.vn/bai";

        await style.ReadUrlCommand.ExecuteAsync(null);

        Assert.Equal(("Bài lấy về", "Nội dung lấy về", true), (style.SampleTitle, style.SampleContent, style.IsEditing));
        Assert.Empty(style.Samples);
        await style.SaveSampleCommand.ExecuteAsync(null);
        Assert.False(style.IsEditing);
        Assert.Equal("https://f20.vn/bai", Assert.Single(style.Samples).Source);
        Assert.Equal("1 bài mẫu", style.SampleCountText);
    }

    [Fact]
    public async Task Reading_a_file_does_not_replace_typed_text_without_asking()
    {
        _service.Seed("Tư vấn");
        var style = (await PageAsync()).Selected!;
        style.NewSampleCommand.Execute(null);
        style.SampleContent = "đang gõ";
        _dialogs.ArticleFileToPick = "C:/bai.docx";
        _dialogs.ConfirmAnswer = false;

        await style.PickFileCommand.ExecuteAsync(null);
        Assert.Equal("đang gõ", style.SampleContent);

        _dialogs.ConfirmAnswer = true;
        await style.PickFileCommand.ExecuteAsync(null);
        Assert.Equal("Nội dung lấy về", style.SampleContent);
    }

    [Fact]
    public async Task Closing_the_editor_while_a_link_loads_discards_it()
    {
        _service.Seed("Tư vấn");
        var style = (await PageAsync()).Selected!;
        style.NewSampleCommand.Execute(null);
        style.SampleUrl = "f20.vn/bai";
        _service.Gate = new TaskCompletionSource();

        var reading = style.ReadUrlCommand.ExecuteAsync(null);
        Assert.True(style.IsReading);
        style.CancelSampleCommand.Execute(null);
        await reading;

        Assert.False(style.IsReading);
        Assert.Equal("", style.SampleContent);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Samples_are_edited_deleted_and_a_failed_tick_is_reverted()
    {
        _service.Seed("Tư vấn", null, "a", "b");
        var style = (await PageAsync()).Selected!;

        style.EditSampleCommand.Execute(style.Samples[0]);
        Assert.False(style.DeleteSampleCommand.CanExecute(style.Samples[1]));
        style.SampleTitle = "a mới";
        await style.SaveSampleCommand.ExecuteAsync(null);
        Assert.Equal("a mới", style.Samples[0].Title);

        style.Samples[0].Included = false;
        await style.Samples[0].Saving;
        Assert.False(_service.Samples.Values.Single()[0].Included);
        _service.NextError = new Error("x", "mất kết nối");
        style.Samples[1].Included = false;
        await style.Samples[1].Saving;
        Assert.True(style.Samples[1].Included);
        Assert.StartsWith("Mới có 1 bài", style.SampleWarning);

        await style.DeleteSampleCommand.ExecuteAsync(style.Samples[1]);
        Assert.Equal("Chưa có bài nào được tick. Hãy thêm 3–5 bài anh ưng ý.", style.SampleWarning);
    }

    [Fact]
    public async Task Analysis_fills_empty_fields_and_only_proposes_for_the_rest()
    {
        var seeded = _service.Seed("Tư vấn", StyleGuide.Empty with { Address = "em/anh", Closing = "mời gọi" }, "a", "b", "c");
        _service.Analysis = StyleGuide.Empty with { Address = "mình/bạn", Tone = "ấm áp", Closing = "mời gọi" };
        _service.Shortened = 1;
        var style = (await PageAsync()).Selected!;
        Assert.Null(style.SampleWarning);
        Assert.False(style.SaveGuideCommand.CanExecute(null));

        await style.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal(1, style.SelectedTab);
        Assert.Equal(("em/anh", "mình/bạn"), (style.Fields[0].Value, style.Fields[0].Proposed));
        Assert.Equal(("ấm áp", null), (style.Fields[1].Value, style.Fields[1].Proposed));
        Assert.Null(style.Fields[4].Proposed);
        Assert.Equal("Đã phân tích 3 bài. 1 bài quá dài nên chỉ gửi phần đầu và phần cuối. Mục đã có chữ thì bản mới hiện bên dưới để chọn. Xem lại rồi bấm Lưu quy tắc.", style.Notice);
        Assert.Equal(seeded.Guide, _service.Styles[0].Guide);

        style.UseAllProposalsCommand.Execute(null);
        Assert.False(style.HasProposals);
        await style.SaveGuideCommand.ExecuteAsync(null);
        Assert.Equal(StyleGuide.Empty with { Address = "mình/bạn", Tone = "ấm áp", Closing = "mời gọi" }, _service.Styles[0].Guide);
        Assert.False(style.IsGuideDirty);
    }

    [Fact]
    public async Task Unsaved_rules_survive_switching_styles()
    {
        _service.Seed("A");
        _service.Seed("B");
        var page = await PageAsync();
        page.Selected!.Fields[1].Value = "đang sửa";

        page.Selected = page.Styles[1];
        page.Selected = page.Styles[0];

        Assert.Equal("đang sửa", page.Selected.Fields[1].Value);
        Assert.True(page.Selected.IsGuideDirty);
    }

    [Fact]
    public async Task Analysis_can_be_cancelled_and_errors_are_shown()
    {
        _service.Seed("A", null, "a");
        var style = (await PageAsync()).Selected!;
        _service.Gate = new TaskCompletionSource();

        var running = style.AnalyzeCommand.ExecuteAsync(null);
        Assert.True(style.IsAnalyzing);
        style.CancelAnalyzeCommand.Execute(null);
        await running;
        Assert.Equal(("Đã hủy phân tích.", false), (style.Notice, style.IsAnalyzing));

        _service.Gate = null;
        _service.NextError = new Error("x", "Gemini lỗi: 401");
        await style.AnalyzeCommand.ExecuteAsync(null);
        Assert.Equal(["Gemini lỗi: 401"], _dialogs.Errors);
    }

    [Fact]
    public async Task Without_ai_analysis_is_disabled_until_one_is_enabled()
    {
        _service.Seed("A", null, "a");
        var page = await PageAsync();
        _service.AiModels.Clear();
        page.RefreshAiModels();
        Assert.False(page.Selected!.AnalyzeCommand.CanExecute(null));
        Assert.False(page.HasAiModels);
        _service.AiModels.Add(Gemini);
        page.RefreshAiModels();
        Assert.True(page.Selected.AnalyzeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Campaign_keeps_its_style_and_shows_when_it_was_deleted()
    {
        var campaigns = new FakeCampaignService();
        var editor = EditorVm.Create(campaigns, _dialogs);
        var style = new WritingStyleOption(Guid.NewGuid(), "Tư vấn");
        editor.SetWritingStyles([style]);
        editor.StartNew();
        editor.Name = "A";
        Assert.Equal(WritingStyleOption.None, editor.SelectedStyle);

        editor.SelectedStyle = style;
        Assert.True(editor.IsDirty);
        editor.SelectedStyle = null;
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(style, editor.SelectedStyle);
        var id = editor.CampaignId!.Value;

        editor.SetWritingStyles([]);
        Assert.Equal(WritingStyleOption.DeletedName, editor.SelectedStyle!.Name);
        editor.StartNew();
        Assert.Equal(WritingStyleOption.None, editor.SelectedStyle);
        await editor.LoadAsync(id);
        Assert.Equal((style.Id, false), (editor.WritingStyleId, editor.IsDirty));
    }

    [Fact]
    public async Task Article_pages_follow_redirects_and_explain_failures()
    {
        var ct = TestContext.Current.CancellationToken;
        var start = new Uri("http://a.vn/");
        var end = new Uri("https://a.vn/bai");
        var fetcher = new Pages(url => url == start ? Page(301, null, end) : Page(200, "<p>x</p>"));

        Assert.Equal(new ArticlePage(end, "<p>x</p>"), (await new CrawlerArticlePageSource(fetcher).LoadAsync(start, ct)).Value);

        Assert.StartsWith("Trang trả về lỗi 404.", (await Load(Page(404, "x"))).Error.Message);
        Assert.Equal("Link này không phải trang bài viết.", (await Load(Page(200, null))).Error.Message);
        Assert.Equal("Trang chuyển hướng quá nhiều lần.", (await Load(Page(302, null, start))).Error.Message);
        Assert.Equal("Hết giờ", (await Load(new FetchResult(null, null, null, null, false, 1, "Hết giờ"))).Error.Message);

        Task<Result<ArticlePage>> Load(FetchResult reply) => new CrawlerArticlePageSource(new Pages(_ => reply)).LoadAsync(start, ct);
        static FetchResult Page(int status, string? body, Uri? location = null) => new(status, "text/html", location, body, false, 1, null);
    }

    private sealed class Pages(Func<Uri, FetchResult> reply) : IPageFetcher
    {
        public Task<FetchResult> FetchAsync(Uri url, CancellationToken ct) => Task.FromResult(reply(url));
    }

    [Fact]
    public async Task Sample_articles_are_scored_against_the_rules_on_screen()
    {
        var service = new FakeWritingStyleService();
        service.Seed("Tư vấn", StyleGuide.Empty, "Bài 1", "Bài 2");
        service.AiModels.Add(new("AI", ContentFactory.Ai.AiKind.OpenAI, "k", "m", "", true));
        var ai = new ContentFactory.ContentGeneration.Tests.QueueAi();
        var vm = new WritingStylesViewModel(service, _dialogs, EditorVm.NoReview(ai));
        await vm.LoadCommand.ExecuteAsync(null);
        var style = vm.Selected!;
        Assert.False(style.ScoreSamplesCommand.CanExecute(null));

        style.Fields[0].Value = "xưng mình, gọi bạn";
        ai.Replies(ReviewBench.Good, "hỏng", "hỏng");
        await style.ScoreSamplesCommand.ExecuteAsync(null);

        Assert.Equal("100 điểm", style.Samples[0].ScoreText);
        Assert.StartsWith("Chưa chấm được", style.Samples[1].ScoreText);
        Assert.Equal([style.Samples[1].ScoreText!], _dialogs.Errors);
        Assert.Contains("Đã chấm 1 bài mẫu, thấp nhất 100 điểm", style.Notice);
        Assert.False(style.IsAnalyzing);
    }

    [Fact]
    public async Task Rules_are_suggested_from_a_brief_without_samples_or_overwriting()
    {
        _service.Seed("Bán hàng");
        _service.Analysis = StyleGuide.Empty with { Address = "mình/bạn", Tone = "ấm áp" };
        var page = await PageAsync();
        var style = page.Selected!;
        Assert.False(style.AnalyzeCommand.CanExecute(null));
        style.Fields[0].Value = "em/anh";
        style.Brief = "thân thiện";

        await style.SuggestCommand.ExecuteAsync(null);

        Assert.Equal(new StyleBrief("Bán hàng", "thân thiện", StyleGuide.Empty with { Address = "em/anh" }), _service.LastBrief);
        Assert.Equal(("em/anh", "mình/bạn"), (style.Fields[0].Value, style.Fields[0].Proposed));
        Assert.Equal("ấm áp", style.Fields[1].Value);
        Assert.Equal("AI đã gợi ý quy tắc. Mục đã có chữ thì bản mới hiện bên dưới để chọn. Xem lại rồi bấm Lưu quy tắc.", style.Notice);
        Assert.Equal(StyleGuide.Empty, _service.Styles[0].Guide);

        _service.Gate = new TaskCompletionSource();
        var running = style.SuggestCommand.ExecuteAsync(null);
        Assert.False(style.SuggestCommand.CanExecute(null));
        style.CancelAnalyzeCommand.Execute(null);
        await running;
        Assert.Equal("Đã hủy gợi ý.", style.Notice);

        _service.AiModels.Clear();
        page.RefreshAiModels();
        Assert.False(style.SuggestCommand.CanExecute(null));
    }
}

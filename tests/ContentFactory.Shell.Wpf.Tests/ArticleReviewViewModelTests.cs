using System.IO;
using ContentFactory.Ai;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.ContentGeneration.Tests;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Chiến dịch có văn phong, dịch vụ viết và chấm thật dùng chung một kho trong bộ nhớ.</summary>
internal sealed class ReviewBench
{
    public const string Good = """{"aspects":[{"id":"Address","verdict":"met"}],"claims":[]}""";
    public const string Wrong = """{"aspects":[{"id":"Address","verdict":"wrong","issues":[{"quote":"Quý khách nên chọn","fix":"Gọi người đọc là bạn"}]}],"claims":["giá 200.000 đồng"]}""";

    public ReviewBench()
    {
        Writer.Models.AddRange([new("Viết", AiKind.OpenAI, "k", "m", "", true, 1, 2), new("Chấm", AiKind.Claude, "k", "c", "", false, 3, 15)]);
        var writing = new ArticleWritingService(Repository, Writer, Writer, new JumpingClock());
        Editor = EditorVm.Create(Campaigns, Dialogs, styles: Styles, writing: writing, reviews: new ArticleReviewService(Repository, Reviewer, new JumpingClock()));
        List = new CampaignListViewModel(Campaigns, Editor, Dialogs, writing);
    }

    public FakeCampaignService Campaigns { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public FakeWritingStyleService Styles { get; } = new();

    public MemoryRepository Repository { get; } = new();

    public ScriptedAi Writer { get; } = new();

    public QueueAi Reviewer { get; } = new();

    public CampaignEditorViewModel Editor { get; }

    public CampaignListViewModel List { get; }

    public WrittenArticlesViewModel Written => Editor.Written;

    /// <summary>Mở chiến dịch và viết xong mọi bài.</summary>
    public async Task OpenAsync(params string[] articles)
    {
        foreach (var title in articles)
        {
            Writer.Script($"Viết {title} #0", () => new($"# {title}\nMeta description: mô tả {title}\n\nQuý khách nên chọn {title}, giá 200.000 đồng.", AiTextStop.Complete, 100, 1000));
        }

        var style = Styles.Seed("Tư vấn", StyleGuide.Empty with { Address = "xưng mình, gọi bạn" });
        var id = Campaigns.Seed("Đèn ngủ", CampaignState.Draft, articles).Id;
        Campaigns.SetStyle(id, style.Id);
        await Editor.LoadAsync(id);
        Editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        await Editor.TabLoad;
        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;
    }

    /// <summary>Chấm lần lượt, không tự sửa.</summary>
    public async Task ScoreAsync(params string[] verdicts)
    {
        Written.ThresholdText = "0";
        Written.ParallelText = "1";
        Reviewer.Replies(verdicts);
        await Written.ReviewCommand.ExecuteAsync(null);
        await Written.Run;
        Written.ThresholdText = "80";
    }
}

public sealed class ArticleReviewViewModelTests
{
    private readonly ReviewBench _bench = new();

    private WrittenArticlesViewModel Written => _bench.Written;

    [Fact]
    public async Task Scoring_uses_another_ai_asks_first_and_puts_problem_articles_on_top()
    {
        await _bench.OpenAsync("Bài A", "Bài B", "Bài C");
        Assert.Equal(("Viết", "Chấm"), (Written.SelectedAiModel!.Name, Written.SelectedReviewModel!.Name));
        Assert.Equal("Chấm văn phong 3 bài", Written.ReviewButtonText);

        await _bench.ScoreAsync(ReviewBench.Good, ReviewBench.Wrong, ReviewBench.Good);

        Assert.Contains("Chấm 3 bài bằng Chấm?", Assert.Single(_bench.Dialogs.Confirmations));
        Assert.Equal("Đã chấm xong.", Written.Notice);
        Assert.Contains("Quý khách nên chọn", Written.Items[1].ReviewDetails);
        Assert.Contains("dưới ngưỡng 80", Written.Items[1].WarningText);
        Assert.Contains("1 câu có số liệu", Written.Items[1].WarningText);
        Written.Filter = WrittenFilter.ToReview;
        Assert.Equal("2. Bài B", Written.VisibleItems[0].Label);
        Assert.Equal(3, Written.VisibleItems.Count);
    }

    [Fact]
    public async Task Approving_moves_to_the_next_article_and_only_approved_ones_are_exported()
    {
        await _bench.OpenAsync("Bài A", "Bài B");
        Written.Filter = WrittenFilter.ToReview;
        Written.Selected = Written.VisibleItems[0];
        Assert.False(Written.ReturnCommand.CanExecute(null));

        await Written.ApproveCommand.ExecuteAsync(null);
        Assert.Equal("2. Bài B", Written.Selected!.Label);
        Written.ReturnNote = "Thêm phần bảo quản";
        await Written.ReturnCommand.ExecuteAsync(null);

        Assert.Equal(("", 0), (Written.ReturnNote, Written.VisibleItems.Count));
        Assert.Equal(["Đã duyệt", "Trả lại: Thêm phần bảo quản"], Written.Items.Select(i => i.DecisionText));
        var folder = Directory.CreateTempSubdirectory("cf-export").FullName;
        try
        {
            _bench.Dialogs.FolderToPick = folder;
            await Written.ExportMarkdownCommand.ExecuteAsync(null);
            Assert.Equal("001 Bài A.md", Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        _bench.Reviewer.Replies("# Bài B\nMeta description: m\n\nBài B có phần bảo quản.");
        await Written.ReworkCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Contains("Thêm phần bảo quản", Assert.Single(_bench.Reviewer.Calls).User);
        Assert.Equal((ArticleSource.Reworked, ReviewDecision.Pending), (Written.Items[1].Current!.Source, Written.Items[1].Review.Decision));
    }

    [Fact]
    public async Task Good_articles_are_approved_together_but_flagged_ones_are_not()
    {
        await _bench.OpenAsync("Bài A", "Bài B");
        await _bench.ScoreAsync(ReviewBench.Good, ReviewBench.Wrong);
        foreach (var item in Written.Items)
        {
            item.Notes = [];
        }

        await Written.BulkApproveCommand.ExecuteAsync(null);

        Assert.Contains("Duyệt 1 bài", _bench.Dialogs.Confirmations[^1]);
        Assert.Equal([ReviewDecision.Approved, ReviewDecision.Pending], Written.Items.Select(i => i.Review.Decision));
    }

    [Fact]
    public async Task Edited_article_becomes_a_new_version_and_unsaved_edits_are_protected()
    {
        await _bench.OpenAsync("Bài A");
        Written.Selected = Written.Items[0];
        await Written.ApproveCommand.ExecuteAsync(null);
        Written.EditCommand.Execute(null);
        Assert.False(Written.HasUnsavedEdit);
        Written.EditBody = "Bạn nên chọn bài A.";
        Assert.True(Written.HasUnsavedEdit);

        _bench.Dialogs.ConfirmAnswer = false;
        Written.CancelEditCommand.Execute(null);
        Assert.True(Written.IsEditing);

        await Written.SaveEditCommand.ExecuteAsync(null);
        var item = Written.Items[0];
        Assert.False(Written.IsEditing);
        Assert.Equal((2, ArticleSource.Edited, ReviewDecision.Pending), (item.Current!.Number, item.Current.Source, item.Review.Decision));
        Assert.Equal("Bạn nên chọn bài A.", item.Current.Body);
    }

    [Fact]
    public async Task Reviewing_right_after_writing_and_a_campaign_without_style_are_handled()
    {
        await _bench.OpenAsync("Bài A");
        Written.ReviewAfterWriting = true;
        Written.ThresholdText = "0";
        _bench.Reviewer.Replies(ReviewBench.Good);
        Written.Selected = Written.Items[0];
        await Written.RewriteCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Equal((100, "Đã viết và chấm xong."), (Written.Items[0].Review.Score!.Points, Written.Notice));

        var plain = _bench.Campaigns.Seed("Khác", CampaignState.Draft, "Bài X").Id;
        await _bench.Editor.LoadAsync(plain);
        await _bench.Editor.TabLoad;
        Assert.False(Written.ReviewCommand.CanExecute(null));
        Assert.Contains("Chọn văn phong", Written.ReviewSummary);
    }
}

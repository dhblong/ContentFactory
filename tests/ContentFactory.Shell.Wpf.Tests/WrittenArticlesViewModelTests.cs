using System.IO;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.ContentGeneration.Tests;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Dùng dịch vụ viết bài thật, chỉ thay AI, kho và đồng hồ.</summary>
public sealed class WrittenArticlesViewModelTests
{
    private static readonly AiModelChoice Priced = new("AI", AiKind.OpenAI, "k", "m", "", true, 1, 2);

    private readonly FakeCampaignService _campaigns = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeKeepAwake _keepAwake = new();
    private readonly MemoryRepository _repository = new();
    private readonly ScriptedAi _ai = new();
    private readonly JumpingClock _clock = new();
    private readonly ArticleWritingService _writing;
    private readonly CampaignEditorViewModel _editor;
    private readonly CampaignListViewModel _list;

    public WrittenArticlesViewModelTests()
    {
        _ai.Models.Add(Priced);
        _writing = new ArticleWritingService(_repository, _ai, _ai, _clock);
        _editor = EditorVm.Create(_campaigns, _dialogs, writing: _writing, keepAwake: _keepAwake);
        _list = new CampaignListViewModel(_campaigns, _editor, _dialogs, _writing);
    }

    private WrittenArticlesViewModel Written => _editor.Written;

    [Fact]
    public async Task Trial_preselects_five_articles_writes_them_and_keeps_the_campaign_a_draft()
    {
        await OpenAsync(CampaignState.Draft, 8);

        Assert.Equal(5, Written.Items.Count(i => i.IsTrial));
        Assert.Equal("Viết thử 5 bài", Written.TrialText);
        Assert.False(Written.WriteAllCommand.CanExecute(null));
        Written.Items[0].IsTrial = false;
        Assert.Equal("Viết thử 4 bài", Written.TrialText);

        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;

        Assert.Equal(4, _ai.Calls.Count);
        Assert.Equal((CampaignState.Draft, 4, "Đã viết xong."), (_editor.State, Written.DoneCount, Written.Notice));
        Assert.Equal([true, false], _keepAwake.Calls);
        Assert.Contains("4/8 bài", Written.ProgressText);
        Assert.Contains("4.400 token", Written.ProgressText);
        Assert.Empty(_dialogs.Confirmations);
    }

    [Fact]
    public async Task Waiting_for_a_busy_ai_and_failed_articles_are_announced()
    {
        await OpenAsync(CampaignState.Draft, 1);
        _ai.Before = (_, _) => throw new AiCallException(AiFailure.Transient, "AI quá tải.");

        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;

        Assert.Equal(["AI quá tải. App tự thử lại sau 5 giây.", "Đã chạy xong, còn 1 bài lỗi."], _dialogs.Errors);
    }

    [Fact]
    public async Task Retry_notice_goes_away_once_the_ai_answers_again()
    {
        await OpenAsync(CampaignState.Draft, 2);
        Written.ParallelText = "1";
        var gate = new TaskCompletionSource();
        _ai.Before = (call, _) => call switch
        {
            1 => throw new AiCallException(AiFailure.Transient, "AI quá tải."),
            2 => Task.CompletedTask,
            _ => gate.Task,
        };

        await Written.TrialCommand.ExecuteAsync(null);
        for (var i = 0; i < 500 && (Written.DoneCount < 1 || Written.Notice is not null); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        var (running, done, notice) = (Written.IsRunning, Written.DoneCount, Written.Notice);
        gate.SetResult();
        await Written.Run;
        Assert.Equal((true, 1, null), (running, done, notice));
        Assert.Equal(["AI quá tải. App tự thử lại sau 5 giây."], _dialogs.Errors);
    }

    [Fact]
    public async Task Writing_all_asks_with_cost_keeps_trial_articles_and_completes_the_campaign()
    {
        await OpenAsync(CampaignState.Draft, 7);
        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;
        await _editor.MarkReadyCommand.ExecuteAsync(null);
        await _editor.TabLoad;
        Written.CapText = "2,5";

        await Written.WriteAllCommand.ExecuteAsync(null);
        await Written.Run;

        var question = Assert.Single(_dialogs.Confirmations);
        Assert.Contains("Viết 2 bài bằng AI?", question);
        Assert.Contains("Mức trần: 2,5 USD", question);
        Assert.DoesNotContain("chưa viết thử", question);
        Assert.Equal(7, _ai.Calls.Count);
        Assert.Equal(CampaignState.Completed, _editor.State);
        Assert.Equal(2.5m, _repository.Settings.CapUsd);
        Assert.True(_editor.BackToDraftCommand.CanExecute(null));
    }

    [Fact]
    public async Task Writing_all_without_a_trial_reminds_and_declining_changes_nothing()
    {
        await OpenAsync(CampaignState.Ready, 3);
        _dialogs.ConfirmAnswer = false;

        await Written.WriteAllCommand.ExecuteAsync(null);

        Assert.Contains("chưa viết thử", Assert.Single(_dialogs.Confirmations));
        Assert.Contains("không đặt", _dialogs.Confirmations[0]);
        Assert.Empty(_ai.Calls);
        Assert.Equal(CampaignState.Ready, _editor.State);
    }

    [Fact]
    public async Task Pause_then_resume_writes_only_the_rest()
    {
        await OpenAsync(CampaignState.Ready, 4);
        Written.ParallelText = "1";
        _ai.Before = (call, _) =>
        {
            if (call == 2)
            {
                Written.PauseCommand.Execute(null);
            }

            return Task.CompletedTask;
        };

        await Written.WriteAllCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Equal((CampaignState.Paused, 2, "Đã tạm dừng."), (_editor.State, Written.DoneCount, Written.Notice));
        Assert.True(Written.IsResumeVisible);
        Assert.False(Written.IsFullRunVisible);

        await Written.ResumeCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Equal((CampaignState.Completed, 4, 4), (_editor.State, Written.DoneCount, _ai.Calls.Count));
    }

    [Fact]
    public async Task Bad_key_pauses_the_campaign_and_shows_why()
    {
        await OpenAsync(CampaignState.Ready, 3);
        _ai.Script("Viết Bài 1 #0", ScriptedAi.Error(AiFailure.Configuration));
        Written.ParallelText = "1";

        await Written.WriteAllCommand.ExecuteAsync(null);
        await Written.Run;

        Assert.Equal((CampaignState.Paused, "lỗi Configuration"), (_editor.State, Written.ErrorText));
        Assert.Equal(["lỗi Configuration"], _dialogs.Errors);
        Assert.Null(Written.Notice);
    }

    [Fact]
    public async Task Failed_articles_do_not_block_completion_and_can_be_written_again()
    {
        await OpenAsync(CampaignState.Ready, 3);
        _ai.Script("Viết Bài 2 #0", ScriptedAi.Error(AiFailure.Rejected));

        await Written.WriteAllCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Equal((CampaignState.Completed, "Đã chạy xong, còn 1 bài lỗi."), (_editor.State, Written.Notice));
        Written.Filter = WrittenFilter.Failed;
        Assert.Equal("lỗi Rejected", Assert.Single(Written.VisibleItems).WarningText);
        Assert.Equal("Viết lại 1 bài lỗi", Written.RetryText);

        await Written.RetryFailedCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Equal((CampaignState.Completed, 3), (_editor.State, Written.DoneCount));
        Assert.False(Written.RetryFailedCommand.CanExecute(null));
    }

    [Fact]
    public async Task Changed_prompt_is_marked_and_only_rewritten_after_a_yes()
    {
        await OpenAsync(CampaignState.Draft, 2);
        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;
        var topic = _editor.Topics[0];
        await _campaigns.SaveArticlesAsync(
            _editor.CampaignId!.Value, _editor.Version, [new ArticleInput("Bài 1 mới", new ArticlePlanDto(null, [], CampaignArticleIntent.Learn, null, 1000, null), topic.Id)], CancellationToken.None);
        await _editor.LoadAsync(_editor.CampaignId!.Value);
        await _editor.TabLoad;
        Assert.Equal([true, false], Written.Items.Select(i => i.IsPromptChanged));
        Assert.Contains("Prompt đã đổi", Written.Items[0].WarningText);
        await _editor.MarkReadyCommand.ExecuteAsync(null);
        await _editor.TabLoad;

        _dialogs.ConfirmAnswer = false;
        await Written.WriteAllCommand.ExecuteAsync(null);
        Assert.Contains("prompt đã đổi", Assert.Single(_dialogs.Confirmations));
        Assert.Equal(("Mọi bài đều đã có nội dung.", CampaignState.Ready), (Written.Notice, _editor.State));

        _dialogs.ConfirmAnswer = true;
        await Written.WriteAllCommand.ExecuteAsync(null);
        await Written.Run;
        Assert.Equal(3, _ai.Calls.Count);
        Assert.False(Written.Items[0].IsPromptChanged);
        Written.Selected = null;
        Written.Selected = Written.Items[0];
        Assert.Equal(["Bản 2 (đang dùng)", "Bản 1"], Written.Versions.Select(v => v.Name));
        Written.SelectedVersion = Written.Versions[1];
        Assert.Contains("Nội dung bài viết", Written.ReadingText);
    }

    [Fact]
    public async Task Run_goes_on_while_another_campaign_is_open_and_its_state_is_saved()
    {
        var gate = new TaskCompletionSource();
        _ai.Before = (_, _) => gate.Task;
        var first = await OpenAsync(CampaignState.Ready, 2);
        await Written.WriteAllCommand.ExecuteAsync(null);
        var second = _campaigns.Seed("Khác", CampaignState.Ready, "X");
        await _list.LoadCommand.ExecuteAsync(null);
        await _editor.LoadAsync(second.Id);
        _editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        await _editor.TabLoad;

        Assert.True(Written.IsRunning);
        Assert.False(Written.IsShownRunning);
        Assert.False(Written.WriteAllCommand.CanExecute(null));
        Assert.Equal(0, Written.DoneCount);

        gate.SetResult();
        await Written.Run;
        Assert.Equal((second.Id, CampaignState.Ready), (_editor.CampaignId!.Value, _editor.State));
        Assert.Equal(CampaignState.Completed, (await _campaigns.GetAsync(first, CancellationToken.None)).Value.State);
        Assert.True(Written.WriteAllCommand.CanExecute(null));
    }

    [Fact]
    public async Task Campaign_left_running_by_a_closed_app_is_paused_when_opened()
    {
        var id = _campaigns.Seed("Dở dang", CampaignState.Running, "A").Id;
        await _editor.LoadAsync(id);
        _editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        await _editor.TabLoad;

        Assert.Equal(CampaignState.Paused, _editor.State);
        Assert.Contains("App đã tắt", Written.Notice);
        Assert.True(Written.ResumeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Wrong_numbers_are_explained_and_nothing_starts()
    {
        await OpenAsync(CampaignState.Draft, 1);
        foreach (var (parallel, cap, expected) in new[] { ("0", "", "từ 1 đến 10"), ("11", "", "từ 1 đến 10"), ("3", "abc", "USD lớn hơn 0"), ("3", "0", "USD lớn hơn 0") })
        {
            (Written.ParallelText, Written.CapText) = (parallel, cap);
            await Written.TrialCommand.ExecuteAsync(null);
            Assert.Contains(expected, Written.ErrorText);
        }

        Assert.Empty(_ai.Calls);
    }

    [Fact]
    public async Task Cap_is_in_tokens_until_prices_are_entered()
    {
        _ai.Models[0] = Priced with { InputPrice = null, OutputPrice = null };
        await OpenAsync(CampaignState.Draft, 5);
        Assert.Equal("Trần chi phí (token)", Written.CapLabel);
        Assert.Contains("Nhập giá token", Written.EstimateText);
        Written.CapText = "10.000";
        foreach (var i in Enumerable.Range(1, 5))
        {
            _ai.Script($"Viết Bài {i} #0", () => ScriptedAi.Good with { OutputTokens = 3000 });
        }

        Written.ParallelText = "1";

        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;

        Assert.Equal(10_000, _repository.Settings.CapTokens);
        Assert.Contains("mức trần", Written.ErrorText);
        Assert.Equal(9_300, _repository.Spend.Tokens);
    }

    [Fact]
    public async Task Deleting_written_content_asks_first()
    {
        await OpenAsync(CampaignState.Draft, 3);
        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;
        var id = _editor.CampaignId!.Value;

        _dialogs.ConfirmAnswer = false;
        await _editor.RemoveTopicCommand.ExecuteAsync(_editor.Topics[0]);
        Assert.Contains("đã có 1 bài viết", Assert.Single(_dialogs.Confirmations));
        Assert.Equal(3, _editor.Topics.Count);

        _dialogs.ConfirmAnswer = true;
        await _editor.RemoveTopicCommand.ExecuteAsync(_editor.Topics[0]);
        Assert.Equal(2, await _writing.CountWrittenAsync(id, null, CancellationToken.None));

        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items.Single(i => i.Id == id);
        await _list.DeleteCommand.ExecuteAsync(null);
        Assert.Contains("cùng 2 bài đã viết", _dialogs.Confirmations[^1]);
        Assert.Equal(0, await _writing.CountWrittenAsync(id, null, CancellationToken.None));
    }

    [Fact]
    public async Task Closing_the_app_while_writing_asks_then_stops()
    {
        _ai.Before = (_, ct) => Task.Delay(Timeout.Infinite, ct);
        await OpenAsync(CampaignState.Ready, 2);
        await Written.WriteAllCommand.ExecuteAsync(null);
        var main = new MainViewModel(
            _list, CrawlerVm.Create(new FakeCrawler(), _campaigns, _dialogs), new KeywordsViewModel(new FakeKeywordService(), _dialogs), new WritingStylesViewModel(new FakeWritingStyleService(), _dialogs, EditorVm.NoReview()), EditorVm.Facts(), EditorVm.Templates(),
            new DatabaseStartup(new ScriptedMigrator(Result.Success()), new FakeSettingsService()), () => throw new InvalidOperationException());

        _dialogs.ConfirmAnswer = false;
        Assert.False(await main.PrepareToCloseAsync(_dialogs));
        Assert.True(Written.IsRunning);

        _dialogs.ConfirmAnswer = true;
        Assert.True(await main.PrepareToCloseAsync(_dialogs));
        Assert.Equal((false, CampaignState.Paused), (Written.IsRunning, _editor.State));
        Assert.All(Written.Items, i => Assert.Equal(ArticleStatus.Waiting, i.Status));
    }

    [Fact]
    public async Task Articles_are_copied_and_exported()
    {
        await OpenAsync(CampaignState.Draft, 2);
        await Written.TrialCommand.ExecuteAsync(null);
        await Written.Run;
        Written.Selected = Written.Items[0];

        Written.CopyMarkdownCommand.Execute(null);
        Assert.StartsWith("# Tiêu đề", _dialogs.CopiedText);
        Written.CopyHtmlCommand.Execute(null);
        Assert.Contains("Tiêu đề</h1>", _dialogs.CopiedText);

        var folder = Directory.CreateTempSubdirectory("cf-export").FullName;
        try
        {
            _dialogs.FolderToPick = folder;
            Assert.False(Written.ExportMarkdownCommand.CanExecute(null));
            Written.ExportOnlyApproved = false;
            await Written.ExportMarkdownCommand.ExecuteAsync(null);
            await Written.ExportHtmlCommand.ExecuteAsync(null);
            Assert.Equal(["001 Bài 1.html", "001 Bài 1.md", "002 Bài 2.html", "002 Bài 2.md"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
            Assert.Contains("<meta name=\"description\" content=\"m&#244; tả\">", await File.ReadAllTextAsync(Path.Combine(folder, "001 Bài 1.html"), TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task Typed_cap_survives_leaving_the_page_but_not_a_change_of_unit()
    {
        _ai.Models.Add(new("Rẻ", AiKind.DeepSeek, "k", "d", "", false));
        await OpenAsync(CampaignState.Draft, 1);
        Written.CapText = "5";

        Written.RefreshAiModels();
        Assert.Equal(("5", "AI"), (Written.CapText, Written.SelectedAiModel!.Name));

        Written.SelectedAiModel = Written.AiModels[1];
        Assert.Equal(("", "Trần chi phí (token)"), (Written.CapText, Written.CapLabel));
    }

    [Theory]
    [InlineData("0,5", "12.25", 0.5, 12.25)]
    [InlineData("", " ", null, null)]
    [InlineData("abc", "1", -1.0, 1.0)]
    public void Token_prices_accept_comma_or_point_and_bad_text_is_not_dropped(string input, string output, double? expectedInput, double? expectedOutput)
    {
        var item = new AiProviderItemViewModel(new("a", ContentFactory.Settings.Application.Contracts.AiProviderKind.OpenAI, "k", "m", "", true, true, 0.25m, 3)) { InputPrice = input, OutputPrice = output };

        Assert.Equal(((decimal?)expectedInput, (decimal?)expectedOutput), (item.ToDto().InputPrice, item.ToDto().OutputPrice));
    }

    private async Task<Guid> OpenAsync(CampaignState state, int articles)
    {
        var id = _campaigns.Seed("Đèn ngủ", state, [.. Enumerable.Range(1, articles).Select(i => $"Bài {i}")]).Id;
        await _editor.LoadAsync(id);
        _editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        await _editor.TabLoad;
        Assert.Null(Written.ErrorText);
        return id;
    }
}

using System.IO;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class CampaignEditorViewModelTests
{
    private readonly FakeCampaignService _service = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly CampaignEditorViewModel _editor;

    public CampaignEditorViewModelTests()
    {
        _editor = EditorVm.Create(_service, _dialogs);
    }

    [Fact]
    public void StartNew_gives_an_empty_editable_form_with_defaults()
    {
        _editor.StartNew();

        Assert.True(_editor.IsNew);
        Assert.True(_editor.IsEditable);
        Assert.Equal(string.Empty, _editor.Name);
        Assert.Equal("vi", _editor.Language);
        Assert.Equal(1, _editor.VariantsPerTopic);
        Assert.Empty(_editor.Topics);
        Assert.False(_editor.AddTopicsCommand.CanExecute(null));
    }

    [Fact]
    public async Task Article_tab_shows_one_task_at_a_time_and_returns_to_the_list()
    {
        await _editor.LoadAsync(_service.Seed("Đèn", CampaignState.Draft, "Bài một").Id);
        (bool List, bool Adding, bool Planning, bool Editing) Shown() => (_editor.IsArticleListShown, _editor.IsAdding, _editor.IsPlanning, _editor.IsEditingArticle);
        Assert.Equal((true, false, false, false), Shown());

        _editor.ToggleAddCommand.Execute(null);
        Assert.Equal((true, true, false, false), Shown());
        _editor.TopicsInput = "Bài hai";
        await _editor.AddTopicsCommand.ExecuteAsync(null);
        Assert.Equal((true, false, false, false), Shown());

        _editor.EditArticleCommand.Execute(_editor.Topics[0]);
        Assert.Equal((false, false, false, true), Shown());
        await _editor.SaveArticleCommand.ExecuteAsync(null);
        Assert.Equal((true, false, false, false), Shown());

        // Hết Nháp thì không còn chia bài được, nên phải thấy lại danh sách.
        _editor.ShowPlanCommand.Execute(null);
        Assert.Equal((false, false, true, false), Shown());
        await _editor.MarkReadyCommand.ExecuteAsync(null);
        Assert.Equal((true, false, false, false), Shown());
        Assert.False(_editor.ShowPlanCommand.CanExecute(null));
    }

    [Fact]
    public void Pending_topic_lines_counts_non_blank_lines()
    {
        _editor.StartNew();
        var changed = new List<string?>();
        _editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _editor.TopicsInput = "a\n\n b \r\nc";

        Assert.Equal(3, _editor.PendingTopicLines);
        Assert.Contains(nameof(CampaignEditorViewModel.PendingTopicLines), changed);
    }

    [Fact]
    public async Task ImportPath_reads_utf8_and_adds_topics()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var path = Path.Combine(Path.GetTempPath(), $"cf-drop-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "Đèn ngủ\nĐèn bàn", TestContext.Current.CancellationToken);

        try
        {
            await _editor.ImportFilesCommand.ExecuteAsync(new[] { path });
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Equal(["Đèn ngủ", "Đèn bàn"], _editor.Topics.Select(t => t.Text));
    }

    [Fact]
    public async Task ImportFiles_is_disabled_for_non_draft_campaign()
    {
        var dto = _service.Seed("A", CampaignState.Ready);

        await _editor.LoadAsync(dto.Id);

        Assert.False(_editor.ImportFilesCommand.CanExecute(new[] { "x.txt" }));
    }

    [Fact]
    public async Task Dropping_several_files_imports_every_txt_in_one_go_and_says_what_was_skipped()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var first = TempFile("Đèn ngủ\nĐèn bàn");
        var second = TempFile("Đèn tường");

        try
        {
            await _editor.ImportFilesCommand.ExecuteAsync(new[] { first, "anh.png", second });
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }

        Assert.Equal(["Đèn ngủ", "Đèn bàn", "Đèn tường"], _editor.Topics.Select(t => t.Text));
        Assert.Equal(1, _service.Calls.Count(c => c == "AddTopicsAsync"));
        Assert.Contains("bỏ qua 1 tệp không phải .txt", _editor.StatusMessage);
    }

    [Fact]
    public async Task Dropping_only_non_txt_files_explains_why_nothing_happened()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);

        await _editor.ImportFilesCommand.ExecuteAsync(new[] { "anh.png", "bang.xlsx" });

        Assert.Equal("Chỉ nhận tệp .txt (UTF-8), mỗi dòng một chủ đề.", Assert.Single(_dialogs.Errors));
        Assert.DoesNotContain("AddTopicsAsync", _service.Calls);
    }

    [Fact]
    public async Task A_locked_file_gives_a_clear_message()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var path = TempFile("x");

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await _editor.ImportFilesCommand.ExecuteAsync(new[] { path });
        }

        File.Delete(path);
        Assert.StartsWith("Không đọc được tệp \"" + Path.GetFileName(path) + "\"", Assert.Single(_dialogs.Errors));
        Assert.DoesNotContain("AddTopicsAsync", _service.Calls);
    }

    [Fact]
    public async Task Same_status_message_twice_is_announced_twice()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var shown = new List<string?>();
        _editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CampaignEditorViewModel.StatusMessage))
            {
                shown.Add(_editor.StatusMessage);
            }
        };

        _editor.TopicsInput = "x";
        await _editor.AddTopicsCommand.ExecuteAsync(null);
        _editor.TopicsInput = "x";
        await _editor.AddTopicsCommand.ExecuteAsync(null);

        Assert.Equal(2, shown.Count(m => m is not null));
    }

    private static string TempFile(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"cf-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public async Task Title_shows_new_campaign_until_saved()
    {
        _editor.StartNew();
        _editor.Name = "Đèn";
        Assert.Equal("Chiến dịch mới", _editor.Title);

        await _editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Đèn", _editor.Title);
    }

    [Fact]
    public async Task Save_new_creates_campaign_and_raises_saved()
    {
        Guid? saved = null;
        _editor.Saved += (_, id) => saved = id;
        _editor.StartNew();
        _editor.Name = "Chiến dịch A";

        await _editor.SaveCommand.ExecuteAsync(null);

        Assert.Contains("CreateAsync", _service.Calls);
        Assert.False(_editor.IsNew);
        Assert.Equal(_editor.CampaignId, saved);
        Assert.Equal(CampaignState.Draft, _editor.State);
    }

    [Fact]
    public async Task Save_existing_updates_details()
    {
        var dto = _service.Seed("Cũ");
        await _editor.LoadAsync(dto.Id);
        _editor.Name = "Mới";

        await _editor.SaveCommand.ExecuteAsync(null);

        Assert.Contains("UpdateDetailsAsync", _service.Calls);
        Assert.Equal(1, _editor.Version);
    }

    [Fact]
    public async Task Save_failure_shows_error_and_does_not_raise_saved()
    {
        var raised = false;
        _editor.Saved += (_, _) => raised = true;
        _editor.StartNew();
        _service.NextError = new Error("Campaign.NameRequired", "Tên chiến dịch là bắt buộc.");

        await _editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["Tên chiến dịch là bắt buộc."], _dialogs.Errors);
        Assert.False(raised);
        Assert.True(_editor.IsNew);
    }

    [Fact]
    public async Task Non_draft_campaign_is_read_only_but_can_go_back_to_draft()
    {
        var dto = _service.Seed("Sẵn sàng", CampaignState.Ready, "a");

        await _editor.LoadAsync(dto.Id);

        Assert.False(_editor.IsEditable);
        Assert.False(_editor.SaveCommand.CanExecute(null));
        Assert.False(_editor.MarkReadyCommand.CanExecute(null));
        Assert.True(_editor.BackToDraftCommand.CanExecute(null));
        Assert.True(_editor.CancelCampaignCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddTopics_reports_counts_clears_input_and_shows_topics()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        _editor.TopicsInput = "x\ny";

        await _editor.AddTopicsCommand.ExecuteAsync(null);

        Assert.Equal("Đã thêm 2, bỏ 2 trùng, 1 dòng trống.", _editor.StatusMessage);
        Assert.Equal(string.Empty, _editor.TopicsInput);
        Assert.Equal(["x", "y"], _editor.Topics.Select(t => t.Text));
        Assert.Equal([1, 2], _editor.Topics.Select(t => t.Number));
    }

    [Fact]
    public async Task ImportFile_cancelled_does_nothing()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        _dialogs.FileToPick = null;

        await _editor.ImportFileCommand.ExecuteAsync(null);

        Assert.DoesNotContain("AddTopicsAsync", _service.Calls);
    }

    [Fact]
    public async Task ImportFile_reads_utf8_text_and_adds_topics()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var path = Path.Combine(Path.GetTempPath(), $"cf-topics-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "Đèn ngủ\nĐèn bàn", TestContext.Current.CancellationToken);
        _dialogs.FileToPick = path;

        try
        {
            await _editor.ImportFileCommand.ExecuteAsync(null);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Equal(["Đèn ngủ", "Đèn bàn"], _editor.Topics.Select(t => t.Text));
    }

    [Fact]
    public async Task ImportFile_that_is_not_utf8_is_rejected_with_a_clear_message()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var path = Path.Combine(Path.GetTempPath(), $"cf-ansi-{Guid.NewGuid():N}.txt");
        await File.WriteAllBytesAsync(path, [0xD0, 0xE8, 0x6E, 0x20, 0x6E, 0x67, 0xF7], TestContext.Current.CancellationToken); // "Đèn ngủ" in Windows-1258
        _dialogs.FileToPick = path;

        try
        {
            await _editor.ImportFileCommand.ExecuteAsync(null);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.DoesNotContain("AddTopicsAsync", _service.Calls);
        Assert.Contains("UTF-8", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task ImportFile_with_utf8_bom_passes_text_without_bom()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        var path = Path.Combine(Path.GetTempPath(), $"cf-bom-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "Đèn ngủ\r\nĐèn bàn", new System.Text.UTF8Encoding(true), TestContext.Current.CancellationToken);
        _dialogs.FileToPick = path;

        try
        {
            await _editor.ImportFileCommand.ExecuteAsync(null);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Equal("Đèn ngủ\r\nĐèn bàn", _service.LastTopicsText);
    }

    [Fact]
    public async Task AddTopics_saves_unsaved_details_first()
    {
        var dto = _service.Seed("Cũ");
        await _editor.LoadAsync(dto.Id);
        _editor.Name = "Tên mới chưa lưu";
        _editor.TopicsInput = "a";

        await _editor.AddTopicsCommand.ExecuteAsync(null);

        Assert.Equal(["GetAsync", "UpdateDetailsAsync", "AddTopicsAsync"], _service.Calls);
        Assert.Equal("Tên mới chưa lưu", _editor.Name);
        Assert.Equal("Tên mới chưa lưu", (await _service.GetAsync(dto.Id, TestContext.Current.CancellationToken)).Value.Name);
    }

    [Fact]
    public async Task MarkReady_saves_unsaved_details_first()
    {
        var dto = _service.Seed("Cũ", CampaignState.Draft, "a");
        await _editor.LoadAsync(dto.Id);
        _editor.VariantsPerTopic = 4;

        await _editor.MarkReadyCommand.ExecuteAsync(null);

        Assert.Equal(CampaignState.Ready, _editor.State);
        Assert.Equal(4, _editor.VariantsPerTopic);
        Assert.Contains("UpdateDetailsAsync", _service.Calls);
    }

    [Fact]
    public async Task Failed_save_of_unsaved_details_stops_the_action()
    {
        var dto = _service.Seed("Cũ");
        await _editor.LoadAsync(dto.Id);
        _editor.Name = "";
        _editor.TopicsInput = "a";
        _service.NextError = new Error("Campaign.NameRequired", "Tên chiến dịch là bắt buộc.");

        await _editor.AddTopicsCommand.ExecuteAsync(null);

        Assert.DoesNotContain("AddTopicsAsync", _service.Calls);
        Assert.Equal("a", _editor.TopicsInput);
    }

    [Fact]
    public async Task Topic_changes_without_detail_edits_do_not_resave_details()
    {
        var dto = _service.Seed("A");
        await _editor.LoadAsync(dto.Id);
        _editor.TopicsInput = "a";

        await _editor.AddTopicsCommand.ExecuteAsync(null);

        Assert.DoesNotContain("UpdateDetailsAsync", _service.Calls);
    }

    [Fact]
    public async Task Conflict_reloads_latest_data_so_the_next_action_works()
    {
        var dto = _service.Seed("A", CampaignState.Draft, "x");
        await _editor.LoadAsync(dto.Id);
        _service.SimulateExternalChange(dto.Id, "Sửa ở cửa sổ khác");

        await _editor.MarkReadyCommand.ExecuteAsync(null);

        Assert.Contains("tải lại", Assert.Single(_dialogs.Errors));
        Assert.Equal("Sửa ở cửa sổ khác", _editor.Name);
        Assert.Equal(CampaignState.Draft, _editor.State);

        await _editor.MarkReadyCommand.ExecuteAsync(null);
        Assert.Equal(CampaignState.Ready, _editor.State);
    }

    [Fact]
    public async Task RemoveTopic_and_ClearTopics_update_list()
    {
        var dto = _service.Seed("A", CampaignState.Draft, "a", "b");
        await _editor.LoadAsync(dto.Id);

        await _editor.RemoveTopicCommand.ExecuteAsync(_editor.Topics[0]);
        Assert.Equal(["b"], _editor.Topics.Select(t => t.Text));

        await _editor.ClearTopicsCommand.ExecuteAsync(null);
        Assert.Empty(_editor.Topics);
        Assert.Single(_dialogs.Confirmations);
    }

    [Fact]
    public async Task ClearTopics_declined_does_nothing()
    {
        var dto = _service.Seed("A", CampaignState.Draft, "a");
        await _editor.LoadAsync(dto.Id);
        _dialogs.ConfirmAnswer = false;

        await _editor.ClearTopicsCommand.ExecuteAsync(null);

        Assert.DoesNotContain("ClearTopicsAsync", _service.Calls);
    }

    [Fact]
    public async Task State_buttons_change_state_and_cancel_asks_first()
    {
        var dto = _service.Seed("A", CampaignState.Draft, "a");
        await _editor.LoadAsync(dto.Id);

        await _editor.MarkReadyCommand.ExecuteAsync(null);
        Assert.Equal(CampaignState.Ready, _editor.State);

        _dialogs.ConfirmAnswer = false;
        await _editor.CancelCampaignCommand.ExecuteAsync(null);
        Assert.Equal(CampaignState.Ready, _editor.State);

        _dialogs.ConfirmAnswer = true;
        await _editor.CancelCampaignCommand.ExecuteAsync(null);
        Assert.Equal(CampaignState.Cancelled, _editor.State);
        Assert.False(_editor.CancelCampaignCommand.CanExecute(null));
    }
}

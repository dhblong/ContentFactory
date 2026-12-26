using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class KeywordGroupingViewModelTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", true);
    private readonly FakeKeywordService _service = new();
    private readonly FakeDialogService _dialogs = new();

    /// <summary>Kho: đèn ngủ gỗ 500, đèn thả 300, bàn trà 200, asdf 100 (chưa nhóm) và ghế 50 (nhóm "Bàn ghế").</summary>
    private async Task<KeywordsViewModel> PageAsync()
    {
        _service.AiModels.Add(Gemini);
        var furniture = _service.AddGroup("Bàn ghế");
        _service.Add("đèn ngủ gỗ", 500);
        _service.Add("đèn thả", 300);
        _service.Add("bàn trà", 200);
        _service.Add("asdf", 100);
        _service.Add("ghế", 50, furniture.Id);
        var page = new KeywordsViewModel(_service, _dialogs);
        await page.LoadCommand.ExecuteAsync(null);
        page.ToggleGroupingCommand.Execute(null);
        return page;
    }

    private async Task<KeywordsViewModel> EditingAsync()
    {
        var page = await PageAsync();
        _service.ProposalLots.Add(new GroupProposalLot(1, 1, ["Đèn ngủ", "Đèn thả"], null));
        await page.Grouping.ProposeCommand.ExecuteAsync(null);
        Assert.Equal(GroupingStep.Edit, page.Grouping.Step);
        return page;
    }

    private async Task<KeywordsViewModel> ReviewingAsync()
    {
        var page = await EditingAsync();
        // Thứ tự nhóm gửi đi: Bàn ghế, Đèn ngủ, Đèn thả.
        _service.AssignLots.Add(new GroupAssignLot(1, 1, 0, [1, 2, 0, null], null));
        await page.Grouping.AssignCommand.ExecuteAsync(null);
        Assert.Equal(GroupingStep.Review, page.Grouping.Step);
        return page;
    }

    [Fact]
    public async Task Scope_skips_grouped_words_unless_asked()
    {
        var page = await PageAsync();
        Assert.Equal("Sẽ gom 4 từ đang hiện, khoảng 2 lần gọi AI (bỏ qua 1 từ đã có nhóm).", page.Grouping.ScopeText);

        page.Grouping.SkipGrouped = false;
        Assert.Equal("Sẽ gom 5 từ đang hiện, khoảng 2 lần gọi AI.", page.Grouping.ScopeText);

        page.SearchText = "đèn";
        Assert.Equal("Sẽ gom 2 từ đang hiện, khoảng 2 lần gọi AI.", page.Grouping.ScopeText);
        page.SearchText = "không có";
        Assert.False(page.Grouping.ProposeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Proposed_groups_join_the_existing_ones_for_editing()
    {
        var page = await EditingAsync();

        var call = Assert.Single(_service.ProposeCalls);
        Assert.Equal(["đèn ngủ gỗ", "đèn thả", "bàn trà", "asdf"], call.Keywords);
        Assert.Equal(["Bàn ghế"], call.Groups);
        Assert.Equal([("Bàn ghế", true), ("Đèn ngủ", false), ("Đèn thả", false)], page.Grouping.Drafts.Select(d => (d.Name, d.IsExisting)));
        Assert.Empty(_service.Assigned);
    }

    [Fact]
    public async Task Edited_groups_are_what_the_ai_assigns_to()
    {
        var page = await EditingAsync();
        var grouping = page.Grouping;
        grouping.Drafts[1].Name = " Đèn  phòng ngủ ";
        grouping.RemoveDraftCommand.Execute(grouping.Drafts[2]);
        grouping.NewDraftName = "bàn GHẾ";
        grouping.AddDraftCommand.Execute(null);
        grouping.NewDraftName = "Đèn cây";
        grouping.AddDraftCommand.Execute(null);
        grouping.Drafts.Add(new GroupDraftViewModel("BÀN ghế", false));
        grouping.Drafts.Add(new GroupDraftViewModel("  ", false));

        await grouping.AssignCommand.ExecuteAsync(null);

        Assert.Equal(["Bàn ghế", "Đèn phòng ngủ", "Đèn cây"], Assert.Single(_service.GroupAssignCalls).Groups);
        Assert.Equal("AI chưa xếp được từ nào vào các nhóm này. Hãy sửa nhóm hoặc chọn AI khác.", grouping.ErrorText);
        Assert.Equal(GroupingStep.Edit, grouping.Step);
    }

    [Fact]
    public async Task A_finished_run_is_already_saved_and_lists_groups_by_volume()
    {
        var page = await ReviewingAsync();
        var grouping = page.Grouping;

        Assert.Equal(["Bàn ghế", "Đèn ngủ", "Đèn thả"], _service.Assigned.Select(a => a.Group).Order(StringComparer.Ordinal));
        Assert.Equal(
            [("Đèn ngủ", "1 từ · 500 lượt/tháng", "đèn ngủ gỗ"), ("Đèn thả", "1 từ · 300 lượt/tháng", "đèn thả"), ("Bàn ghế", "1 từ · 200 lượt/tháng · nhóm đã có", "bàn trà")],
            grouping.Results.Select(r => (r.Name, r.SummaryText, r.WordsText)));
        Assert.Equal("1 từ chưa xếp được, vẫn chưa có nhóm.", grouping.UnassignedText);
        Assert.Equal("Đã xếp và lưu 3 từ khóa vào 3 nhóm.", page.Notice);
        Assert.Contains(page.GroupFilters, g => g.Title == "Đèn ngủ");
        Assert.False(grouping.HasUnsaved);
        Assert.False(grouping.SaveCommand.CanExecute(null));

        grouping.FinishCommand.Execute(null);
        Assert.False(grouping.IsOpen);
        Assert.Equal(GroupingStep.Start, grouping.Step);
        Assert.Equal("Sẽ gom 1 từ đang hiện, khoảng 2 lần gọi AI (bỏ qua 4 từ đã có nhóm).", grouping.ScopeText);
    }

    [Fact]
    public async Task Each_lot_is_saved_before_the_next_one_is_sent()
    {
        var page = await EditingAsync();
        var grouping = page.Grouping;
        _service.GroupGate = new TaskCompletionSource();
        _service.AssignLots.Add(new GroupAssignLot(1, 2, 0, [1, 2], null));
        _service.AssignLots.Add(new GroupAssignLot(2, 2, 2, [0, null], null));

        var assigning = grouping.AssignCommand.ExecuteAsync(null);

        Assert.Equal(["Đèn ngủ", "Đèn thả"], _service.Assigned.Select(a => a.Group));
        Assert.Equal("Đang xếp từ vào nhóm… lô 2/2 · đã lưu 2 từ", grouping.ProgressText);
        _service.GroupGate.SetResult();
        await assigning;
        Assert.Equal(["Đèn ngủ", "Đèn thả", "Bàn ghế"], _service.Assigned.Select(a => a.Group));
    }

    [Fact]
    public async Task Words_deleted_while_running_are_not_saved()
    {
        var page = await EditingAsync();
        _service.GroupGate = new TaskCompletionSource();
        _service.AssignLots.Add(new GroupAssignLot(1, 2, 0, [1, null], null));
        _service.AssignLots.Add(new GroupAssignLot(2, 2, 2, [0, 0], null));
        var assigning = page.Grouping.AssignCommand.ExecuteAsync(null);
        page.SetSelectedRows([page.Rows.Single(r => r.Text == "asdf")]);
        await page.DeleteCommand.ExecuteAsync(null);
        var tea = page.Rows.Single(r => r.Text == "bàn trà").Id;

        _service.GroupGate.SetResult();
        await assigning;

        Assert.Equal([tea], _service.Assigned[^1].Ids);
    }

    [Fact]
    public async Task A_failed_save_stops_the_run_and_can_be_retried_without_asking_the_ai_again()
    {
        var page = await EditingAsync();
        var grouping = page.Grouping;
        _service.AssignLots.Add(new GroupAssignLot(1, 2, 0, [1, 2], null));
        _service.AssignLots.Add(new GroupAssignLot(2, 2, 2, [0, 0], null));
        _service.AssignError = new InvalidOperationException("mất kết nối");

        await grouping.AssignCommand.ExecuteAsync(null);

        Assert.Equal("Không lưu được lô 1/2 nên đã dừng: mất kết nối. Bấm Lưu lại khi kho hoạt động trở lại.", grouping.ErrorText);
        Assert.Equal(grouping.ErrorText, _dialogs.Errors[^1]);
        Assert.Equal(GroupingStep.Review, grouping.Step);
        Assert.Equal("Lưu lại 2 từ", grouping.SaveText);
        Assert.Equal("2 từ chưa xếp được, vẫn chưa có nhóm.", grouping.UnassignedText);

        _service.AssignError = null;
        await grouping.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["Đèn ngủ", "Đèn thả"], _service.Assigned.Select(a => a.Group));
        Assert.Single(_service.GroupAssignCalls);
        Assert.False(grouping.HasUnsaved);
        Assert.Null(grouping.ErrorText);
        Assert.Equal(2, grouping.Results.Count);
    }

    [Fact]
    public async Task Cancelling_keeps_saved_lots_and_going_on_sends_only_the_rest()
    {
        var page = await PageAsync();
        var grouping = page.Grouping;
        _service.GroupGate = new TaskCompletionSource();
        _service.ProposalLots.Add(new GroupProposalLot(1, 2, ["Đèn"], null));
        _service.ProposalLots.Add(new GroupProposalLot(2, 2, ["Khác"], null));

        var proposing = grouping.ProposeCommand.ExecuteAsync(null);
        Assert.Equal("Đang đề xuất nhóm… lô 2/2", grouping.ProgressText);
        Assert.False(grouping.AddDraftCommand.CanExecute(null));
        grouping.CancelCommand.Execute(null);
        await proposing;
        Assert.Equal(GroupingStep.Edit, grouping.Step);
        Assert.Equal(["Bàn ghế", "Đèn"], grouping.Drafts.Select(d => d.Name));

        _service.AssignLots.Add(new GroupAssignLot(1, 2, 0, [1, 1], null));
        _service.AssignLots.Add(new GroupAssignLot(2, 2, 2, [0, 0], null));
        var assigning = grouping.AssignCommand.ExecuteAsync(null);
        grouping.CancelCommand.Execute(null);
        await assigning;

        Assert.Equal(GroupingStep.Review, grouping.Step);
        Assert.Equal("Đèn", Assert.Single(_service.Assigned).Group);
        Assert.Equal("đèn ngủ gỗ, đèn thả", Assert.Single(grouping.Results).WordsText);
        Assert.Equal("2 từ chưa xếp được, vẫn chưa có nhóm.", grouping.UnassignedText);

        grouping.BackCommand.Execute(null);
        Assert.Equal(GroupingStep.Edit, grouping.Step);
        Assert.True(grouping.Drafts.Single(d => d.Name == "Đèn").IsExisting);
        _service.AssignLots.Clear();
        _service.AssignLots.Add(new GroupAssignLot(1, 1, 0, [0, 1], null));
        await grouping.AssignCommand.ExecuteAsync(null);

        Assert.Equal(["bàn trà", "asdf"], _service.GroupAssignCalls[^1].Keywords);
        Assert.Equal(["đèn ngủ gỗ, đèn thả, asdf", "bàn trà"], grouping.Results.Select(r => r.WordsText));
        Assert.Equal("Mọi từ đều đã có nhóm.", grouping.UnassignedText);
        grouping.BackCommand.Execute(null);
        Assert.Equal(GroupingStep.Start, grouping.Step);
    }

    [Fact]
    public async Task An_error_shows_at_once_and_no_proposal_stays_on_the_first_step()
    {
        var page = await PageAsync();
        _service.ProposalLots.Add(new GroupProposalLot(1, 1, [], "Gemini lỗi: 401"));

        await page.Grouping.ProposeCommand.ExecuteAsync(null);

        Assert.Equal("Lô 1/1 bị lỗi: Gemini lỗi: 401", page.Grouping.ErrorText);
        Assert.Equal([page.Grouping.ErrorText!], _dialogs.Errors);
        Assert.Equal(GroupingStep.Start, page.Grouping.Step);
    }

    [Fact]
    public async Task Filter_and_grouping_panels_do_not_open_together()
    {
        var page = await PageAsync();
        page.ToggleFilterCommand.Execute(null);
        Assert.Equal((true, false), (page.IsFilterOpen, page.Grouping.IsOpen));
        page.ToggleGroupingCommand.Execute(null);
        Assert.Equal((false, true), (page.IsFilterOpen, page.Grouping.IsOpen));
    }

    [Fact]
    public async Task Without_ai_grouping_cannot_start()
    {
        var page = await PageAsync();
        Assert.True(page.Grouping.ProposeCommand.CanExecute(null));
        _service.AiModels.Clear();
        page.RefreshAiModels();
        Assert.False(page.Grouping.ProposeCommand.CanExecute(null));
    }
}

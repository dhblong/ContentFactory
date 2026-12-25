using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class KeywordGroupingViewModelTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", true);
    private readonly FakeKeywordService _service = new();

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
        var page = new KeywordsViewModel(_service, new FakeDialogService());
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
    public async Task Review_lists_groups_by_volume_and_saves_only_ticked_ones()
    {
        var page = await ReviewingAsync();
        var grouping = page.Grouping;
        Assert.Equal(
            [("Đèn ngủ", "1 từ · 500 lượt/tháng", "đèn ngủ gỗ"), ("Đèn thả", "1 từ · 300 lượt/tháng", "đèn thả"), ("Bàn ghế", "1 từ · 200 lượt/tháng · nhóm đã có", "bàn trà")],
            grouping.Results.Select(r => (r.Name, r.SummaryText, r.WordsText)));
        Assert.Equal("1 từ chưa xếp được, sẽ để nguyên chưa có nhóm.", grouping.UnassignedText);
        Assert.Equal("Lưu 3 nhóm · 3 từ", grouping.SaveText);
        Assert.Empty(_service.Assigned);

        grouping.Results[1].IsChecked = false;
        Assert.Equal("Lưu 2 nhóm · 2 từ", grouping.SaveText);
        await grouping.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["Đèn ngủ", "Bàn ghế"], _service.Assigned.Select(a => a.Group));
        Assert.Equal("Đã xếp 2 từ khóa vào 2 nhóm.", page.Notice);
        Assert.False(grouping.IsOpen);
        Assert.Equal(GroupingStep.Start, grouping.Step);
        Assert.Contains(page.GroupFilters, g => g.Title == "Đèn ngủ");
        Assert.Equal("Sẽ gom 2 từ đang hiện, khoảng 2 lần gọi AI (bỏ qua 3 từ đã có nhóm).", grouping.ScopeText);
    }

    [Fact]
    public async Task Words_deleted_while_reviewing_are_not_saved()
    {
        var page = await ReviewingAsync();
        page.SetSelectedRows([page.Rows.Single(r => r.Text == "đèn thả")]);
        await page.DeleteCommand.ExecuteAsync(null);

        await page.Grouping.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["Đèn ngủ", "Bàn ghế"], _service.Assigned.Select(a => a.Group));
    }

    [Fact]
    public async Task A_failed_save_keeps_the_rest_for_another_try()
    {
        var page = await ReviewingAsync();
        _service.AssignError = new InvalidOperationException("mất kết nối");

        await page.Grouping.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Mới lưu được 0/3 nhóm: mất kết nối. Bấm Lưu để lưu tiếp phần còn lại.", page.Grouping.ErrorText);
        Assert.Equal(3, page.Grouping.Results.Count);
        _service.AssignError = null;
        await page.Grouping.SaveCommand.ExecuteAsync(null);
        Assert.Equal(3, _service.Assigned.Count);
        Assert.False(page.Grouping.IsOpen);
    }

    [Fact]
    public async Task Cancelling_keeps_finished_lots_in_both_steps()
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
        Assert.Equal("Đang xếp từ vào nhóm… lô 2/2", grouping.ProgressText);
        grouping.CancelCommand.Execute(null);
        await assigning;

        Assert.Equal(GroupingStep.Review, grouping.Step);
        Assert.Equal("đèn ngủ gỗ, đèn thả", Assert.Single(grouping.Results).WordsText);
        Assert.Equal("2 từ chưa xếp được, sẽ để nguyên chưa có nhóm.", grouping.UnassignedText);
        grouping.BackCommand.Execute(null);
        Assert.Equal(GroupingStep.Edit, grouping.Step);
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

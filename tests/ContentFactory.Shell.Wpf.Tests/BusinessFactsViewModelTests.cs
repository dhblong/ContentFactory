using ContentFactory.BuildingBlocks.Results;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class BusinessFactsViewModelTests
{
    private readonly FakeBusinessFactService _facts = new();
    private readonly FakeWritingStyleService _styles = new();
    private readonly FakeCampaignService _campaigns = new();
    private readonly FakeDialogService _dialogs = new();

    private static FactInput Fact(string name, string usedFor = "", string content = "nội dung", DateOnly? review = null) =>
        new(FactKind.Product, name, content, usedFor, null, review);

    private static ExtractedFact Extracted(string name, params string[] unknown) => new(FactKind.Product, name, $"{name} mới", "đèn", "câu gốc", unknown);

    private async Task<BusinessFactsViewModel> LoadAsync()
    {
        var vm = new BusinessFactsViewModel(_facts, _styles, _campaigns, _dialogs);
        await vm.LoadCommand.ExecuteAsync(null);
        return vm;
    }

    [Fact]
    public async Task Facts_can_be_added_edited_paused_and_deleted()
    {
        _facts.Seed("F20", Fact("Giá cũ", review: new DateOnly(2026, 12, 24)));
        var profile = (await LoadAsync()).Selected!;
        Assert.Equal("1 mục đã quá ngày kiểm tra lại nên không được đưa vào bài.", profile.ExpiredWarning);

        profile.NewFactCommand.Execute(null);
        (profile.Editor!.Name, profile.Editor.Content) = ("Bảo hành", "12 tháng");
        profile.Editor.ReviewBefore = new DateTime(2027, 3, 31);
        await profile.SaveFactCommand.ExecuteAsync(null);
        Assert.Equal((2, false, new DateOnly(2027, 3, 31)), (profile.FactCount, profile.IsEditing, profile.Facts[1].Fact.Data.ReviewBefore));

        profile.EditFactCommand.Execute(profile.Facts[0]);
        profile.Editor!.ReviewBefore = null;
        _facts.NextError = new Error("x", "Không lưu được.");
        await profile.SaveFactCommand.ExecuteAsync(null);
        Assert.Equal(("Không lưu được.", true), (_dialogs.Errors[^1], profile.IsEditing));
        await profile.SaveFactCommand.ExecuteAsync(null);
        Assert.Equal(("Giá cũ", null), (profile.Facts[0].Name, profile.ExpiredWarning));

        profile.Facts[0].IsActive = false;
        await profile.Facts[0].Saving;
        Assert.False(_facts.Facts[profile.Id][0].Data.Active);
        _facts.NextError = new Error("x", "Lỗi.");
        profile.Facts[0].IsActive = true;
        await profile.Facts[0].Saving;
        Assert.False(profile.Facts[0].IsActive);

        await profile.DeleteFactCommand.ExecuteAsync(profile.Facts[0]);
        Assert.Equal(1, profile.FactCount);
    }

    [Fact]
    public async Task Extracted_facts_wait_for_review_and_never_overwrite_by_themselves()
    {
        var seeded = _facts.Seed("F20", Fact("Đèn bàn", content: "bản cũ"));
        var profile = (await LoadAsync()).Selected!;
        profile.DocumentUrl = "f20.vn/bai";
        await profile.ReadUrlCommand.ExecuteAsync(null);
        Assert.Equal("Bài lấy về\nNội dung lấy về", profile.Document);
        _facts.Lots.Enqueue(new ExtractionLot(1, 2, [Extracted("Đèn ngủ"), Extracted("đèn bàn"), Extracted("Kệ", "24")], 2, null));
        _facts.Lots.Enqueue(new ExtractionLot(2, 2, [], 0, "hết hạn mức"));

        await profile.ExtractCommand.ExecuteAsync(null);

        Assert.Equal([true, false, false], profile.Drafts.Select(d => d.IsChecked));
        Assert.Contains("không có số 24", profile.Drafts[2].Warning, StringComparison.Ordinal);
        Assert.Equal("bản cũ", profile.Drafts[1].Existing!.Data.Content);
        Assert.Equal("https://f20.vn/bai", profile.Drafts[0].Link);
        Assert.Equal("Phần 2/2 bị lỗi: hết hạn mức Tách được 3 mục. Hãy xem lại rồi lưu. Đã bỏ 2 mục AI đưa ra mà không có căn cứ trong tài liệu.", profile.Notice);
        Assert.Equal(["Phần 2/2 bị lỗi: hết hạn mức"], _dialogs.Errors);
        Assert.Single(_facts.Facts[seeded.Id]);

        profile.Drafts[1].IsChecked = true;
        await profile.SaveDraftsCommand.ExecuteAsync(null);
        Assert.Equal(["đèn bàn", "Đèn ngủ"], _facts.Facts[seeded.Id].Select(f => f.Data.Name));
        Assert.Equal("Đã lưu 2 mục, còn 1 mục chưa lưu.", profile.Notice);

        _dialogs.ConfirmAnswer = false;
        profile.DiscardDraftsCommand.Execute(null);
        Assert.True(profile.HasDrafts);
    }

    [Fact]
    public async Task Cancelling_keeps_the_parts_already_done()
    {
        _facts.Seed("F20");
        var profile = (await LoadAsync()).Selected!;
        profile.Document = "tài liệu";
        _facts.Gate = new TaskCompletionSource();
        _facts.Lots.Enqueue(new ExtractionLot(1, 2, [Extracted("Đèn")], 0, null));
        _facts.Lots.Enqueue(new ExtractionLot(2, 2, [Extracted("Kệ")], 0, null));

        var running = profile.ExtractCommand.ExecuteAsync(null);
        Assert.Equal("AI đang tách tài liệu… phần 2/2", profile.ProgressText);
        profile.CancelWorkCommand.Execute(null);
        await running;

        Assert.Equal("Đèn", Assert.Single(profile.Drafts).Name);
        Assert.False(profile.IsWorking);
    }

    [Fact]
    public async Task Deleting_a_profile_says_how_many_campaigns_use_it()
    {
        var profile = _facts.Seed("F20");
        await _campaigns.CreateAsync(new CampaignDetailsInput("A", null, CampaignContentType.Seo, "vi", null, 1, null, profile.Id), CancellationToken.None);
        var vm = await LoadAsync();

        await vm.DeleteProfileCommand.ExecuteAsync(null);

        Assert.Contains("1 chiến dịch đang dùng", Assert.Single(_dialogs.Confirmations), StringComparison.Ordinal);
        Assert.Empty(vm.Profiles);
    }
}

public sealed class CampaignFactsTests
{
    private static readonly StyleGuide Guide = StyleGuide.Empty with { Address = "xưng em", Headings = "ngắn\ncó số", Closing = "mời ghé" };

    private readonly FakeBusinessFactService _facts = new();
    private readonly FakeWritingStyleService _styles = new();
    private readonly FakeCampaignService _campaigns = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakePromptBuilder _prompts = new();
    private readonly FakeArticlePlanner _planner = new();
    private readonly CampaignEditorViewModel _editor;

    public CampaignFactsTests() => _editor = EditorVm.Create(_campaigns, _dialogs, planner: _planner, prompts: _prompts, styles: _styles, facts: _facts);

    private static FactInput Fact(string name, string usedFor, DateOnly? review = null) => new(FactKind.Product, name, "450.000đ", usedFor, null, review);

    private async Task OpenPromptsAsync(BusinessProfileDto profile, params string[] topics)
    {
        var campaign = (await _campaigns.CreateAsync(new CampaignDetailsInput("A", null, CampaignContentType.Seo, "vi", null, 1, null, profile.Id), CancellationToken.None)).Value;
        await _campaigns.AddTopicsAsync(campaign.Id, 0, string.Join('\n', topics), CancellationToken.None);
        _editor.SetBusinessProfiles([new(profile.Id, profile.Name)]);
        await _editor.LoadAsync(campaign.Id);
        _editor.SelectedTab = CampaignEditorViewModel.PromptsTab;
        await _editor.TabLoad;
    }

    [Fact]
    public async Task Each_article_gets_its_own_facts_and_editing_one_changes_only_that_prompt()
    {
        var profile = _facts.Seed("F20", Fact("Đèn ngủ gỗ", "đèn ngủ"), Fact("Kệ sách", "kệ"), Fact("Đèn cũ", "đèn ngủ", new DateOnly(2026, 1, 1)));

        await OpenPromptsAsync(profile, "Chọn đèn ngủ", "Chọn kệ");

        var before = _prompts.Articles.Select(a => a.Facts).ToList();
        Assert.Equal(["- Sản phẩm · Đèn ngủ gỗ: 450.000đ", "- Sản phẩm · Kệ sách: 450.000đ"], before);
        Assert.Contains("Đèn cũ", _editor.Prompts.Warning, StringComparison.Ordinal);
        Assert.Contains("Đèn cũ", _editor.Prompts.Facts.Skipped, StringComparison.Ordinal);

        var changed = _facts.Facts[profile.Id][0];
        await _facts.UpdateFactAsync(changed.Id, changed.Data with { Content = "500.000đ" }, CancellationToken.None);
        _editor.RefreshOpenTab();
        await _editor.TabLoad;
        Assert.NotEqual(before[0], _prompts.Articles[0].Facts);
        Assert.Equal(before[1], _prompts.Articles[1].Facts);
    }

    [Fact]
    public async Task Facts_are_pinned_and_removed_for_the_open_article_only()
    {
        await OpenPromptsAsync(_facts.Seed("F20", Fact("Đèn ngủ gỗ", "đèn ngủ"), Fact("Kệ sách", "kệ")), "Chọn đèn ngủ", "Mua đèn ngủ");
        var panel = _editor.Prompts.Facts;

        panel.SelectedPin = Assert.Single(panel.PinOptions);
        await panel.PinCommand.ExecuteAsync(null);
        await _editor.TabLoad;
        Assert.Equal([("Kệ sách (Sản phẩm)", "đã ghim"), ("Đèn ngủ gỗ (Sản phẩm)", null)], panel.Used.Select(u => (u.Label, u.State)));
        Assert.DoesNotContain("Kệ", _prompts.Articles[1].Facts, StringComparison.Ordinal);

        await panel.RemoveCommand.ExecuteAsync(panel.Used[1]);
        await _editor.TabLoad;
        Assert.Equal("- Sản phẩm · Kệ sách: 450.000đ", _prompts.Articles[0].Facts);
        await panel.RestoreCommand.ExecuteAsync(Assert.Single(panel.Removed));
        await _editor.TabLoad;
        Assert.Equal((2, false), (panel.Used.Count, panel.HasRemoved));

        await _editor.MarkReadyCommand.ExecuteAsync(null);
        await _editor.TabLoad;
        Assert.False(panel.RemoveCommand.CanExecute(panel.Used[0]));
    }

    [Fact]
    public async Task Without_a_profile_nothing_is_added_and_a_deleted_one_is_reported()
    {
        var profile = _facts.Seed("F20", Fact("Đèn", ""));
        await OpenPromptsAsync(profile, "Chọn đèn");
        _facts.Profiles.Clear();
        _editor.SetBusinessProfiles([]);
        _editor.RefreshOpenTab();
        await _editor.TabLoad;
        Assert.Equal((BusinessProfileOption.DeletedName, false), (_editor.SelectedProfile!.Name, _editor.IsDirty));
        Assert.Contains("đã bị xóa", _editor.Prompts.Warning, StringComparison.Ordinal);

        _editor.SelectedProfile = BusinessProfileOption.None;
        Assert.True(_editor.IsDirty);
        await _editor.SaveCommand.ExecuteAsync(null);
        await _editor.TabLoad;
        Assert.Null(_prompts.Articles[0].Facts);
        Assert.False(_editor.Prompts.Facts.HasProfile);
    }

    [Fact]
    public async Task Creating_from_a_group_asks_for_style_and_profile()
    {
        var style = _styles.Seed("Tư vấn", Guide);
        var list = new CampaignListViewModel(_campaigns, _editor, _dialogs, EditorVm.NoWriting());
        Assert.True(await list.CreateFromGroupAsync("Không có gì để hỏi"));
        Assert.Null(_dialogs.LastSetup);

        _editor.SetWritingStyles([new(style.Id, style.Name)]);
        _editor.SetBusinessProfiles([new(Guid.NewGuid(), "A"), new(Guid.NewGuid(), "B")]);
        _dialogs.ConfirmAnswer = false;
        Assert.False(await list.CreateFromGroupAsync("Đèn ngủ"));

        _dialogs.ConfirmAnswer = true;
        Assert.True(await list.CreateFromGroupAsync("Đèn ngủ"));
        Assert.Equal(BusinessProfileOption.None, _dialogs.LastSetup!.Profile);
        Assert.Equal((style.Id, null), (_editor.WritingStyleId, _editor.BusinessProfileId));
    }

    [Fact]
    public async Task Title_rules_come_from_the_campaign_style()
    {
        var style = _styles.Seed("Tư vấn", Guide);
        var composer = new ArticlePromptComposer(_prompts, _styles, _facts, new FakeKeywordService());

        Assert.Equal("- Xưng hô: xưng em\n- Tiêu đề: ngắn; có số", await composer.TitleStyleAsync(style.Id, CancellationToken.None));
        Assert.Equal("", await composer.TitleStyleAsync(null, CancellationToken.None));
    }
}

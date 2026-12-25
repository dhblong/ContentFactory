using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;
using Xunit;

namespace ContentFactory.Keywords.Tests.Application;

public sealed class KeywordServiceTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "gemini-pro", "", true);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly FakeKeywordRepository _repository = new();
    private readonly FakeMetricsSource _metrics = new();
    private readonly FakeSearchQuerySource _search = new();
    private readonly FakeLsiGenerator _generator = new();
    private readonly FakeKeywordJudge _judge = new();
    private readonly FakeKeywordGrouper _grouper = new();

    /// <summary>Lô nhỏ 1.000 để thử chia lô mà không phải tạo hàng chục nghìn từ.</summary>
    private KeywordService CreateService() =>
        new(_repository, _metrics, _search, _generator, _judge, _grouper, new FakeModelCatalog { Models = [Gemini] }, TimeProvider.System) { MetricsLotSize = 1000 };

    private KeywordService CreateFullLotService() =>
        new(_repository, _metrics, _search, _generator, _judge, _grouper, new FakeModelCatalog { Models = [Gemini] }, TimeProvider.System);

    private void SetUpdated(long id, DateTime? updated)
    {
        var index = _repository.Keywords.FindIndex(k => k.Id == id);
        _repository.Keywords[index] = _repository.Keywords[index] with { Updated = updated };
    }

    [Fact]
    public async Task Refresh_by_default_sends_up_to_10000_keywords_in_one_call()
    {
        var ids = await _repository.AddAsync(
            [.. Enumerable.Range(0, 1500).Select(i => new NewKeyword($"từ {i}", KeywordMetrics.Empty, KeywordSource.Manual))], null, DateTime.UtcNow, _ct);

        await CreateFullLotService().RefreshMetricsAsync(ids, null, _ct);

        Assert.Equal(10_000, KeywordService.MaxMetricsLotSize);
        Assert.Equal(1500, Assert.Single(_metrics.Calls).Count);
    }

    [Fact]
    public async Task RefreshStale_sends_only_keywords_without_metrics_or_older_than_30_days()
    {
        var ids = await _repository.AddAsync(
            [.. new[] { "mới tra", "chưa tra", "tra lâu rồi" }.Select(t => new NewKeyword(t, KeywordMetrics.Empty, KeywordSource.Manual))], null, DateTime.UtcNow, _ct);
        SetUpdated(ids[0], DateTime.UtcNow.AddDays(-2));
        SetUpdated(ids[2], DateTime.UtcNow.AddDays(-31));
        await _repository.AddLsiAsync(ids[0], [new NewLsi("lsi của từ mới", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        await _repository.AddLsiAsync(ids[2], [new NewLsi("lsi của từ cũ", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        var reports = new List<RefreshProgress>();

        var result = await CreateService().RefreshStaleMetricsAsync(ids, new SyncProgress<RefreshProgress>(reports), _ct);

        Assert.Equal(new RefreshResult(2, 1), result);
        Assert.Equal(["chưa tra", "tra lâu rồi"], _metrics.Calls[0].Order());
        Assert.Equal(["lsi của từ cũ"], _metrics.Calls[1]);
        Assert.Equal(2, _metrics.Calls.Count);
        Assert.Equal([new(0, 2), new(2, 2)], reports);
        Assert.Null(_repository.Keywords.Single(k => k.Text == "mới tra").Metrics.AvgMonthlySearches);
    }

    [Fact]
    public async Task RefreshStale_when_everything_is_fresh_calls_google_not_at_all()
    {
        var ids = await _repository.AddAsync([new NewKeyword("đèn ngủ", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);
        SetUpdated(ids[0], DateTime.UtcNow.AddDays(-1));
        var reports = new List<RefreshProgress>();

        var result = await CreateService().RefreshStaleMetricsAsync(ids, new SyncProgress<RefreshProgress>(reports), _ct);

        Assert.Equal(new RefreshResult(0, 1), result);
        Assert.Empty(_metrics.Calls);
        Assert.Empty(reports);
    }

    [Fact]
    public async Task Refresh_sends_an_lsi_shared_by_several_keywords_once_and_updates_every_copy()
    {
        var ids = await _repository.AddAsync(
            [new NewKeyword("đèn ngủ", KeywordMetrics.Empty, KeywordSource.Manual), new NewKeyword("đèn bàn", KeywordMetrics.Empty, KeywordSource.Manual)],
            null, DateTime.UtcNow, _ct);
        await _repository.AddLsiAsync(ids[0], [new NewLsi("đèn gỗ", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        await _repository.AddLsiAsync(ids[1], [new NewLsi("Đèn  gỗ", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        _metrics.Metrics = text => KeywordText.Key(text) == KeywordText.Key("đèn gỗ") ? new KeywordMetrics(70, null, null, null, null) : null;

        await CreateService().RefreshMetricsAsync(ids, null, _ct);

        Assert.Single(_metrics.Calls[1]);
        Assert.All(_repository.Lsi, l => Assert.Equal(70, l.Avg));
    }

    [Fact]
    public async Task PreviewManual_when_metrics_source_fails_still_returns_candidates_with_warning()
    {
        _metrics.Failure = new KeywordSourceException("Chưa đăng nhập Google");

        var preview = await CreateService().PreviewManualAsync("đèn ngủ\r\n\r\n  đèn bàn  \n", null, _ct);

        Assert.Equal(["đèn ngủ", "đèn bàn"], preview.Candidates.Select(c => c.Text));
        Assert.All(preview.Candidates, c => Assert.Equal(KeywordMetrics.Empty, c.Metrics));
        Assert.Equal("Không tra được lượng tìm kiếm: Chưa đăng nhập Google. Có thể bấm Cập nhật số liệu sau.", preview.MetricsWarning);
    }

    [Fact]
    public async Task PreviewManual_uses_the_first_cell_of_pasted_excel_rows()
    {
        var preview = await CreateService().PreviewManualAsync("đèn ngủ\t1200\nđèn bàn\t90", null, _ct);

        Assert.Equal(["đèn ngủ", "đèn bàn"], preview.Candidates.Select(c => c.Text));
    }

    [Fact]
    public async Task PreviewManual_reports_lot_progress()
    {
        var reports = new List<LookupProgress>();
        var text = string.Join('\n', Enumerable.Range(0, 2500).Select(i => $"từ khóa {i}"));

        await CreateService().PreviewManualAsync(text, new SyncProgress<LookupProgress>(reports), _ct);

        Assert.Equal([new(0, 3), new(1, 3), new(2, 3), new(3, 3)], reports);
    }

    [Fact]
    public async Task Rename_to_an_existing_group_name_is_refused_in_vietnamese()
    {
        var service = CreateService();
        var lamps = await _repository.GetOrCreateGroupAsync("đèn", _ct);
        await _repository.GetOrCreateGroupAsync("bàn", _ct);

        var error = await Assert.ThrowsAsync<KeywordSourceException>(() => service.RenameGroupAsync(lamps, "  bàn ", _ct));
        await service.RenameGroupAsync(lamps, "đèn", _ct);

        Assert.Equal("Đã có nhóm tên \"bàn\".", error.Message);
    }

    [Fact]
    public async Task Import_with_nothing_new_creates_no_group()
    {
        await _repository.AddAsync([new NewKeyword("đèn", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);

        var result = await CreateService().ImportAsync(
            [new KeywordCandidate("Đèn", KeywordMetrics.Empty, CandidateStatus.New, null, null)], KeywordSource.Manual, "nhóm mới", _ct);

        Assert.Equal(0, result.Added);
        Assert.Empty(_repository.Groups);
    }

    [Fact]
    public async Task PreviewManual_sends_lots_of_at_most_1000()
    {
        var text = string.Join('\n', Enumerable.Range(0, 5000).Select(i => $"từ khóa {i}"));

        var preview = await CreateService().PreviewManualAsync(text, null, _ct);

        Assert.Equal(5, _metrics.Calls.Count);
        Assert.All(_metrics.Calls, call => Assert.True(call.Count <= 1000));
        Assert.Equal(5000, preview.Candidates.Count);
        Assert.Equal(100, preview.Candidates[4999].Metrics.AvgMonthlySearches);
    }

    [Fact]
    public async Task PreviewManual_skips_metrics_lookup_for_existing_keywords()
    {
        await _repository.AddAsync([new NewKeyword("đèn ngủ", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);

        var preview = await CreateService().PreviewManualAsync("Đèn Ngủ\nđèn bàn", null, _ct);

        Assert.Equal(CandidateStatus.Existing, preview.Candidates[0].Status);
        Assert.Equal(["đèn bàn"], _metrics.Calls.Single());
    }

    [Fact]
    public async Task PreviewSearchConsole_filters_by_min_impressions_and_keeps_stats()
    {
        _search.Rows = [new("đèn ngủ", 120, 8, 4.5), new("đèn bàn", 3, 0, 30)];

        var preview = await CreateService().PreviewSearchConsoleAsync("sc-domain:example.vn", SearchPeriod.Days28, 10, null, _ct);

        var candidate = Assert.Single(preview.Candidates);
        Assert.Equal("đèn ngủ", candidate.Text);
        Assert.Equal(new SearchStats(120, 8, 4.5), candidate.Search);
        Assert.Equal(100, candidate.Metrics.AvgMonthlySearches);
    }

    [Fact]
    public async Task PreviewIdeas_uses_idea_metrics_and_passes_page_token()
    {
        _metrics.Ideas = new([new("đèn ngủ gỗ", new KeywordMetrics(2900, Competition.Medium, 40, null, null))], "next");

        var preview = await CreateService().PreviewIdeasAsync(new KeywordIdeaSeed(KeywordSeedKind.Keywords, ["đèn ngủ"], null, null), null, _ct);

        Assert.Equal(2900, preview.Candidates.Single().Metrics.AvgMonthlySearches);
        Assert.Equal("next", preview.NextPageToken);
        Assert.Empty(_metrics.Calls);
    }

    [Fact]
    public async Task Import_saves_merged_with_empty_metrics_and_skips_existing()
    {
        await _repository.AddAsync([new NewKeyword("đèn bàn", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);
        var metrics = new KeywordMetrics(500, Competition.Low, 5, null, null);
        KeywordCandidate[] chosen =
        [
            new("đèn ngủ", metrics, CandidateStatus.New, null, null),
            new("den ngu", metrics, CandidateStatus.Merged, "đèn ngủ", null),
            new("đèn bàn", metrics, CandidateStatus.Existing, null, null),
        ];

        var result = await CreateService().ImportAsync(chosen, KeywordSource.GoogleAds, "Đèn", _ct);

        Assert.Equal(2, result.Added);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(2, result.AddedIds.Count);
        var saved = _repository.Keywords.Where(k => result.AddedIds.Contains(k.Id)).ToList();
        Assert.Equal(metrics, saved.Single(k => k.Text == "đèn ngủ").Metrics);
        Assert.Equal(KeywordMetrics.Empty, saved.Single(k => k.Text == "den ngu").Metrics);
        Assert.All(saved, k => Assert.Equal(KeywordSource.GoogleAds, k.Source));
        Assert.All(saved, k => Assert.Equal([_repository.Groups.Single().Key], k.Groups));
    }

    [Fact]
    public async Task Refresh_includes_lsi_texts_and_reports_progress()
    {
        var ids = await _repository.AddAsync(
            [.. Enumerable.Range(0, 1500).Select(i => new NewKeyword($"từ {i}", KeywordMetrics.Empty, KeywordSource.Manual))], null, DateTime.UtcNow, _ct);
        await _repository.AddLsiAsync(ids[0], [new NewLsi("gỗ óc chó", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        _metrics.Metrics = text => text == "gỗ óc chó" ? new KeywordMetrics(70, null, null, null, null) : new KeywordMetrics(9, null, null, null, null);
        var reports = new List<int>();

        await CreateService().RefreshMetricsAsync(ids, new SyncProgress(reports), _ct);

        Assert.All(_metrics.Calls, call => Assert.True(call.Count <= 1000));
        Assert.Contains("gỗ óc chó", _metrics.Calls.SelectMany(c => c));
        Assert.Equal(1500, reports[^1]);
        Assert.All(_repository.Keywords, k => Assert.Equal(9, k.Metrics.AvgMonthlySearches));
        Assert.Equal(70, _repository.Lsi.Single().Avg);
    }

    [Fact]
    public async Task Refresh_keeps_keyword_volume_when_google_merges_it_into_its_own_lsi()
    {
        var ids = await _repository.AddAsync([new NewKeyword("đèn ngủ gỗ", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);
        await _repository.AddLsiAsync(ids[0], [new NewLsi("đèn ngủ gỗ đẹp", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        _metrics.CloseVariants["đèn ngủ gỗ"] = "đèn ngủ gỗ đẹp";

        await CreateService().RefreshMetricsAsync(ids, null, _ct);

        Assert.Equal(100, _repository.Keywords.Single().Metrics.AvgMonthlySearches);
    }

    [Fact]
    public async Task PreviewManual_keeps_metrics_from_lots_that_succeeded()
    {
        _metrics.Failure = new KeywordSourceException("Hết hạn mức");
        _metrics.FailFromCall = 3;
        var text = string.Join('\n', Enumerable.Range(0, 2500).Select(i => $"từ khóa {i}"));

        var preview = await CreateService().PreviewManualAsync(text, null, _ct);

        Assert.Equal(100, preview.Candidates[1999].Metrics.AvgMonthlySearches);
        Assert.Null(preview.Candidates[2000].Metrics.AvgMonthlySearches);
        Assert.Equal("Không tra được lượng tìm kiếm cho 500/2.500 từ: Hết hạn mức. Có thể bấm Cập nhật số liệu sau.", preview.MetricsWarning);
    }

    [Fact]
    public async Task Group_names_over_100_characters_are_refused_before_saving()
    {
        var ids = await _repository.AddAsync([new NewKeyword("đèn", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);
        var name = new string('n', 101);
        var service = CreateService();

        var assign = await Assert.ThrowsAsync<KeywordSourceException>(() => service.AssignAsync(ids, name, _ct));
        var rename = await Assert.ThrowsAsync<KeywordSourceException>(() => service.RenameGroupAsync(1, name, _ct));
        var import = await Assert.ThrowsAsync<KeywordSourceException>(() => service.ImportAsync(
            [new KeywordCandidate("mới", KeywordMetrics.Empty, CandidateStatus.New, null, null)], KeywordSource.Manual, name, _ct));

        Assert.All([assign, rename, import], ex => Assert.Equal("Tên nhóm tối đa 100 ký tự.", ex.Message));
        Assert.Empty(_repository.Groups);
        Assert.Single(_repository.Keywords);
    }

    [Fact]
    public void Ai_model_text_never_contains_the_api_key()
    {
        var model = new AiModelChoice("Claude", AiKind.Claude, "sk-secret-123", "claude-opus-5-5", "", true);

        Assert.DoesNotContain("sk-secret-123", model.ToString());
        Assert.Equal(model.Label, model.ToString());
    }

    [Fact]
    public async Task Refresh_stops_after_cancellation_between_lots()
    {
        var ids = await _repository.AddAsync(
            [.. Enumerable.Range(0, 2500).Select(i => new NewKeyword($"từ {i}", KeywordMetrics.Empty, KeywordSource.Manual))], null, DateTime.UtcNow, _ct);
        using var cts = new CancellationTokenSource();
        _metrics.OnCall = cts.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().RefreshMetricsAsync(ids, null, cts.Token));

        Assert.Single(_metrics.Calls);
        Assert.Equal(1000, _repository.Keywords.Count(k => k.Updated is not null));
    }

    [Fact]
    public async Task GenerateLsi_marks_already_saved_and_survives_metrics_failure()
    {
        var ids = await _repository.AddAsync([new NewKeyword("đèn ngủ", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);
        await _repository.AddLsiAsync(ids[0], [new NewLsi("gỗ óc chó", null, LsiSource.Ai)], DateTime.UtcNow, _ct);
        _generator.Result = ["Gỗ Óc Chó", "ánh sáng vàng"];
        _metrics.Failure = new KeywordSourceException("401");

        var candidates = await CreateService().GenerateLsiAsync(ids[0], Gemini, _ct);

        Assert.Same(Gemini, _generator.LastModel);
        Assert.True(candidates.Single(c => c.Text == "Gỗ Óc Chó").AlreadySaved);
        Assert.False(candidates.Single(c => c.Text == "ánh sáng vàng").AlreadySaved);
        Assert.All(candidates, c => Assert.Null(c.AvgMonthlySearches));
    }

    [Fact]
    public async Task SaveLsi_skips_already_saved_candidates()
    {
        var ids = await _repository.AddAsync([new NewKeyword("đèn ngủ", KeywordMetrics.Empty, KeywordSource.Manual)], null, DateTime.UtcNow, _ct);

        await CreateService().SaveLsiAsync(ids[0], [new("ánh sáng vàng", 30, false), new("gỗ", null, true)], LsiSource.Ai, _ct);

        var saved = Assert.Single(_repository.Lsi);
        Assert.Equal(("ánh sáng vàng", 30L), (saved.Text, saved.Avg!.Value));
    }

    [Fact]
    public void LsiLookup_For_matches_nfd_and_case_variants()
    {
        var lookup = new LsiLookup(new Dictionary<string, IReadOnlyList<string>> { [KeywordText.Key("đèn ngủ")] = ["gỗ óc chó"] });

        Assert.Equal(["gỗ óc chó"], lookup.For("  ĐE\u0300N   Ngủ "));
        Assert.Empty(lookup.For(null));
        Assert.Empty(LsiLookup.Empty.For("đèn ngủ"));
    }

    [Fact]
    public async Task Manual_preview_does_not_look_up_strange_keywords()
    {
        var preview = await CreateService().PreviewManualAsync("đèn ngủ\nsite:abc.vn", null, _ct);

        Assert.Equal(["đèn ngủ"], Assert.Single(_metrics.Calls));
        Assert.Equal(CandidateStatus.Strange, preview.Candidates[1].Status);
    }

    private static List<string> Words(int count) => [.. Enumerable.Range(1, count).Select(i => $"từ {i}")];

    [Fact]
    public async Task Ai_filter_sends_250_keywords_at_a_time()
    {
        var words = Words(600);

        var lots = await CreateService().FilterWithAiAsync(words, "đèn", Gemini, _ct).ToListAsync(_ct);

        Assert.Equal([250, 250, 100], _judge.Calls.Select(c => c.Count));
        Assert.Equal(words, _judge.Calls.SelectMany(c => c));
        Assert.Equal([(1, 3, 0), (2, 3, 250), (3, 3, 500)], lots.Select(l => (l.Number, l.Total, l.Start)));
        Assert.All(lots, l => Assert.Null(l.Error));
    }

    [Fact]
    public async Task Ai_filter_continues_after_a_failed_lot()
    {
        _judge.FailOnCall = 2;

        var lots = await CreateService().FilterWithAiAsync(Words(600), "", Gemini, _ct).ToListAsync(_ct);

        Assert.Equal([null, "Gemini lỗi", null], lots.Select(l => l.Error));
        Assert.Equal(250, lots[1].Verdicts.Count);
        Assert.All(lots[1].Verdicts, v => Assert.Equal(KeywordVerdict.Unchecked, v));
        Assert.All(lots[2].Verdicts, v => Assert.Equal(KeywordVerdict.Keep, v));
    }

    [Fact]
    public async Task Ai_filter_stops_before_the_next_lot_when_cancelled()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_ct);
        var received = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in CreateService().FilterWithAiAsync(Words(600), "", Gemini, cancel.Token))
            {
                received++;
                await cancel.CancelAsync();
            }
        });

        Assert.Equal(1, received);
        Assert.Single(_judge.Calls);
    }

    [Fact]
    public async Task Ai_filter_with_no_keywords_calls_nothing()
    {
        Assert.Empty(await CreateService().FilterWithAiAsync([], "", Gemini, _ct).ToListAsync(_ct));
        Assert.Empty(_judge.Calls);
    }

    [Fact]
    public async Task Proposing_groups_tells_each_lot_what_is_already_known_and_drops_duplicates()
    {
        _grouper.Proposals = [["Đèn ngủ", "ĐÈN  THẢ", "", "Đèn thả", new string('x', 101)], ["đèn ngủ", "Đèn cây"]];

        var lots = await CreateService().ProposeGroupsAsync(Words(600), ["Đèn Ngủ"], Gemini, _ct).ToListAsync(_ct);

        Assert.Equal([500, 100], _grouper.ProposeCalls.Select(c => c.Keywords.Count));
        Assert.Equal(["Đèn Ngủ"], _grouper.ProposeCalls[0].Known);
        Assert.Equal(["Đèn Ngủ", "ĐÈN THẢ"], _grouper.ProposeCalls[1].Known);
        Assert.Equal([(1, 2), (2, 2)], lots.Select(l => (l.Number, l.Total)));
        Assert.Equal(["ĐÈN THẢ"], lots[0].NewGroups);
        Assert.Equal(["Đèn cây"], lots[1].NewGroups);
    }

    [Fact]
    public async Task A_failed_proposal_lot_does_not_stop_the_next()
    {
        _grouper.Proposals = [null, ["Đèn cây"]];

        var lots = await CreateService().ProposeGroupsAsync(Words(600), [], Gemini, _ct).ToListAsync(_ct);

        Assert.Equal(["Gemini lỗi", null], lots.Select(l => l.Error));
        Assert.Empty(lots[0].NewGroups);
        Assert.Equal(["Đèn cây"], lots[1].NewGroups);
    }

    [Fact]
    public async Task Assigning_groups_sends_250_at_a_time_and_survives_a_failed_lot()
    {
        _grouper.FailAssignOnCall = 2;

        var lots = await CreateService().AssignGroupsWithAiAsync(Words(600), ["a", "b"], Gemini, _ct).ToListAsync(_ct);

        Assert.Equal([250, 250, 100], _grouper.AssignCalls.Select(c => c.Count));
        Assert.Equal([(1, 3, 0), (2, 3, 250), (3, 3, 500)], lots.Select(l => (l.Number, l.Total, l.Start)));
        Assert.Equal([null, "Gemini lỗi", null], lots.Select(l => l.Error));
        Assert.Equal(250, lots[1].GroupIndexes.Count);
        Assert.All(lots[1].GroupIndexes, Assert.Null);
        Assert.All(lots[2].GroupIndexes, i => Assert.Equal(0, i));
    }

    [Fact]
    public async Task Grouping_stops_before_the_next_lot_when_cancelled()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_ct);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in CreateService().AssignGroupsWithAiAsync(Words(600), ["a"], Gemini, cancel.Token))
            {
                await cancel.CancelAsync();
            }
        });

        Assert.Single(_grouper.AssignCalls);
    }

    private sealed class SyncProgress(List<int> reports) : IProgress<int>
    {
        public void Report(int value) => reports.Add(value);
    }

    private sealed class SyncProgress<T>(List<T> reports) : IProgress<T>
    {
        public void Report(T value) => reports.Add(value);
    }
}

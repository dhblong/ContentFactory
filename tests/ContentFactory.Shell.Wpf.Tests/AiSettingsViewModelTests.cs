using System.Net.Http;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class AiSettingsViewModelTests
{
    private readonly FakeAiSettingsService _service = new();
    private readonly FakeDialogService _dialogs = new();

    [Fact]
    public void Stored_providers_are_listed_and_the_first_is_selected()
    {
        _service.Stored = [Dto("Gemini", AiProviderKind.Gemini, isDefault: true), Dto("Claude", AiProviderKind.Claude)];

        var vm = new AiSettingsViewModel(_service, _dialogs);

        Assert.Equal(["Gemini", "Claude"], vm.Providers.Select(p => p.Name));
        Assert.Same(vm.Providers[0], vm.Selected);
        Assert.True(vm.Providers[0].IsDefault);
    }

    [Fact]
    public void First_added_entry_becomes_the_default_and_names_are_unique()
    {
        var vm = new AiSettingsViewModel(_service, _dialogs);

        vm.AddCommand.Execute(null);
        vm.AddCommand.Execute(null);

        Assert.Equal(["AI mới 1", "AI mới 2"], vm.Providers.Select(p => p.Name));
        Assert.True(vm.Providers[0].IsDefault);
        Assert.False(vm.Providers[1].IsDefault);
        Assert.Same(vm.Providers[1], vm.Selected);
        Assert.True(vm.Providers[1].Enabled);
    }

    [Fact]
    public void Removing_the_default_moves_it_to_the_first_enabled_entry()
    {
        _service.Stored = [Dto("a", isDefault: true), Dto("b", enabled: false), Dto("c")];
        var vm = new AiSettingsViewModel(_service, _dialogs);

        vm.RemoveCommand.Execute(null);

        Assert.Equal(["b", "c"], vm.Providers.Select(p => p.Name));
        Assert.True(vm.Providers.Single(p => p.Name == "c").IsDefault);
        Assert.False(vm.Providers.Single(p => p.Name == "b").IsDefault);
    }

    [Fact]
    public void Removing_the_last_entry_leaves_nothing_selected()
    {
        _service.Stored = [Dto("a", isDefault: true)];
        var vm = new AiSettingsViewModel(_service, _dialogs);

        vm.RemoveCommand.Execute(null);

        Assert.Empty(vm.Providers);
        Assert.Null(vm.Selected);
        Assert.False(vm.RemoveCommand.CanExecute(null));
    }

    [Fact]
    public void Set_default_keeps_exactly_one()
    {
        _service.Stored = [Dto("a", isDefault: true), Dto("b")];
        var vm = new AiSettingsViewModel(_service, _dialogs);
        vm.Selected = vm.Providers[1];

        vm.SetDefaultCommand.Execute(null);

        Assert.Equal([false, true], vm.Providers.Select(p => p.IsDefault));
    }

    [Fact]
    public void Disabling_the_default_moves_it_and_disabled_entries_cannot_become_default()
    {
        _service.Stored = [Dto("a", isDefault: true), Dto("b")];
        var vm = new AiSettingsViewModel(_service, _dialogs);

        vm.Providers[0].Enabled = false;

        Assert.Equal([false, true], vm.Providers.Select(p => p.IsDefault));
        vm.Selected = vm.Providers[0];
        Assert.False(vm.SetDefaultCommand.CanExecute(null));
    }

    [Fact]
    public void Base_url_is_shown_only_for_the_compatible_type()
    {
        var vm = new AiSettingsViewModel(_service, _dialogs);
        vm.AddCommand.Execute(null);
        var item = vm.Selected!;
        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.False(item.ShowsBaseUrl);
        item.Kind = AiProviderKind.OpenAICompatible;

        Assert.True(item.ShowsBaseUrl);
        Assert.Contains(nameof(AiProviderItemViewModel.ShowsBaseUrl), changed);
    }

    [Fact]
    public async Task Test_fills_model_suggestions_of_the_selected_entry()
    {
        _service.Stored = [Dto("a", isDefault: true)];
        var vm = new AiSettingsViewModel(_service, _dialogs);
        vm.Selected!.ApiKey = "new-key";

        await vm.TestCommand.ExecuteAsync(null);

        Assert.Equal("new-key", _service.Tested.Single().ApiKey);
        Assert.Equal(["m-1", "m-2"], vm.Selected.ModelSuggestions);
        Assert.False(vm.IsStatusError);
        Assert.Contains("2 model", vm.StatusMessage);
    }

    [Fact]
    public async Task Test_failure_is_shown()
    {
        _service.Stored = [Dto("a", isDefault: true)];
        _service.TestResult = Result.Failure<IReadOnlyList<string>>(new Error("AiSettings.Unauthorized", "API key không hợp lệ hoặc không có quyền (HTTP 401)."));
        var vm = new AiSettingsViewModel(_service, _dialogs);

        await vm.TestCommand.ExecuteAsync(null);

        Assert.True(vm.IsStatusError);
        Assert.Contains("API key không hợp lệ", vm.StatusMessage);
        Assert.Contains("Không kiểm tra được: API key không hợp lệ", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Test_exception_is_shown_as_toast()
    {
        _service.Stored = [Dto("a", isDefault: true)];
        _service.TestException = new HttpRequestException("quota exhausted");
        var vm = new AiSettingsViewModel(_service, _dialogs);

        await vm.TestCommand.ExecuteAsync(null);

        Assert.True(vm.IsStatusError);
        Assert.Contains("quota exhausted", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public void Save_sends_every_entry_and_confirms()
    {
        _service.Stored = [Dto("a", isDefault: true), Dto("b", AiProviderKind.OpenAICompatible, baseUrl: "http://x")];
        var vm = new AiSettingsViewModel(_service, _dialogs);

        vm.SaveCommand.Execute(null);

        Assert.Equal(_service.Stored, _service.Saves.Single());
        Assert.False(vm.IsStatusError);
        Assert.Equal("Đã lưu.", vm.StatusMessage);
    }

    [Fact]
    public void Save_failure_is_shown()
    {
        _service.SaveResult = Result.Failure(new Error("AiSettings.ApiKeyRequired", "\"a\": API key là bắt buộc."));
        var vm = new AiSettingsViewModel(_service, _dialogs);

        vm.SaveCommand.Execute(null);

        Assert.True(vm.IsStatusError);
        Assert.Contains("API key là bắt buộc", vm.StatusMessage);
        Assert.Contains("API key là bắt buộc", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public void Every_kind_has_a_display_name()
    {
        Assert.All(Enum.GetValues<AiProviderKind>(), kind => Assert.False(string.IsNullOrEmpty(DisplayNames.Of(kind))));
        Assert.Equal(Enum.GetValues<AiProviderKind>().Length, DisplayNames.AiKindOptions.Count);
    }

    private static AiProviderDto Dto(string name, AiProviderKind kind = AiProviderKind.OpenAI, bool enabled = true, bool isDefault = false, string baseUrl = "") =>
        new(name, kind, "k", "m", baseUrl, enabled, isDefault);
}

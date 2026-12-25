namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một mục trong ô chọn hồ sơ thông tin của chiến dịch.</summary>
public sealed record BusinessProfileOption(Guid? Id, string Name)
{
    public const string DeletedName = "(Hồ sơ đã bị xóa)";

    public static readonly BusinessProfileOption None = new(null, "Không chọn");
}

/// <summary>Hỏi văn phong và hồ sơ khi tạo chiến dịch từ nhóm từ khóa; loại nào chỉ có một thì chọn sẵn.</summary>
public sealed class CampaignSetupViewModel
{
    public CampaignSetupViewModel(string campaignName, IEnumerable<WritingStyleOption> styles, IEnumerable<BusinessProfileOption> profiles)
    {
        Heading = $"Tạo chiến dịch \"{campaignName}\"";
        Styles = [WritingStyleOption.None, .. styles.Where(IsReal)];
        Profiles = [BusinessProfileOption.None, .. profiles.Where(IsReal)];
        Style = Styles.Count == 2 ? Styles[1] : Styles[0];
        Profile = Profiles.Count == 2 ? Profiles[1] : Profiles[0];
    }

    public string Heading { get; }

    public IReadOnlyList<WritingStyleOption> Styles { get; }

    public IReadOnlyList<BusinessProfileOption> Profiles { get; }

    public WritingStyleOption Style { get; set; }

    public BusinessProfileOption Profile { get; set; }

    /// <summary>False khi chưa có văn phong lẫn hồ sơ nào, không cần hỏi.</summary>
    public bool HasChoices => Styles.Count + Profiles.Count > 2;

    // Mục "đã bị xóa" thuộc chiến dịch đang mở, không chọn cho chiến dịch mới được.
    private static bool IsReal(WritingStyleOption option) => option.Id is not null && option.Name != WritingStyleOption.DeletedName;

    private static bool IsReal(BusinessProfileOption option) => option.Id is not null && option.Name != BusinessProfileOption.DeletedName;
}

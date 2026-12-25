namespace RadaTik.ViewModels.Onboarding;

public enum CompanyLaunchStepKind
{
    Required = 0,
    Recommended = 1,
    Optional = 2,
    Gate = 3
}

public static class CompanyLaunchStepKeys
{
    public const string Password = "password";
    public const string Company = "company";
    public const string Wallet = "wallet";
    public const string Settings = "settings";
    public const string Capital = "capital";
    public const string Finance = "finance";
    public const string Towers = "towers";
    public const string Profiles = "profiles";
    public const string Warehouse = "warehouse";
    public const string Coverage = "coverage";
    public const string Employees = "employees";
    public const string Subscriber = "subscriber";
    public const string Done = "done";
}

public sealed class CompanyLaunchWizardStep
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public required string ActionUrl { get; init; }
    public required string ActionLabel { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsSkipped { get; init; }
    public CompanyLaunchStepKind Kind { get; init; }
    public bool IsCurrent { get; init; }

    public bool CountsAsDone => IsCompleted || IsSkipped;

    public bool IsRequired => Kind is CompanyLaunchStepKind.Required or CompanyLaunchStepKind.Gate;
}

public sealed class CompanyLaunchWizardViewModel
{
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public required IReadOnlyList<CompanyLaunchWizardStep> Steps { get; init; }
    public string? CurrentStepKey { get; init; }
    public bool IsDismissed { get; init; }
    public bool AllRequiredComplete { get; init; }
    public bool AllComplete { get; init; }
    public int CompletedRequired { get; init; }
    public int TotalRequired { get; init; }
    public int ProgressPercent { get; init; }
    public string LaunchUrl { get; init; } = "/networkManager/launch";
    public string DismissUrl { get; init; } = "/networkManager/launch/dismiss";

    /// <summary>بطاقة إرشادية اختيارية — تختفي عند الإخفاء أو اكتمال/تخطي كل الخطوات.</summary>
    public bool ShouldShowBanner =>
        !IsDismissed && !AllComplete;
}

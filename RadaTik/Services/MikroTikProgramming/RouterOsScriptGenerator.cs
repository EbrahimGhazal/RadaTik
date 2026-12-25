using Microsoft.Extensions.DependencyInjection;
using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Services.CustomerService;
using RadaTik.Services.MikroTikProgramming.Composers;
using RadaTik.Services.MikroTikProgramming.RouterOs;

namespace RadaTik.Services.MikroTikProgramming;

public sealed class MikroTikProgramGenerationResult
{
    public bool Success { get; init; }
    public string ScriptBody { get; init; } = string.Empty;
    public string Instructions { get; init; } = string.Empty;
    public string Warnings { get; init; } = string.Empty;
    public string RiskFlagsJson { get; init; } = "[]";
    public IReadOnlyList<string> Errors { get; init; } = [];
}

public interface IRouterOsScriptGenerator
{
    MikroTikProgramGenerationResult Generate(MikroTikProgramIntent intent);
}

public sealed class RouterOsScriptGenerator : IRouterOsScriptGenerator
{
    private readonly IReadOnlyDictionary<string, IScenarioScriptComposer> _composers;

    public RouterOsScriptGenerator()
        : this(
        [
            new PppoeScenarioComposer(),
            new HotspotScenarioComposer(),
            new IspEdgeScenarioComposer(),
            new BasicNatScenarioComposer(),
            new WifiRouterScenarioComposer(),
            new OfficeVlansScenarioComposer(),
            new MultiPppoeScenarioComposer(),
            new CapsManScenarioComposer(),
            new CustomScenarioComposer()
        ])
    {
    }

    [ActivatorUtilitiesConstructor]
    public RouterOsScriptGenerator(IEnumerable<IScenarioScriptComposer> composers)
    {
        _composers = composers.ToDictionary(c => c.ScenarioKey, StringComparer.OrdinalIgnoreCase);
        if (_composers.Count == 0)
        {
            throw new InvalidOperationException("لم يُسجَّل أي مولّد سيناريو MikroTik.");
        }
    }

    public MikroTikProgramGenerationResult Generate(MikroTikProgramIntent intent)
    {
        MikroTikProgramValidationResult validation = MikroTikProgramIntentValidator.Validate(intent);
        if (!validation.IsValid)
        {
            return new MikroTikProgramGenerationResult
            {
                Success = false,
                Errors = validation.Errors
            };
        }

        if (!_composers.TryGetValue(intent.ScenarioKey, out IScenarioScriptComposer? composer))
        {
            return new MikroTikProgramGenerationResult
            {
                Success = false,
                Errors = ["لا يوجد مولّد لهذا السيناريو."]
            };
        }

        bool additive = intent.WorkMode == MikroTikProgramWorkMode.Additive
            || intent.TargetMode == MikroTikProgramTargetMode.Existing;
        var script = new RouterOsScriptBuilder(additive);
        IRouterOsDialect dialect = RouterOsDialectFactory.For(intent.RouterOsMajor);
        composer.Compose(script, intent, dialect);

        string body = script.ToString();
        MikroTikScriptScanResult scan = MikroTikScriptSafetyScanner.Scan(body);
        MikroTikScenarioDefinition scenario = MikroTikScenarioCatalog.Get(intent.ScenarioKey);
        var warnings = new List<string>(validation.Warnings);
        if (!string.IsNullOrWhiteSpace(scan.WarningsText))
        {
            warnings.Add(scan.WarningsText);
        }

        return new MikroTikProgramGenerationResult
        {
            Success = true,
            ScriptBody = body,
            Instructions = MikroTikProgramInstructionComposer.Compose(intent, scenario),
            Warnings = string.Join(Environment.NewLine, warnings.Where(w => !string.IsNullOrWhiteSpace(w))),
            RiskFlagsJson = scan.RiskFlagsJson
        };
    }
}

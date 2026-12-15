namespace Modules.Analysis;

public interface IAnalysisDefinitionHandler
{
    string Code { get; }
    int Version { get; }
    AnalysisDefinitionDto Descriptor { get; }
    Task<AnalysisWorkResult> AnalyzeAsync(Shared.Primitives.Identifiers.TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken cancellationToken);
}

public sealed class CollectionsHygieneDefinitionHandler(CollectionsHygieneAnalyzer analyzer) : IAnalysisDefinitionHandler
{
    public string Code => "collections-hygiene";
    public int Version => 3;
    public AnalysisDefinitionDto Descriptor => new(Code, Version, "تحليل تحصيلات العملاء", "Collections Hygiene", "Active");
    public Task<AnalysisWorkResult> AnalyzeAsync(Shared.Primitives.Identifiers.TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken cancellationToken)
        => analyzer.AnalyzeAsync(tenantId, claim, request, cancellationToken);
}

public sealed class SalesIntelligenceDefinitionHandler(CommercialSalesAnalyzer analyzer) : IAnalysisDefinitionHandler
{
    public string Code => CommercialSalesAnalyzer.Code;
    public int Version => CommercialSalesAnalyzer.DefinitionVersion;
    public AnalysisDefinitionDto Descriptor => new(Code, Version, "ذكاء المبيعات متعدد القنوات", "Multi-channel Sales Intelligence", "Active");
    public Task<AnalysisWorkResult> AnalyzeAsync(Shared.Primitives.Identifiers.TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken cancellationToken)
        => analyzer.AnalyzeAsync(tenantId, claim, request, cancellationToken);
}

public sealed class InventoryIntelligenceDefinitionHandler(InventoryIntelligenceAnalyzer analyzer) : IAnalysisDefinitionHandler
{
    public string Code => InventoryIntelligenceAnalyzer.Code;
    public int Version => InventoryIntelligenceAnalyzer.DefinitionVersion;
    public AnalysisDefinitionDto Descriptor => new(Code, Version, "تحليل المخزون", "Inventory Intelligence", "Active");
    public Task<AnalysisWorkResult> AnalyzeAsync(Shared.Primitives.Identifiers.TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken cancellationToken)
        => analyzer.AnalyzeAsync(tenantId, claim, request, cancellationToken);
}

public sealed class AnalysisDefinitionRegistry(IEnumerable<IAnalysisDefinitionHandler> handlers)
{
    private readonly IReadOnlyDictionary<string, IAnalysisDefinitionHandler> byCode = handlers.ToDictionary(x => x.Code, StringComparer.Ordinal);
    public IReadOnlyCollection<AnalysisDefinitionDto> Definitions => byCode.Values.Select(x => x.Descriptor).OrderBy(x => x.Code, StringComparer.Ordinal).ToArray();
    public IAnalysisDefinitionHandler Get(string code) => byCode.TryGetValue(code, out var handler) ? handler : throw new AnalysisException("analysis.definition_not_found", "The analysis definition is not available.");
}

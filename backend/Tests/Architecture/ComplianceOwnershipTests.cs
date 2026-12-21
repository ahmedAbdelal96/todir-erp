using System.Text.Json;
using Xunit;

namespace ArchitectureTests;

public sealed class ComplianceOwnershipTests
{
    [Fact]
    public void ComplianceModuleDeclaresOwnerContractsWithoutCrossModuleTableOwnership()
    {
        var root = FindRepositoryRoot();
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "backend", "Modules", "Compliance", "module.manifest.json")));
        var module = manifest.RootElement;
        Assert.Equal("compliance", module.GetProperty("id").GetString());
        Assert.Equal("business_compliance", module.GetProperty("owns").GetProperty("schema").GetString());
        var dependencies = module.GetProperty("dependencies").GetProperty("hard").EnumerateArray().Select(value => value.GetString()).ToArray();
        Assert.Contains("platform-kernel", dependencies);
        Assert.Contains("invoicing", dependencies);
        Assert.Contains("tax", dependencies);
        Assert.DoesNotContain("ledger", dependencies);
        Assert.DoesNotContain("subledger", dependencies);
    }

    [Fact]
    public void ComplianceReadReusesInvoiceDetailAccessWhileMutationsStaySeparate()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root, "backend", "Modules", "Compliance", "Controllers", "ComplianceModuleExtensions.cs"));
        Assert.Contains("\"compliance.read\"", source);
        Assert.Contains("\"invoicing.regulatory_details\"", source);
        Assert.Contains("\"compliance.reconcile\"", source);
        Assert.Contains("\"compliance.cancel\"", source);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "Directory.Build.props"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }
}

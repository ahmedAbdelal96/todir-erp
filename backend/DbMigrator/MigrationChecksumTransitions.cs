namespace DbMigrator;

/// <summary>
/// Exact historical byteset transitions needed to read the two known local development histories.
/// Every identity and both checksum endpoints are pinned so editing a target SQL file cannot
/// silently broaden this compatibility exception.
/// </summary>
public static class MigrationChecksumTransitions
{
    private static readonly Dictionary<(string ModuleId, string ScriptName), (string Previous, string Target)> Approved =
        new Dictionary<(string ModuleId, string ScriptName), (string Previous, string Target)>
        {
            [("inventory", "inventory-schema.sql")] =
                ("d8086b4387a76aed8697fc8179866024e8792a8f177e37729ccf123d354c98db", "027542a14f92232efa2ad23c9840340d88747d606899b88c7be2ef8de6244d01"),
            [("expenses", "expenses-forward-fix-runtime-audit-privileges.sql")] =
                ("625e725a3221abd51c9e5b967d97bc67453d5577019488d1a57ea50ddecd7550", "42e1e1e52ef545ac28d23883c945da663b95f6078f9335c582f93b74c96425c7")
        };

    public static bool IsApproved(string moduleId, string scriptName, string previousChecksum, string targetChecksum) =>
        Approved.TryGetValue((moduleId, scriptName), out var transition)
        && string.Equals(previousChecksum, transition.Previous, StringComparison.Ordinal)
        && string.Equals(targetChecksum, transition.Target, StringComparison.Ordinal);
}

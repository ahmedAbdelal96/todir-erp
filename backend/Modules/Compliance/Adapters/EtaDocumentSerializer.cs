using System.Text;
using System.Text.Json;

namespace Modules.Compliance.Adapters;

public static class EtaDocumentSerializer
{
    public static string Serialize(JsonElement document)
    {
        var output = new StringBuilder();
        AppendDocumentValue(output, document);
        return output.ToString();
    }

    private static void AppendDocumentValue(StringBuilder output, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in value.EnumerateObject())
                {
                    var name = property.Name.ToUpperInvariant();
                    if (property.Value.ValueKind == JsonValueKind.Array)
                    {
                        AppendQuoted(output, name);
                        foreach (var element in property.Value.EnumerateArray())
                        {
                            AppendQuoted(output, name);
                            AppendDocumentValue(output, element);
                        }
                    }
                    else
                    {
                        AppendQuoted(output, name);
                        AppendDocumentValue(output, property.Value);
                    }
                }
                break;
            case JsonValueKind.Array:
                foreach (var element in value.EnumerateArray()) AppendDocumentValue(output, element);
                break;
            case JsonValueKind.String:
                AppendQuoted(output, value.GetString()!.Replace("\"", "\\\"", StringComparison.Ordinal));
                break;
            default:
                AppendQuoted(output, value.GetRawText());
                break;
        }
    }

    private static void AppendQuoted(StringBuilder output, string value)
    {
        output.Append('"').Append(value).Append('"');
    }
}

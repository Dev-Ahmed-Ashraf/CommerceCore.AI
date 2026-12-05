using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace CommerceCore.Infrastructure.AI.Agents;

/// <summary>
/// Shared AIFunction factory that sanitizes generated JSON Schemas for Gemini's OpenAI-compatible endpoint,
/// which rejects union type arrays (e.g. ["string", "null"]), "$schema", and "default" keywords.
/// </summary>
internal static class GeminiToolFactory
{
    public static AIFunction Create(Delegate method, string name) =>
        AIFunctionFactory.Create(method, new AIFunctionFactoryOptions
        {
            Name = name,
            ExcludeResultSchema = true,
            JsonSchemaCreateOptions = new AIJsonSchemaCreateOptions
            {
                IncludeSchemaKeyword = false,
                TransformSchemaNode = static (_, node) => SanitizeSchemaNode(node)
            }
        });

    private static JsonNode SanitizeSchemaNode(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            obj.Remove("$schema");
            obj.Remove("default");

            if (obj.TryGetPropertyValue("type", out var typeNode) && typeNode is JsonArray typeArray)
            {
                var primaryType = typeArray
                    .Select(t => t?.GetValue<string>())
                    .FirstOrDefault(t => !string.IsNullOrEmpty(t) && !string.Equals(t, "null", StringComparison.OrdinalIgnoreCase))
                    ?? "string";

                obj["type"] = primaryType;
            }
        }

        return node;
    }
}

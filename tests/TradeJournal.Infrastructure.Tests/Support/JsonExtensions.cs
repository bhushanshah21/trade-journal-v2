using System.Text.Json.Nodes;

namespace TradeJournal.Infrastructure.Tests.Support;

public static class JsonExtensions
{
    /// <summary>jsonb reformats JSON (spaces, key order); compact it so assertions can match "Key":value.</summary>
    public static string? Compact(this string? json) => json is null ? null : JsonNode.Parse(json)?.ToJsonString();
}

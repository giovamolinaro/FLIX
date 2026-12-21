using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Flix;

/// <summary>Correlazione diagnostica per richiesta, job, acquisizione e processo (FV-009).</summary>
internal static class ConversionDiagnostics
{
    static readonly AsyncLocal<ConversionTrace?> Scope = new();

    internal static ConversionTrace BeginRequest()
    {
        var trace = ConversionTrace.Create();
        Scope.Value = trace;
        return trace;
    }

    internal static ConversionTrace? Current => Scope.Value;

    internal static void Clear(ConversionTrace trace)
    {
        if (ReferenceEquals(Scope.Value, trace)) Scope.Value = null;
    }

    internal static void Log(string name, object? detail = null) => Evidence.Log(name, Enrich(detail));

    internal static object Enrich(object? detail)
    {
        var trace = Scope.Value;
        if (trace == null) return detail ?? new { };
        var payload = ToNode(detail);
        payload["requestId"] = trace.RequestId;
        payload["jobId"] = trace.JobId;
        payload["processId"] = trace.ProcessId;
        if (!string.IsNullOrEmpty(trace.AcquisitionId)) payload["acquisitionId"] = trace.AcquisitionId!;
        return payload;
    }

    static JsonObject ToNode(object? detail)
    {
        if (detail == null) return new JsonObject();
        if (detail is JsonObject jo) return jo.DeepClone().AsObject();
        if (detail is IDictionary dict)
        {
            var node = new JsonObject();
            foreach (DictionaryEntry entry in dict)
            {
                string? key = entry.Key?.ToString();
                if (string.IsNullOrEmpty(key)) continue;
                node[key] = JsonValue.Create(entry.Value);
            }
            return node;
        }
        try
        {
            string json = JsonSerializer.Serialize(detail, new JsonSerializerOptions { IncludeFields = true });
            return JsonNode.Parse(json)?.AsObject() ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject { ["detail"] = detail.ToString() };
        }
    }
}

internal sealed class ConversionTrace
{
    internal string RequestId { get; }
    internal string JobId { get; }
    internal int ProcessId { get; }
    internal string? AcquisitionId { get; private set; }

    ConversionTrace(string requestId, string jobId, int processId)
    {
        RequestId = requestId;
        JobId = jobId;
        ProcessId = processId;
    }

    internal static ConversionTrace Create() =>
        new(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), Environment.ProcessId);

    internal string BeginAcquisition(string? engineId = null)
    {
        AcquisitionId = Guid.NewGuid().ToString("N");
        ConversionDiagnostics.Log("engine.acquisition.start", new { engineId });
        return AcquisitionId;
    }

    internal void EndAcquisition(string? engineId, bool success, string? diagnostic = null) =>
        ConversionDiagnostics.Log("engine.acquisition.end", new { engineId, success, diagnostic });
}
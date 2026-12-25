using System.Text.Json;
using System.Text.Json.Serialization;

namespace SatinAlma.Workflow;

/// <summary>Tasarımcının ürettiği, motorun çalıştırdığı çizim.</summary>
public record WorkflowGraph(List<GraphNode> Nodes, List<GraphEdge> Edges)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static WorkflowGraph Parse(string json) =>
        JsonSerializer.Deserialize<WorkflowGraph>(json, Json) ?? throw new WorkflowException("Akış okunamadı.");

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public GraphNode Node(string id) =>
        Nodes.FirstOrDefault(n => n.Id == id) ?? throw new WorkflowException($"Akışta '{id}' adımı yok.");

    /// <summary>Adımdan, verilen sonuca (approve, reject, true, ...) göre çıkan oku takip eder.</summary>
    public GraphNode Next(GraphNode from, string outcome)
    {
        var edge = Edges.FirstOrDefault(e => e.From == from.Id && e.On == outcome)
            ?? throw new WorkflowException($"'{from.Name}' adımının '{outcome}' oku bağlı değil.");
        return Node(edge.To);
    }
}

public record GraphNode
{
    public required string Id { get; init; }
    public required string Type { get; init; }
    public string Name { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }

    /// <summary>approval: kim onaylayacak (bkz. ApproverRules)</summary>
    public string? Approver { get; init; }

    /// <summary>condition: alan, karşılaştırma ve değer</summary>
    public string? Field { get; init; }
    public string? Op { get; init; }
    public decimal? Value { get; init; }

    /// <summary>end: approved veya rejected</summary>
    public string? Result { get; init; }
}

public record GraphEdge(string From, string On, string To);

public static class NodeTypes
{
    public const string Start = "start", Approval = "approval", Condition = "condition", Revision = "revision", End = "end";

    /// <summary>Her kutudan çıkması zorunlu oklar.</summary>
    public static readonly Dictionary<string, string[]> Outcomes = new()
    {
        [Start] = ["next"],
        [Approval] = ["approve", "reject", "revise"],
        [Condition] = ["true", "false"],
        [Revision] = ["resubmit"],
        [End] = []
    };
}

/// <summary>Kullanıcıya gösterilecek iş kuralı hatası.</summary>
public class WorkflowException(string message) : Exception(message);

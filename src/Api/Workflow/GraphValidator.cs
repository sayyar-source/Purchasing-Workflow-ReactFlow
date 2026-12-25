using SatinAlma.Domain;

namespace SatinAlma.Workflow;

/// <summary>Yayınlamadan önce çizimi denetler. Boş liste: akış çalıştırılabilir.</summary>
public static class GraphValidator
{
    private static readonly Dictionary<string, string> OutcomeNames = new()
    {
        ["next"] = "Başla", ["approve"] = "Onayla", ["reject"] = "Reddet", ["revise"] = "Revize",
        ["true"] = "Evet", ["false"] = "Hayır", ["resubmit"] = "Tekrar gönder"
    };

    public static List<string> Validate(WorkflowGraph graph, DocumentType type)
    {
        var errors = new List<string>();
        var nodes = new Dictionary<string, GraphNode>();
        foreach (var n in graph.Nodes)
            if (!nodes.TryAdd(n.Id, n)) errors.Add($"'{n.Id}' kimliği iki kutuda kullanılmış.");

        var starts = graph.Nodes.Where(n => n.Type == NodeTypes.Start).ToList();
        if (starts.Count != 1) errors.Add("Akışta tam olarak bir Başlangıç kutusu olmalı.");

        foreach (var n in graph.Nodes)
        {
            if (!NodeTypes.Outcomes.TryGetValue(n.Type, out var outcomes))
            {
                errors.Add($"'{n.Name}' kutusunun tipi bilinmiyor: {n.Type}");
                continue;
            }
            if (string.IsNullOrWhiteSpace(n.Name)) errors.Add("Adı boş bir kutu var.");

            foreach (var o in outcomes)
            {
                var count = graph.Edges.Count(e => e.From == n.Id && e.On == o);
                if (count == 0) errors.Add($"'{n.Name}' kutusunun '{OutcomeNames[o]}' oku bağlı değil.");
                if (count > 1) errors.Add($"'{n.Name}' kutusundan birden fazla '{OutcomeNames[o]}' oku çıkıyor.");
            }

            if (n.Type == NodeTypes.Approval && !ApproverRules.IsKnown(n.Approver))
                errors.Add($"'{n.Name}' kutusunda onaycı seçilmemiş.");
            if (n.Type == NodeTypes.Condition &&
                (!ConditionEvaluator.Fields[type].Contains(n.Field ?? "") || !ConditionEvaluator.Ops.Contains(n.Op ?? "") || n.Value is null))
                errors.Add($"'{n.Name}' koşulunda alan, karşılaştırma ve değer seçilmeli.");
            if (n.Type == NodeTypes.End && n.Result is not ("approved" or "rejected"))
                errors.Add($"'{n.Name}' bitişinin sonucu seçilmemiş.");
        }

        foreach (var e in graph.Edges)
        {
            if (!nodes.TryGetValue(e.From, out var from) || !nodes.TryGetValue(e.To, out var to))
                errors.Add("Olmayan bir kutuya bağlı ok var.");
            else if (to.Type == NodeTypes.Start)
                errors.Add("Başlangıç kutusuna ok bağlanamaz.");
            else if (NodeTypes.Outcomes.TryGetValue(from.Type, out var valid) && !valid.Contains(e.On))
                errors.Add($"'{from.Name}' kutusundan geçersiz bir ok çıkıyor: {e.On}");
        }

        if (errors.Count > 0) return errors;

        // Bağlantılar tam; artık yolları dolaşabiliriz.
        var reachable = Reach(graph, starts[0].Id);
        errors.AddRange(graph.Nodes.Where(n => !reachable.Contains(n.Id))
            .Select(n => $"'{n.Name}' kutusuna hiçbir yoldan ulaşılmıyor."));
        if (!graph.Nodes.Any(n => reachable.Contains(n.Id) && n.Result == "approved"))
            errors.Add("Onaylandı sonucuna giden bir yol olmalı.");

        // Yalnızca koşullardan oluşan döngü motoru sonsuza kadar döndürür.
        foreach (var c in graph.Nodes.Where(n => n.Type == NodeTypes.Condition))
            if (Reach(graph, c.Id, onlyThroughConditions: true).Contains(c.Id))
                errors.Add($"'{c.Name}' koşulu, araya onay girmeden kendine dönüyor.");

        return errors;
    }

    private static HashSet<string> Reach(WorkflowGraph graph, string startId, bool onlyThroughConditions = false)
    {
        var seen = new HashSet<string>();
        if (!onlyThroughConditions) seen.Add(startId);
        var queue = new Queue<string>([startId]);
        while (queue.TryDequeue(out var id))
            foreach (var e in graph.Edges.Where(e => e.From == id))
                if ((!onlyThroughConditions || graph.Node(e.To).Type == NodeTypes.Condition) && seen.Add(e.To))
                    queue.Enqueue(e.To);
        return seen;
    }
}

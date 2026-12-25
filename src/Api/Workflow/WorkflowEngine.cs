using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SatinAlma.Data;
using SatinAlma.Domain;

namespace SatinAlma.Workflow;

/// <summary>
/// Onay motoru. Akışı bilmez, yalnızca çizimdeki okları takip eder.
/// Bir işlemdeki bütün değişiklikler tek SaveChanges ile, yani tek transaction'da yazılır.
/// </summary>
public class WorkflowEngine(AppDb db, ApproverRules approvers, TimeProvider clock)
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Kaydedilmiş belge için yayındaki son versiyonla süreç başlatır.</summary>
    public async Task<WorkflowInstance> StartAsync(DocumentType type, int documentId, int userId)
    {
        var definition = await db.Definitions
            .Where(d => d.DocumentType == type && d.Status == DefinitionStatus.Published)
            .OrderByDescending(d => d.Version)
            .FirstOrDefaultAsync() ?? throw new WorkflowException("Bu belge için yayınlanmış akış yok.");

        var graph = WorkflowGraph.Parse(definition.GraphJson);
        var start = graph.Nodes.Single(n => n.Type == NodeTypes.Start);
        var instance = new WorkflowInstance
        {
            Definition = definition,
            DocumentType = type,
            DocumentId = documentId,
            StartedById = userId,
            Status = InstanceStatus.InProgress,
            CurrentNodeId = start.Id
        };
        db.Instances.Add(instance);
        AddHistory(instance, start, "started", userId);

        // Onaycısı olmayan bir adım süreci yarıda kilitler; baştan söylemek daha iyi.
        var requesterId = await GetRequesterIdAsync(instance);
        foreach (var approval in graph.Nodes.Where(n => n.Type == NodeTypes.Approval))
            await approvers.ResolveAsync(approval, requesterId, userId);

        await EnterAsync(instance, graph, graph.Next(start, "next"));
        await SaveAsync(instance);
        return instance;
    }

    /// <summary>Onayla, reddet veya revize iste.</summary>
    public async Task<WorkflowInstance> DecideAsync(int taskId, int userId, Decision decision, string? note)
    {
        var task = await db.Tasks
            .Include(t => t.Candidates)
            .Include(t => t.Instance).ThenInclude(i => i.Definition)
            .FirstOrDefaultAsync(t => t.Id == taskId) ?? throw new WorkflowException("Görev bulunamadı.");

        if (task.CompletedAt is not null) throw new WorkflowException("Bu görev için zaten karar verilmiş.");
        if (task.Candidates.All(c => c.Id != userId)) throw new WorkflowException("Bu görev size atanmamış.");
        if (decision != Decision.Approve && string.IsNullOrWhiteSpace(note))
            throw new WorkflowException("Reddederken veya revize isterken açıklama zorunludur.");

        var instance = task.Instance;
        var graph = WorkflowGraph.Parse(instance.Definition.GraphJson);
        var node = graph.Node(task.NodeId);
        var outcome = decision.ToString().ToLowerInvariant(); // approve | reject | revise

        task.CompletedAt = Now;
        AddHistory(instance, node, outcome, userId, note);
        await EnterAsync(instance, graph, graph.Next(node, outcome));
        await SaveAsync(instance);
        return instance;
    }

    /// <summary>Belge sahibi revizeyi tamamlayıp tekrar gönderir. Çağıran, belgeyi önceden günceller.</summary>
    public async Task<WorkflowInstance> ResubmitAsync(int instanceId, int userId, string? note)
    {
        var instance = await db.Instances.Include(i => i.Definition)
            .FirstOrDefaultAsync(i => i.Id == instanceId) ?? throw new WorkflowException("Süreç bulunamadı.");
        EnsureEditable(instance, userId);

        var graph = WorkflowGraph.Parse(instance.Definition.GraphJson);
        var node = graph.Node(instance.CurrentNodeId);
        instance.Status = InstanceStatus.InProgress;
        instance.Round++;
        AddHistory(instance, node, "resubmit", userId, note);
        await EnterAsync(instance, graph, graph.Next(node, "resubmit"));
        await SaveAsync(instance);
        return instance;
    }

    /// <summary>Belge yalnızca revizedeyken ve yalnızca sahibi tarafından değiştirilebilir.</summary>
    public static void EnsureEditable(WorkflowInstance instance, int userId)
    {
        if (instance.Status != InstanceStatus.InRevision) throw new WorkflowException("Belge revizede değil, değiştirilemez.");
        if (instance.StartedById != userId) throw new WorkflowException("Belgeyi yalnızca açan kişi düzeltebilir.");
    }

    /// <summary>Bir kutuya girer. Koşulları hemen geçer; onay, revize veya bitişte durur.</summary>
    private async Task EnterAsync(WorkflowInstance instance, WorkflowGraph graph, GraphNode node)
    {
        while (node.Type == NodeTypes.Condition)
        {
            var fields = await GetFieldsAsync(instance);
            var result = ConditionEvaluator.Evaluate(node, fields);
            var actual = fields[node.Field!].ToString("N2", Turkish);
            var limit = node.Value!.Value.ToString("N2", Turkish);
            AddHistory(instance, node, "condition", null, $"{actual} {node.Op} {limit}: {(result ? "Evet" : "Hayır")}");
            node = graph.Next(node, result ? "true" : "false");
        }

        instance.CurrentNodeId = node.Id;
        switch (node.Type)
        {
            case NodeTypes.Approval:
                instance.Tasks.Add(new WorkflowTask
                {
                    NodeId = node.Id,
                    NodeName = node.Name,
                    Round = instance.Round,
                    CreatedAt = Now,
                    Candidates = await approvers.ResolveAsync(node, await GetRequesterIdAsync(instance), instance.StartedById)
                });
                break;
            case NodeTypes.Revision:
                instance.Status = InstanceStatus.InRevision;
                break;
            case NodeTypes.End:
                instance.Status = node.Result == "approved" ? InstanceStatus.Approved : InstanceStatus.Rejected;
                AddHistory(instance, node, "finished", null);
                await OnFinishedAsync(instance);
                break;
            default:
                throw new WorkflowException($"'{node.Name}' adımına girilemez.");
        }
    }

    // ---------- Motorun satın alma belgelerine dokunduğu yerler ----------

    private async Task<Dictionary<string, decimal>> GetFieldsAsync(WorkflowInstance i)
    {
        if (i.DocumentType == DocumentType.Request)
        {
            var r = (await db.Requests.FindAsync(i.DocumentId))!;
            return new() { ["amount"] = r.EstimatedAmount, ["quantity"] = r.Quantity };
        }
        var o = (await db.Offers.FindAsync(i.DocumentId))!;
        var request = (await db.Requests.FindAsync(o.RequestId))!;
        return new() { ["amount"] = o.Amount, ["quantity"] = request.Quantity };
    }

    private async Task<int> GetRequesterIdAsync(WorkflowInstance i)
    {
        var requestId = i.DocumentType == DocumentType.Request
            ? i.DocumentId
            : (await db.Offers.FindAsync(i.DocumentId))!.RequestId;
        return (await db.Requests.FindAsync(requestId))!.RequesterId;
    }

    /// <summary>Süreç bitince yapılacak iş: onaylanan teklif siparişe dönüşür.</summary>
    private async Task OnFinishedAsync(WorkflowInstance i)
    {
        if (i is not { DocumentType: DocumentType.Offer, Status: InstanceStatus.Approved }) return;
        var offer = (await db.Offers.FindAsync(i.DocumentId))!;
        db.Orders.Add(new PurchaseOrder { RequestId = offer.RequestId, OfferId = offer.Id, CreatedAt = Now });
    }

    private void AddHistory(WorkflowInstance i, GraphNode node, string action, int? userId, string? note = null) =>
        i.History.Add(new WorkflowHistory
        {
            NodeId = node.Id, NodeName = node.Name, Round = i.Round, Action = action,
            UserId = userId, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), At = Now
        });

    private async Task SaveAsync(WorkflowInstance instance)
    {
        instance.RowVersion++;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            throw new WorkflowException("Bu belge az önce başka biri tarafından işlendi. Sayfayı yenileyin.");
        }
    }
}

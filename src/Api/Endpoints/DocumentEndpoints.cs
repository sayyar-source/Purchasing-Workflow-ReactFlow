using Microsoft.EntityFrameworkCore;
using SatinAlma.Data;
using SatinAlma.Domain;
using SatinAlma.Workflow;

namespace SatinAlma.Endpoints;

public record RequestInput(string Item, int Quantity, decimal EstimatedAmount, string? Reason, string? Note = null)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Item)) throw new WorkflowException("Ürün adı boş olamaz.");
        if (Quantity <= 0) throw new WorkflowException("Miktar sıfırdan büyük olmalı.");
        if (EstimatedAmount <= 0) throw new WorkflowException("Tahmini tutar sıfırdan büyük olmalı.");
    }
}

public record OfferInput(int RequestId, string Supplier, decimal Amount, string? Description, string? Note = null)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Supplier)) throw new WorkflowException("Tedarikçi boş olamaz.");
        if (Amount <= 0) throw new WorkflowException("Teklif tutarı sıfırdan büyük olmalı.");
    }
}

public record DecisionInput(Decision Decision, string? Note);

public static class DocumentEndpoints
{
    public static void MapDocuments(this IEndpointRouteBuilder api)
    {
        api.MapGet("/users", (AppDb db) => db.Users.OrderBy(u => u.Id)
            .Select(u => new { u.Id, u.Name, u.Title, u.Role }).ToListAsync());

        // Seçili kullanıcının yapması gerekenler: onaylar ve kendisine dönen revizeler
        api.MapGet("/inbox", async (AppDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            var ids = await db.Instances
                .Where(i => i.Tasks.Any(t => t.CompletedAt == null && t.Candidates.Any(c => c.Id == me.Id))
                         || (i.Status == InstanceStatus.InRevision && i.StartedById == me.Id))
                .Select(i => i.Id).ToListAsync();
            return (await ListAsync(db, null)).Where(x => ids.Contains(x.InstanceId));
        });

        api.MapGet("/documents/{route}", (DocType route, AppDb db) => ListAsync(db, route));
        api.MapGet("/documents/{route}/{id:int}", DetailAsync);

        api.MapPost("/requests", async (RequestInput input, AppDb db, CurrentUser current, WorkflowEngine engine) =>
        {
            input.Validate();
            var me = await current.GetAsync();
            // Belge ve süreci birlikte oluşur; onaycı bulunamazsa ikisi de geri alınır.
            await using var tx = await db.Database.BeginTransactionAsync();
            var request = new PurchaseRequest
            {
                RequesterId = me.Id, Item = input.Item.Trim(), Quantity = input.Quantity,
                EstimatedAmount = input.EstimatedAmount, Reason = input.Reason, CreatedAt = DateTime.UtcNow
            };
            db.Requests.Add(request);
            await db.SaveChangesAsync();
            await engine.StartAsync(DocumentType.Request, request.Id, me.Id);
            await tx.CommitAsync();
            return new { request.Id };
        });

        api.MapPost("/offers", async (OfferInput input, AppDb db, CurrentUser current, WorkflowEngine engine) =>
        {
            input.Validate();
            var me = await current.GetAsync();
            if (me.Role != Role.PurchasingOfficer) throw new WorkflowException("Teklifi yalnızca satın alma uzmanı açabilir.");

            await using var tx = await db.Database.BeginTransactionAsync();
            if (!await CanReceiveOffer(db).AnyAsync(r => r.Id == input.RequestId))
                throw new WorkflowException("Bu talep onaylı değil ya da üzerinde açık veya onaylanmış bir teklif var.");
            var offer = new PurchaseOffer
            {
                RequestId = input.RequestId, CreatedById = me.Id, Supplier = input.Supplier.Trim(),
                Amount = input.Amount, Note = input.Description, CreatedAt = DateTime.UtcNow
            };
            db.Offers.Add(offer);
            await db.SaveChangesAsync();
            await engine.StartAsync(DocumentType.Offer, offer.Id, me.Id);
            await tx.CommitAsync();
            return new { offer.Id };
        });

        api.MapGet("/requests/awaiting-offer", (AppDb db) => CanReceiveOffer(db)
            .Select(r => new { r.Id, r.Item, r.Quantity, r.EstimatedAmount }).ToListAsync());

        api.MapPost("/tasks/{id:int}/decision", async (int id, DecisionInput input, CurrentUser current, WorkflowEngine engine) =>
        {
            var instance = await engine.DecideAsync(id, (await current.GetAsync()).Id, input.Decision, input.Note);
            return new { instance.Status };
        });

        // Düzelt ve tekrar gönder: belge ile süreç aynı SaveChanges'te yazılır.
        api.MapPost("/requests/{id:int}/resubmit", async (int id, RequestInput input, AppDb db, CurrentUser current, WorkflowEngine engine) =>
        {
            input.Validate();
            var me = await current.GetAsync();
            var instance = await FindInstanceAsync(db, DocumentType.Request, id);
            WorkflowEngine.EnsureEditable(instance, me.Id);
            var r = (await db.Requests.FindAsync(id))!;
            (r.Item, r.Quantity, r.EstimatedAmount, r.Reason) = (input.Item.Trim(), input.Quantity, input.EstimatedAmount, input.Reason);
            await engine.ResubmitAsync(instance.Id, me.Id, input.Note);
            return new { instance.Status };
        });

        api.MapPost("/offers/{id:int}/resubmit", async (int id, OfferInput input, AppDb db, CurrentUser current, WorkflowEngine engine) =>
        {
            input.Validate();
            var me = await current.GetAsync();
            var instance = await FindInstanceAsync(db, DocumentType.Offer, id);
            WorkflowEngine.EnsureEditable(instance, me.Id);
            var o = (await db.Offers.FindAsync(id))!;
            (o.Supplier, o.Amount, o.Note) = (input.Supplier.Trim(), input.Amount, input.Description);
            await engine.ResubmitAsync(instance.Id, me.Id, input.Note);
            return new { instance.Status };
        });
    }

    /// <summary>Onaylanmış ve üzerinde açık ya da onaylı teklif bulunmayan talepler.</summary>
    private static IQueryable<PurchaseRequest> CanReceiveOffer(AppDb db) => db.Requests.Where(r =>
        db.Instances.Any(i => i.DocumentType == DocumentType.Request && i.DocumentId == r.Id && i.Status == InstanceStatus.Approved) &&
        !db.Offers.Any(o => o.RequestId == r.Id &&
            db.Instances.Any(i => i.DocumentType == DocumentType.Offer && i.DocumentId == o.Id && i.Status != InstanceStatus.Rejected)));

    private static async Task<WorkflowInstance> FindInstanceAsync(AppDb db, DocumentType type, int id) =>
        await db.Instances.FirstOrDefaultAsync(i => i.DocumentType == type && i.DocumentId == id)
        ?? throw new WorkflowException("Belge bulunamadı.");

    public record DocumentRow(int InstanceId, DocumentType Type, int Id, string Title, string? Supplier, decimal Amount,
        string Owner, InstanceStatus Status, string CurrentStep, List<string> WaitingFor, int Round, DateTime CreatedAt);

    private static async Task<List<DocumentRow>> ListAsync(AppDb db, DocumentType? type)
    {
        var instances = await db.Instances.AsNoTracking().AsSplitQuery()
            .Include(i => i.Definition)
            .Include(i => i.Tasks.Where(t => t.CompletedAt == null)).ThenInclude(t => t.Candidates)
            .Where(i => type == null || i.DocumentType == type)
            .OrderByDescending(i => i.Id).ToListAsync();
        var requests = await db.Requests.AsNoTracking().Include(r => r.Requester).ToDictionaryAsync(r => r.Id);
        var offers = type == DocumentType.Request ? []
            : await db.Offers.AsNoTracking().Include(o => o.CreatedBy).ToDictionaryAsync(o => o.Id);

        return instances.Select(i =>
        {
            var offer = i.DocumentType == DocumentType.Offer ? offers[i.DocumentId] : null;
            var request = requests[offer?.RequestId ?? i.DocumentId];
            var step = WorkflowGraph.Parse(i.Definition.GraphJson).Node(i.CurrentNodeId).Name;
            var owner = offer?.CreatedBy ?? request.Requester;
            var waiting = i.Status == InstanceStatus.InRevision
                ? [owner.Name]
                : i.Tasks.SelectMany(t => t.Candidates).Select(c => c.Name).ToList();
            return new DocumentRow(i.Id, i.DocumentType, i.DocumentId, request.Item, offer?.Supplier,
                offer?.Amount ?? request.EstimatedAmount, owner.Name, i.Status, step, waiting, i.Round,
                offer?.CreatedAt ?? request.CreatedAt);
        }).ToList();
    }

    private static async Task<object> DetailAsync(DocType route, int id, AppDb db, CurrentUser current)
    {
        DocumentType type = route;
        var me = await current.GetAsync();
        var i = await db.Instances.AsNoTracking().AsSplitQuery()
            .Include(x => x.Definition)
            .Include(x => x.Tasks).ThenInclude(t => t.Candidates)
            .Include(x => x.History).ThenInclude(h => h.User)
            .FirstOrDefaultAsync(x => x.DocumentType == type && x.DocumentId == id)
            ?? throw new WorkflowException("Belge bulunamadı.");

        var offer = type == DocumentType.Offer ? await db.Offers.AsNoTracking().Include(o => o.CreatedBy).FirstAsync(o => o.Id == id) : null;
        var request = await db.Requests.AsNoTracking().Include(r => r.Requester).FirstAsync(r => r.Id == (offer != null ? offer.RequestId : id));
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => offer != null ? o.OfferId == offer.Id : o.RequestId == request.Id);
        var open = i.Tasks.FirstOrDefault(t => t.CompletedAt is null);

        return new
        {
            type,
            id,
            i.Status,
            i.Round,
            i.CurrentNodeId,
            definitionVersion = i.Definition.Version,
            graph = WorkflowGraph.Parse(i.Definition.GraphJson),
            request = new { request.Id, request.Item, request.Quantity, request.EstimatedAmount, request.Reason, requester = request.Requester.Name },
            offer = offer is null ? null : new { offer.Id, offer.Supplier, offer.Amount, description = offer.Note, createdBy = offer.CreatedBy.Name },
            orderId = order?.Id,
            waitingFor = open?.Candidates.Select(c => c.Name) ?? [],
            myTaskId = open?.Candidates.Any(c => c.Id == me.Id) == true ? open.Id : (int?)null,
            canResubmit = i.Status == InstanceStatus.InRevision && i.StartedById == me.Id,
            history = i.History.OrderBy(h => h.Id).Select(h => new { h.Id, h.Round, h.NodeId, h.NodeName, h.Action, user = h.User?.Name, h.Note, h.At })
        };
    }
}

using Microsoft.EntityFrameworkCore;
using SatinAlma.Domain;
using SatinAlma.Workflow;

namespace SatinAlma.Data;

/// <summary>Boş veritabanına deneme kullanıcılarını, iki hazır akışı ve iki örnek talebi ekler.</summary>
public static class Seed
{
    public const int Ayse = 1, Burak = 2, Mehmet = 3, Elif = 4, Can = 5, Murat = 6, Zeynep = 7, Deniz = 8;

    public static async Task RunAsync(AppDb db, WorkflowEngine engine, bool withSamples = true)
    {
        if (await db.Users.AnyAsync()) return;

        db.Users.AddRange(
            new User { Id = Zeynep, Name = "Zeynep Aydın", Title = "Genel Müdür", Role = Role.TopManager },
            new User { Id = Mehmet, Name = "Mehmet Kaya", Title = "Üretim Müdürü", Role = Role.Manager, ManagerId = Zeynep },
            new User { Id = Murat, Name = "Murat Şahin", Title = "Satın Alma Müdürü", Role = Role.PurchasingManager, ManagerId = Zeynep },
            new User { Id = Ayse, Name = "Ayşe Yılmaz", Title = "Üretim Mühendisi", Role = Role.Employee, ManagerId = Mehmet },
            new User { Id = Burak, Name = "Burak Demir", Title = "Bakım Teknisyeni", Role = Role.Employee, ManagerId = Mehmet },
            new User { Id = Elif, Name = "Elif Çelik", Title = "Satın Alma Uzmanı", Role = Role.PurchasingOfficer, ManagerId = Murat },
            new User { Id = Can, Name = "Can Arslan", Title = "Satın Alma Uzmanı", Role = Role.PurchasingOfficer, ManagerId = Murat },
            new User { Id = Deniz, Name = "Deniz Koç", Title = "Sistem Yöneticisi", Role = Role.Admin, ManagerId = Zeynep });

        db.Definitions.AddRange(
            Published(DocumentType.Request, RequestFlow()),
            Published(DocumentType.Offer, OfferFlow()));
        await db.SaveChangesAsync();
        if (!withSamples) return;

        // 1. talep: ilk onayı bekliyor
        var laptop = new PurchaseRequest
        {
            RequesterId = Ayse, Item = "Dizüstü bilgisayar", Quantity = 2, EstimatedAmount = 70000,
            Reason = "Yeni başlayan iki mühendis için", CreatedAt = DateTime.UtcNow
        };
        // 2. talep: bütün onayları almış, teklif bekliyor
        var pump = new PurchaseRequest
        {
            RequesterId = Burak, Item = "Hidrolik pompa", Quantity = 1, EstimatedAmount = 45000,
            Reason = "3. hattaki pompa arızalı", CreatedAt = DateTime.UtcNow
        };
        db.Requests.AddRange(laptop, pump);
        await db.SaveChangesAsync();

        await engine.StartAsync(DocumentType.Request, laptop.Id, Ayse);
        var instance = await engine.StartAsync(DocumentType.Request, pump.Id, Burak);
        foreach (var userId in new[] { Elif, Mehmet, Zeynep })
        {
            var task = instance.Tasks.Single(t => t.CompletedAt is null);
            await engine.DecideAsync(task.Id, userId, Decision.Approve, null);
        }
    }

    private static WorkflowDefinition Published(DocumentType type, WorkflowGraph graph) => new()
    {
        DocumentType = type, Version = 1, Status = DefinitionStatus.Published,
        GraphJson = graph.ToJson(), UpdatedAt = DateTime.UtcNow
    };

    /// <summary>Talep açma, talep onay, amir onay, üst yönetici onay.</summary>
    public static WorkflowGraph RequestFlow() => new(
        [
            new() { Id = "start", Type = "start", Name = "Talep açıldı", X = 0, Y = 208 },
            new() { Id = "talep", Type = "approval", Name = "Talep onay", Approver = "Role:PurchasingOfficer", X = 250, Y = 200 },
            new() { Id = "amir", Type = "approval", Name = "Amir onay", Approver = "RequesterManager", X = 560, Y = 200 },
            new() { Id = "ust", Type = "approval", Name = "Üst yönetici onay", Approver = "Role:TopManager", X = 870, Y = 200 },
            new() { Id = "revize", Type = "revision", Name = "Talep edende revize", X = 560, Y = 400 },
            new() { Id = "onaylandi", Type = "end", Name = "Onaylandı", Result = "approved", X = 1180, Y = 208 },
            new() { Id = "reddedildi", Type = "end", Name = "Reddedildi", Result = "rejected", X = 580, Y = 20 }
        ],
        [
            new("start", "next", "talep"),
            new("talep", "approve", "amir"), new("talep", "reject", "reddedildi"), new("talep", "revise", "revize"),
            new("amir", "approve", "ust"), new("amir", "reject", "reddedildi"), new("amir", "revise", "revize"),
            new("ust", "approve", "onaylandi"), new("ust", "reject", "reddedildi"), new("ust", "revise", "revize"),
            new("revize", "resubmit", "talep")
        ]);

    /// <summary>Teklif açma, teklif onay, fiyat limit kontrolü; limit aşılırsa ek üst yönetici onayı.</summary>
    public static WorkflowGraph OfferFlow() => new(
        [
            new() { Id = "start", Type = "start", Name = "Teklif açıldı", X = 0, Y = 208 },
            new() { Id = "teklif", Type = "approval", Name = "Teklif onay", Approver = "Role:PurchasingManager", X = 250, Y = 200 },
            new() { Id = "limit", Type = "condition", Name = "Fiyat limit kontrol", Field = "amount", Op = "<=", Value = 50000, X = 560, Y = 200 },
            new() { Id = "ust", Type = "approval", Name = "Üst yönetici onay", Approver = "Role:TopManager", X = 800, Y = 350 },
            new() { Id = "revize", Type = "revision", Name = "Teklif açanda revize", X = 430, Y = 560 },
            new() { Id = "siparis", Type = "end", Name = "Sipariş oluştu", Result = "approved", X = 1140, Y = 208 },
            new() { Id = "reddedildi", Type = "end", Name = "Reddedildi", Result = "rejected", X = 820, Y = 20 }
        ],
        [
            new("start", "next", "teklif"),
            new("teklif", "approve", "limit"), new("teklif", "reject", "reddedildi"), new("teklif", "revise", "revize"),
            new("limit", "true", "siparis"), new("limit", "false", "ust"),
            new("ust", "approve", "siparis"), new("ust", "reject", "reddedildi"), new("ust", "revise", "revize"),
            new("revize", "resubmit", "teklif")
        ]);
}

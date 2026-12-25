using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SatinAlma.Data;
using SatinAlma.Domain;
using SatinAlma.Workflow;
using Xunit;
using static SatinAlma.Data.Seed;

namespace Engine.Tests;

public sealed class EngineTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private AppDb _db = null!;
    private WorkflowEngine _engine = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        (_db, _engine) = NewScope();
        await _db.Database.EnsureCreatedAsync();
        await Seed.RunAsync(_db, _engine, withSamples: false);
    }

    public async Task DisposeAsync() { await _db.DisposeAsync(); await _connection.DisposeAsync(); }

    private (AppDb, WorkflowEngine) NewScope()
    {
        var db = new AppDb(new DbContextOptionsBuilder<AppDb>().UseSqlite(_connection).Options);
        return (db, new WorkflowEngine(db, new ApproverRules(db), TimeProvider.System));
    }

    private async Task<WorkflowInstance> StartRequest(int requesterId = Ayse)
    {
        var r = new PurchaseRequest { RequesterId = requesterId, Item = "Masa", Quantity = 1, EstimatedAmount = 1000 };
        _db.Requests.Add(r);
        await _db.SaveChangesAsync();
        return await _engine.StartAsync(DocumentType.Request, r.Id, requesterId);
    }

    private async Task<WorkflowInstance> StartOffer(decimal amount)
    {
        var request = await StartRequest();
        await Decide(request, Elif); await Decide(request, Mehmet); await Decide(request, Zeynep);
        var o = new PurchaseOffer { RequestId = request.DocumentId, CreatedById = Elif, Supplier = "ABC", Amount = amount };
        _db.Offers.Add(o);
        await _db.SaveChangesAsync();
        return await _engine.StartAsync(DocumentType.Offer, o.Id, Elif);
    }

    private static WorkflowTask Open(WorkflowInstance i) => i.Tasks.Single(t => t.CompletedAt is null);

    private Task Decide(WorkflowInstance i, int userId, Decision d = Decision.Approve, string? note = null) =>
        _engine.DecideAsync(Open(i).Id, userId, d, note);

    [Fact]
    public async Task Talep_uc_onaydan_sonra_onaylanir()
    {
        var i = await StartRequest();
        await Decide(i, Can);
        Assert.Equal("amir", i.CurrentNodeId);
        await Decide(i, Mehmet);
        Assert.Equal("ust", i.CurrentNodeId);
        await Decide(i, Zeynep);
        Assert.Equal(InstanceStatus.Approved, i.Status);
        Assert.DoesNotContain(i.Tasks, t => t.CompletedAt is null);
    }

    [Fact]
    public async Task Red_sureci_bitirir()
    {
        var i = await StartRequest();
        await Decide(i, Elif, Decision.Reject, "Stokta var");
        Assert.Equal(InstanceStatus.Rejected, i.Status);
        await Assert.ThrowsAsync<WorkflowException>(() => _engine.ResubmitAsync(i.Id, Ayse, null));
    }

    [Theory]
    [InlineData(Decision.Reject)]
    [InlineData(Decision.Revise)]
    public async Task Red_ve_revize_aciklamasiz_olmaz(Decision d)
    {
        var i = await StartRequest();
        await Assert.ThrowsAsync<WorkflowException>(() => Decide(i, Elif, d, " "));
        Assert.Equal("talep", i.CurrentNodeId);
    }

    [Fact]
    public async Task Revizeden_sonra_onaylar_bastan_baslar()
    {
        var i = await StartRequest();
        await Decide(i, Elif);
        await Decide(i, Mehmet, Decision.Revise, "Miktar fazla");
        Assert.Equal(InstanceStatus.InRevision, i.Status);
        await Assert.ThrowsAsync<WorkflowException>(() => _engine.ResubmitAsync(i.Id, Burak, null)); // sahibi değil

        await _engine.ResubmitAsync(i.Id, Ayse, "Düzeltildi");
        Assert.Equal((InstanceStatus.InProgress, "talep", 2), (i.Status, i.CurrentNodeId, i.Round));
    }

    [Fact]
    public async Task Atanmamis_kisi_karar_veremez()
    {
        var i = await StartRequest();
        await Assert.ThrowsAsync<WorkflowException>(() => Decide(i, Zeynep));
        await Assert.ThrowsAsync<WorkflowException>(() => Decide(i, Ayse));
    }

    [Fact]
    public async Task Kisi_kendi_talebini_onaylayamaz()
    {
        var i = await StartRequest(Elif);
        Assert.Equal(Can, Assert.Single(Open(i).Candidates).Id);
    }

    [Fact]
    public async Task Onaycisi_bulunamayan_belge_bastan_reddedilir()
    {
        var e = await Assert.ThrowsAsync<WorkflowException>(() => StartRequest(Zeynep)); // amiri yok
        Assert.Contains("Amir onay", e.Message);
    }

    [Theory]
    [InlineData(49999.99, true)]
    [InlineData(50000, true)]
    [InlineData(50000.01, false)]
    public async Task Fiyat_limiti(decimal amount, bool withinLimit)
    {
        var i = await StartOffer(amount);
        await Decide(i, Murat);
        if (!withinLimit)
        {
            Assert.Equal("ust", i.CurrentNodeId);
            Assert.False(await _db.Orders.AnyAsync());
            await Decide(i, Zeynep);
        }
        Assert.Equal(InstanceStatus.Approved, i.Status);
        Assert.Equal(i.DocumentId, (await _db.Orders.SingleAsync()).OfferId);
    }

    [Fact]
    public async Task Ayni_anda_iki_karardan_yalnizca_ilki_gecer()
    {
        var i = await StartRequest();
        var taskId = Open(i).Id;
        var (db2, engine2) = NewScope();
        await using var _ = db2;
        // İkinci kişi görevi ilk karardan önce okumuş olsun
        await db2.Tasks.Include(t => t.Candidates).Include(t => t.Instance).ThenInclude(x => x.Definition).SingleAsync(t => t.Id == taskId);

        await _engine.DecideAsync(taskId, Elif, Decision.Approve, null);
        await Assert.ThrowsAsync<WorkflowException>(() => engine2.DecideAsync(taskId, Can, Decision.Reject, "Hayır"));

        var (db3, _) = NewScope();
        await using var __ = db3;
        Assert.Equal("amir", (await db3.Instances.SingleAsync()).CurrentNodeId);
        Assert.False(await db3.History.AnyAsync(h => h.Action == "reject"));
    }

    [Fact]
    public async Task Baslamis_surec_eski_versiyonla_biter()
    {
        var old = await StartRequest();
        // v2: amir onayı kaldırılmış
        var g = RequestFlow();
        var v2 = new WorkflowGraph(
            g.Nodes.Where(n => n.Id != "amir").ToList(),
            [.. g.Edges.Where(e => e.From != "amir" && e.To != "amir"), new("talep", "approve", "ust")]);
        Assert.Empty(GraphValidator.Validate(v2, DocumentType.Request));
        _db.Definitions.Add(new WorkflowDefinition { DocumentType = DocumentType.Request, Version = 2, Status = DefinitionStatus.Published, GraphJson = v2.ToJson() });
        await _db.SaveChangesAsync();

        var fresh = await StartRequest();
        await Decide(old, Elif);
        await Decide(fresh, Elif);
        Assert.Equal("amir", old.CurrentNodeId);
        Assert.Equal("ust", fresh.CurrentNodeId);
    }

    [Fact]
    public void Hazir_akislar_gecerli()
    {
        Assert.Empty(GraphValidator.Validate(RequestFlow(), DocumentType.Request));
        Assert.Empty(GraphValidator.Validate(OfferFlow(), DocumentType.Offer));
    }

    [Fact]
    public void Eksik_ok_ve_onaycisiz_adim_yakalanir()
    {
        var g = OfferFlow();
        var broken = new WorkflowGraph(
            g.Nodes.Select(n => n.Id == "ust" ? n with { Approver = null } : n).ToList(),
            g.Edges.Where(e => e.On != "true").ToList());
        var errors = GraphValidator.Validate(broken, DocumentType.Offer);
        Assert.Contains(errors, e => e.Contains("'Evet' oku"));
        Assert.Contains(errors, e => e.Contains("onaycı seçilmemiş"));
    }

    [Fact]
    public void Kosul_dongusu_yakalanir()
    {
        var g = OfferFlow();
        var loop = new WorkflowGraph(g.Nodes, g.Edges.Select(e => e.From == "limit" && e.On == "false" ? e with { To = "limit" } : e).ToList());
        Assert.Contains(GraphValidator.Validate(loop, DocumentType.Offer), e => e.Contains("kendine dönüyor"));
    }
}

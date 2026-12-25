using Microsoft.EntityFrameworkCore;
using SatinAlma.Data;
using SatinAlma.Domain;
using SatinAlma.Workflow;

namespace SatinAlma.Endpoints;

/// <summary>Sürükle-bırak tasarımcının API'si.</summary>
public static class DesignerEndpoints
{
    public static void MapDesigner(this IEndpointRouteBuilder api)
    {
        // Taslak varsa taslağı, yoksa yayındaki son versiyonu getirir.
        api.MapGet("/designer/{route}", async (DocType route, AppDb db) =>
        {
            DocumentType type = route;
            var all = await db.Definitions.AsNoTracking().Where(d => d.DocumentType == type).OrderByDescending(d => d.Version).ToListAsync();
            var draft = all.FirstOrDefault(d => d.Status == DefinitionStatus.Draft);
            var published = all.First(d => d.Status == DefinitionStatus.Published);
            return new
            {
                publishedVersion = published.Version,
                hasDraft = draft is not null,
                graph = WorkflowGraph.Parse((draft ?? published).GraphJson)
            };
        });

        api.MapPost("/designer/{route}/validate", (DocType route, WorkflowGraph graph) => GraphValidator.Validate(graph, route));

        api.MapPut("/designer/{route}/draft", async (DocType route, WorkflowGraph graph, AppDb db, CurrentUser current) =>
        {
            DocumentType type = route;
            await EnsureAdminAsync(current);
            var draft = await FindDraftAsync(db, type);
            if (draft is null)
                db.Definitions.Add(draft = new WorkflowDefinition { DocumentType = type, Status = DefinitionStatus.Draft, GraphJson = "" });
            draft.GraphJson = graph.ToJson();
            draft.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });

        api.MapDelete("/designer/{route}/draft", async (DocType route, AppDb db, CurrentUser current) =>
        {
            DocumentType type = route;
            await EnsureAdminAsync(current);
            if (await FindDraftAsync(db, type) is { } draft) db.Definitions.Remove(draft);
            await db.SaveChangesAsync();
        });

        // Yayınlamak yeni bir versiyon ekler. Başlamış süreçler eski versiyonla devam eder.
        api.MapPost("/designer/{route}/publish", async (DocType route, WorkflowGraph graph, AppDb db, CurrentUser current) =>
        {
            DocumentType type = route;
            await EnsureAdminAsync(current);
            var errors = GraphValidator.Validate(graph, type);
            if (errors.Count > 0) return Results.BadRequest(new { message = "Akış yayınlanamadı.", errors });

            var version = await db.Definitions.Where(d => d.DocumentType == type).MaxAsync(d => d.Version) + 1;
            db.Definitions.Add(new WorkflowDefinition
            {
                DocumentType = type, Version = version, Status = DefinitionStatus.Published,
                GraphJson = graph.ToJson(), UpdatedAt = DateTime.UtcNow
            });
            if (await FindDraftAsync(db, type) is { } draft) db.Definitions.Remove(draft);
            await db.SaveChangesAsync();
            return Results.Ok(new { version });
        });
    }

    private static Task<WorkflowDefinition?> FindDraftAsync(AppDb db, DocumentType type) =>
        db.Definitions.FirstOrDefaultAsync(d => d.DocumentType == type && d.Status == DefinitionStatus.Draft);

    private static async Task EnsureAdminAsync(CurrentUser current)
    {
        if ((await current.GetAsync()).Role != Role.Admin)
            throw new WorkflowException("Akışı yalnızca sistem yöneticisi değiştirebilir.");
    }
}

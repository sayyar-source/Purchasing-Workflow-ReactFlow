using Microsoft.EntityFrameworkCore;
using SatinAlma.Data;
using SatinAlma.Domain;

namespace SatinAlma.Workflow;

/// <summary>"Kim onaylayacak?" sorusunun cevabı. Yeni bir kural eklemek için burası yeterli.</summary>
public class ApproverRules(AppDb db)
{
    public const string RequesterManager = "RequesterManager";
    private const string RolePrefix = "Role:";

    public static bool IsKnown(string? rule) =>
        rule == RequesterManager ||
        (rule?.StartsWith(RolePrefix) == true && Enum.TryParse<Role>(rule[RolePrefix.Length..], out _));

    /// <param name="requesterId">Talebi açan kişi (amir buna göre bulunur)</param>
    /// <param name="starterId">Bu süreci başlatan kişi: kendi belgesini onaylayamaz</param>
    public async Task<List<User>> ResolveAsync(GraphNode node, int requesterId, int starterId)
    {
        IQueryable<User> query;
        if (node.Approver == RequesterManager)
        {
            var managerId = (await db.Users.FindAsync(requesterId))?.ManagerId;
            query = db.Users.Where(u => u.Id == managerId);
        }
        else
        {
            var role = Enum.Parse<Role>(node.Approver![RolePrefix.Length..]);
            query = db.Users.Where(u => u.Role == role);
        }

        var users = await query.Where(u => u.Id != starterId && u.Id != requesterId).ToListAsync();
        return users.Count > 0
            ? users
            : throw new WorkflowException($"'{node.Name}' adımı için onaycı bulunamadı. Kişi kendi belgesini onaylayamaz.");
    }
}

public static class ConditionEvaluator
{
    /// <summary>Tasarımcıda seçilebilen alanlar.</summary>
    public static readonly Dictionary<DocumentType, string[]> Fields = new()
    {
        [DocumentType.Request] = ["amount", "quantity"],
        [DocumentType.Offer] = ["amount", "quantity"]
    };

    public static readonly string[] Ops = ["<=", "<", ">=", ">", "="];

    public static bool Evaluate(GraphNode node, IReadOnlyDictionary<string, decimal> fields)
    {
        var actual = fields[node.Field!];
        var limit = node.Value!.Value;
        return node.Op switch
        {
            "<=" => actual <= limit,
            "<" => actual < limit,
            ">=" => actual >= limit,
            ">" => actual > limit,
            "=" => actual == limit,
            _ => throw new WorkflowException($"Bilinmeyen karşılaştırma: {node.Op}")
        };
    }
}

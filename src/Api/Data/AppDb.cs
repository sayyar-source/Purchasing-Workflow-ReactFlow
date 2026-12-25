using Microsoft.EntityFrameworkCore;
using SatinAlma.Domain;

namespace SatinAlma.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<PurchaseRequest> Requests => Set<PurchaseRequest>();
    public DbSet<PurchaseOffer> Offers => Set<PurchaseOffer>();
    public DbSet<PurchaseOrder> Orders => Set<PurchaseOrder>();
    public DbSet<WorkflowDefinition> Definitions => Set<WorkflowDefinition>();
    public DbSet<WorkflowInstance> Instances => Set<WorkflowInstance>();
    public DbSet<WorkflowTask> Tasks => Set<WorkflowTask>();
    public DbSet<WorkflowHistory> History => Set<WorkflowHistory>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().Property(x => x.Id).ValueGeneratedNever(); // deneme kullanıcılarının numarası sabit
        b.Entity<User>().HasOne<User>().WithMany().HasForeignKey(x => x.ManagerId);
        b.Entity<PurchaseRequest>().HasOne(x => x.Requester).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.Entity<PurchaseRequest>().Property(x => x.EstimatedAmount).HasPrecision(18, 2);
        b.Entity<PurchaseOffer>().HasOne(x => x.CreatedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.Entity<PurchaseOffer>().Property(x => x.Amount).HasPrecision(18, 2);
        b.Entity<PurchaseOrder>().HasIndex(x => x.RequestId).IsUnique(); // bir talebe tek sipariş

        b.Entity<WorkflowDefinition>().HasIndex(x => new { x.DocumentType, x.Version }).IsUnique();
        b.Entity<WorkflowInstance>().HasIndex(x => new { x.DocumentType, x.DocumentId }).IsUnique();
        b.Entity<WorkflowInstance>().Property(x => x.RowVersion).IsConcurrencyToken();
        b.Entity<WorkflowTask>().HasMany(x => x.Candidates).WithMany().UsingEntity("WorkflowTaskCandidates");
        b.Entity<WorkflowHistory>().HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}

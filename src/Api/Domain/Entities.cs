namespace SatinAlma.Domain;

public enum Role { Employee, Manager, PurchasingOfficer, PurchasingManager, TopManager, Admin }

public class User
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Title { get; set; }
    public Role Role { get; set; }
    public int? ManagerId { get; set; }
}

// ---------- Satın alma belgeleri ----------

public class PurchaseRequest
{
    public int Id { get; set; }
    public int RequesterId { get; set; }
    public User Requester { get; set; } = null!;
    public required string Item { get; set; }
    public int Quantity { get; set; }
    public decimal EstimatedAmount { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PurchaseOffer
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public PurchaseRequest Request { get; set; } = null!;
    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public required string Supplier { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PurchaseOrder
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public int OfferId { get; set; }
    public DateTime CreatedAt { get; set; }
}

// ---------- Akış tabloları ----------

public enum DocumentType { Request, Offer }
public enum DefinitionStatus { Draft, Published }
public enum InstanceStatus { InProgress, InRevision, Approved, Rejected }
public enum Decision { Approve, Reject, Revise }

/// <summary>Tasarımcıda çizilen akış. Her yayın yeni bir versiyondur, yayınlanan satır bir daha değişmez.</summary>
public class WorkflowDefinition
{
    public int Id { get; set; }
    public DocumentType DocumentType { get; set; }
    /// <summary>Taslakta 0, yayınlananlarda 1, 2, 3...</summary>
    public int Version { get; set; }
    public DefinitionStatus Status { get; set; }
    public required string GraphJson { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Bir belgenin çalışan süreci. Hangi versiyonla başladıysa onunla biter.</summary>
public class WorkflowInstance
{
    public int Id { get; set; }
    public int DefinitionId { get; set; }
    public WorkflowDefinition Definition { get; set; } = null!;
    public DocumentType DocumentType { get; set; }
    public int DocumentId { get; set; }
    public int StartedById { get; set; }
    public InstanceStatus Status { get; set; }
    public required string CurrentNodeId { get; set; }
    /// <summary>Kaçıncı tur: her revizeden sonra bir artar.</summary>
    public int Round { get; set; } = 1;
    /// <summary>Aynı anda iki karar verilirse ikincisi bu sayede reddedilir.</summary>
    public int RowVersion { get; set; }
    public List<WorkflowTask> Tasks { get; set; } = [];
    public List<WorkflowHistory> History { get; set; } = [];
}

/// <summary>Bekleyen onay. Birden çok aday varsa ilk karar veren görevi kapatır.</summary>
public class WorkflowTask
{
    public int Id { get; set; }
    public int InstanceId { get; set; }
    public WorkflowInstance Instance { get; set; } = null!;
    public required string NodeId { get; set; }
    public required string NodeName { get; set; }
    public int Round { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public List<User> Candidates { get; set; } = [];
}

public class WorkflowHistory
{
    public int Id { get; set; }
    public int InstanceId { get; set; }
    public int Round { get; set; }
    public required string NodeId { get; set; }
    public required string NodeName { get; set; }
    /// <summary>started, approve, reject, revise, resubmit, condition, finished</summary>
    public required string Action { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    public string? Note { get; set; }
    public DateTime At { get; set; }
}

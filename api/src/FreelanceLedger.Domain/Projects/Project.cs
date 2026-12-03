using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Projects;

public enum BillingType { Fixed, Hourly, Retainer }

public enum ProjectStatus { Planned, Active, OnHold, Completed, Cancelled }

public class Project : SoftDeletableEntity
{
    public Guid ClientId { get; set; }
    public required string Title { get; set; }
    public BillingType BillingType { get; set; }
    public decimal TotalAmount { get; set; }
    public ProjectStatus Status { get; set; }
    public DateOnly? Deadline { get; set; }
    public List<Milestone> Milestones { get; set; } = [];
}

public class Milestone : SoftDeletableEntity
{
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public decimal Amount { get; set; }
    public DateOnly? DueDate { get; set; }
    public int Position { get; set; }
}

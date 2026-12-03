using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Clients;

public class Client : SoftDeletableEntity
{
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public decimal? DefaultRate { get; set; }
}

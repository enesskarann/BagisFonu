namespace bagischamp.Models;

public class Campaign
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal TargetAmount { get; set; }
    public decimal CurrentAmount { get; set; }

    public string CategoryName { get; set; } = string.Empty;

    public int CityId { get; set; }
    public City? City { get; set; }

    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAt { get; set; }

    public List<Donation> Donations { get; set; } = new();
}

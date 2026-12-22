namespace bagischamp.Models;

public class Donation
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public string DonorName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Message { get; set; }
    public DateTime DonationDate { get; set; } = DateTime.Now;
    public bool IsApproved { get; set; } = false;
    public string ApprovalStatus { get; set; } = "Pending"; // Pending / Approved / Rejected

    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAt { get; set; }

    public List<DonationDocument> Documents { get; set; } = new();
}

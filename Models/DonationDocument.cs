namespace bagischamp.Models;

public class DonationDocument
{
    public int Id { get; set; }

    public int DonationId { get; set; }
    public Donation? Donation { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public string OriginalFileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

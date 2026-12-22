namespace bagischamp.Models;

public class CampaignFilterModel
{
    public string? Search { get; set; }
    public int? CityId { get; set; }
    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
}

public class DonationFilterModel
{
    public string? Search { get; set; }
    public int? CityId { get; set; }
    public string? ApprovalStatus { get; set; }
    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
}

public class DashboardViewModel
{
    public string UserFullName { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }

    // Canlı İstatistik Kartları (Yalnızca IsDeleted == false kayıtlar)
    public int ActiveCampaignCount { get; set; }
    public decimal TotalApprovedDonationAmount { get; set; }
    public int ApprovedDonationCount { get; set; }
    public int PendingDonationCount { get; set; }
    public int RejectedDonationCount { get; set; }
    public int TotalUsersCount { get; set; }
    public int PendingUsersCount { get; set; }
    public int CategoryCount { get; set; }
    public int CityCount { get; set; }
    public int DeletedRecordsCount { get; set; }
    public int UploadedDocumentCount { get; set; }

    // Üye özel istatistikler
    public decimal UserApprovedDonationTotal { get; set; }
    public int UserPendingDonationCount { get; set; }
    public int UserApprovedDonationCount { get; set; }
    public int UserRejectedDonationCount { get; set; }
    public int UserDocumentCount { get; set; }

    // Son 5 kayıt
    public List<Campaign> RecentCampaigns { get; set; } = new();
    public List<Donation> RecentDonations { get; set; } = new();

    // User/Index için dinamik filtrelenmiş kampanyalar
    public CampaignFilterModel CampaignFilter { get; set; } = new();
    public List<Campaign> Campaigns { get; set; } = new();
    public List<Campaign> AllActiveCampaigns { get; set; } = new();
}

public class TrashViewModel
{
    public List<Campaign> DeletedCampaigns { get; set; } = new();
    public List<Donation> DeletedDonations { get; set; } = new();
}

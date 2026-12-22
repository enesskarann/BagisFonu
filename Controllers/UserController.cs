using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using bagischamp.Data;
using bagischamp.Models;

namespace bagischamp.Controllers;

public class UserController : Controller
{
    private static readonly string[] AllowedExtensions = { ".pdf", ".docx", ".xlsx", ".jpg", ".png" };
    private const long MaxDocumentSizeBytes = 5 * 1024 * 1024; // 5 MB

    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _env;

    public UserController(AppDbContext context, IWebHostEnvironment env)
    {
        _context = context;
        _env = env;
    }

    private User? GetApprovedCurrentUser()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        if (!userId.HasValue)
            return null;

        var user = _context.Users
            .Include(u => u.Role)
            .FirstOrDefault(u => u.Id == userId.Value);

        if (user == null)
        {
            HttpContext.Session.Clear();
            return null;
        }

        if (!user.IsApproved)
        {
            HttpContext.Session.Clear();
            TempData["Hata"] = "Admin onayı bekleniyor.";
            return null;
        }

        return user;
    }

    private IQueryable<Campaign> BuildCampaignsQuery(CampaignFilterModel filter)
    {
        IQueryable<Campaign> query = _context.Campaigns
            .Include(c => c.City)
            .Where(c => !c.IsDeleted);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLower();
            query = query.Where(c =>
                c.Title.ToLower().Contains(term) ||
                c.CategoryName.ToLower().Contains(term) ||
                c.Description.ToLower().Contains(term));
        }

        if (filter.CityId.HasValue && filter.CityId.Value > 0)
        {
            query = query.Where(c => c.CityId == filter.CityId.Value);
        }

        if (filter.MinAmount.HasValue)
        {
            query = query.Where(c => c.TargetAmount >= filter.MinAmount.Value);
        }

        if (filter.MaxAmount.HasValue)
        {
            query = query.Where(c => c.TargetAmount <= filter.MaxAmount.Value);
        }

        return query;
    }

    private void PopulateCityDropdown(int? cityId = null)
    {
        var trComparer = StringComparer.Create(new CultureInfo("tr-TR"), ignoreCase: true);
        var cities = _context.Cities.ToList()
            .OrderBy(c => c.CityName, trComparer)
            .ToList();
        ViewBag.Cities = new SelectList(cities, "Id", "CityName", cityId);
    }

    private static string GetContentType(string fileName)
    {
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".jpg" => "image/jpeg",
            ".png" => "image/png",
            _ => "application/octet-stream"
        };
    }

    // ÜYE DASHBOARD VE DİNAMİK KAMPANYA FİLTRELEME
    public IActionResult Index([FromQuery] CampaignFilterModel filter)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var filteredCampaigns = BuildCampaignsQuery(filter)
            .OrderByDescending(c => c.Id)
            .ToList();

        var allActiveCampaigns = _context.Campaigns
            .Include(c => c.City)
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.Id)
            .ToList();

        var activeDonations = _context.Donations.Where(d => !d.IsDeleted);
        var myActiveDonations = activeDonations.Where(d => d.UserId == user.Id);

        var model = new DashboardViewModel
        {
            UserFullName = user.FullName,
            IsAdmin = false,
            ActiveCampaignCount = allActiveCampaigns.Count,
            TotalApprovedDonationAmount = (decimal)(activeDonations.Where(d => d.ApprovalStatus == "Approved" || d.IsApproved).Sum(d => (double?)d.Amount) ?? 0.0),
            ApprovedDonationCount = activeDonations.Count(d => d.ApprovalStatus == "Approved" || d.IsApproved),
            PendingDonationCount = activeDonations.Count(d => d.ApprovalStatus == "Pending" && !d.IsApproved),
            CategoryCount = allActiveCampaigns
                .Where(c => !string.IsNullOrWhiteSpace(c.CategoryName))
                .Select(c => c.CategoryName.Trim())
                .Distinct()
                .Count(),
            CityCount = _context.Cities.Count(),
            UserApprovedDonationTotal = (decimal)(myActiveDonations.Where(d => d.ApprovalStatus == "Approved" || d.IsApproved).Sum(d => (double?)d.Amount) ?? 0.0),
            UserApprovedDonationCount = myActiveDonations.Count(d => d.ApprovalStatus == "Approved" || d.IsApproved),
            UserPendingDonationCount = myActiveDonations.Count(d => d.ApprovalStatus == "Pending" && !d.IsApproved),
            UserRejectedDonationCount = myActiveDonations.Count(d => d.ApprovalStatus == "Rejected"),
            UserDocumentCount = _context.DonationDocuments.Count(dd => dd.UserId == user.Id && dd.Donation != null && !dd.Donation.IsDeleted),
            RecentCampaigns = allActiveCampaigns.Take(5).ToList(),
            RecentDonations = myActiveDonations
                .Include(d => d.Campaign)
                .Include(d => d.Documents)
                .OrderByDescending(d => d.DonationDate)
                .Take(5)
                .ToList(),
            CampaignFilter = filter,
            Campaigns = filteredCampaigns,
            AllActiveCampaigns = allActiveCampaigns
        };

        PopulateCityDropdown(filter.CityId);
        return View(model);
    }

    // KAMPANYA DETAY SAYFASI
    public IActionResult Details(int id)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var campaign = _context.Campaigns
            .Include(c => c.City)
            .FirstOrDefault(c => c.Id == id);

        if (campaign == null || campaign.IsDeleted)
            return NotFound();

        ViewBag.ApprovedDonationCount = _context.Donations
            .Count(d => d.CampaignId == id && !d.IsDeleted && (d.ApprovalStatus == "Approved" || d.IsApproved));

        return View(campaign);
    }

    // KAMPANYAYA BAĞIŞ YAPMA SAYFASI
    public IActionResult Donate(int? id)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        Campaign? selectedCampaign = null;
        if (id.HasValue)
        {
            selectedCampaign = _context.Campaigns
                .Include(c => c.City)
                .FirstOrDefault(c => c.Id == id.Value);

            if (selectedCampaign == null || selectedCampaign.IsDeleted)
                return NotFound();
        }

        var kampanyalar = _context.Campaigns
            .Include(c => c.City)
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.Id)
            .ToList();

        ViewBag.Campaigns = new SelectList(kampanyalar, "Id", "Title", id);
        ViewBag.SelectedCampaign = selectedCampaign;
        ViewBag.UserFullName = user.FullName;

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Donate(int campaignId, decimal amount, string? message)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        if (campaignId <= 0 || amount <= 0)
        {
            TempData["Hata"] = "Lütfen geçerli bir kampanya ve 0'dan büyük bir bağış tutarı girin.";
            return RedirectToAction("Donate", new { id = campaignId > 0 ? campaignId : (int?)null });
        }

        var kampanya = _context.Campaigns.FirstOrDefault(c => c.Id == campaignId);
        if (kampanya == null || kampanya.IsDeleted)
            return NotFound();

        var donation = new Donation
        {
            CampaignId = kampanya.Id,
            UserId = user.Id,
            DonorName = user.FullName,
            Amount = amount,
            Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim(),
            DonationDate = DateTime.Now,
            IsApproved = false,
            ApprovalStatus = "Pending",
            IsDeleted = false
        };

        _context.Donations.Add(donation);
        _context.SaveChanges();

        TempData["Basarili"] = "Bağışınız alındı, admin onayı bekleniyor. Onaylandıktan sonra kampanya tutarına eklenecektir.";
        return RedirectToAction("MyDonations");
    }

    // KENDİ BAĞIŞ GEÇMİŞİM
    public IActionResult MyDonations()
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var bagislar = _context.Donations
            .Include(d => d.Campaign)
                .ThenInclude(c => c!.City)
            .Include(d => d.Documents)
            .Where(d => d.UserId == user.Id && !d.IsDeleted)
            .OrderBy(d => d.ApprovalStatus == "Pending" ? 0 : d.ApprovalStatus == "Approved" ? 1 : 2)
            .ThenByDescending(d => d.DonationDate)
            .ToList();

        ViewBag.TotalDonated = bagislar.Where(d => d.ApprovalStatus == "Approved" || d.IsApproved).Sum(d => d.Amount);
        ViewBag.PendingTotal = bagislar.Where(d => d.ApprovalStatus == "Pending" && !d.IsApproved).Sum(d => d.Amount);
        ViewBag.RejectedTotal = bagislar.Where(d => d.ApprovalStatus == "Rejected").Sum(d => d.Amount);
        return View(bagislar);
    }

    // ONAY SONRASI BELGE / DEKONT YÜKLEME
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UploadDocument(int donationId, IFormFile? document)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        // Sunucu tarafında veritabanından bağışın varlığını, silinmemiş olduğunu, sahipliğini ve onay durumunu doğrula
        var donation = _context.Donations.FirstOrDefault(d => d.Id == donationId);
        if (donation == null || donation.IsDeleted)
            return NotFound();

        if (donation.UserId != user.Id)
        {
            TempData["Hata"] = "Yalnızca kendi bağış kayıtlarınıza belge yükleyebilirsiniz.";
            return RedirectToAction("MyDonations");
        }

        if (donation.ApprovalStatus != "Approved" || !donation.IsApproved)
        {
            TempData["Hata"] = "Belge/dekont yükleme işlemi yalnızca admin tarafından onaylanmış bağışlar için yapılabilir.";
            return RedirectToAction("MyDonations");
        }

        if (document == null || document.Length == 0)
        {
            TempData["Hata"] = "Lütfen yüklemek için geçerli bir dosya seçin.";
            return RedirectToAction("MyDonations");
        }

        if (document.Length > MaxDocumentSizeBytes)
        {
            TempData["Hata"] = "Dosya boyutu maksimum 5 MB olabilir.";
            return RedirectToAction("MyDonations");
        }

        var extension = Path.GetExtension(document.FileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(extension) || !AllowedExtensions.Contains(extension))
        {
            TempData["Hata"] = "Yalnızca .pdf, .docx, .xlsx, .jpg ve .png uzantılı dosyalara izin verilir.";
            return RedirectToAction("MyDonations");
        }

        var uploadsDir = Path.Combine(_env.WebRootPath, "Uploads", "Documents");
        Directory.CreateDirectory(uploadsDir);

        var uniqueFileName = $"{Guid.NewGuid()}{extension}";
        var physicalPath = Path.Combine(uploadsDir, uniqueFileName);

        using (var stream = new FileStream(physicalPath, FileMode.Create))
        {
            document.CopyTo(stream);
        }

        var safeOriginalName = Path.GetFileName(document.FileName);
        var docEntity = new DonationDocument
        {
            DonationId = donation.Id,
            UserId = user.Id,
            OriginalFileName = safeOriginalName,
            FilePath = $"/Uploads/Documents/{uniqueFileName}",
            UploadedAt = DateTime.Now
        };

        _context.DonationDocuments.Add(docEntity);
        _context.SaveChanges();

        TempData["Basarili"] = $"'{safeOriginalName}' belgesi bağışınıza başarıyla yüklendi.";
        return RedirectToAction("MyDonations");
    }

    // YÜKLENEN BELGE İNDİRME (Sadece sahibi veya Admin)
    public IActionResult DownloadDocument(int id)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var doc = _context.DonationDocuments
            .Include(dd => dd.Donation)
            .FirstOrDefault(dd => dd.Id == id);

        if (doc == null || doc.Donation == null || doc.Donation.IsDeleted)
            return NotFound();

        var isAdmin = user.RoleId == 1 || user.Role?.RoleName == "Admin";
        if (doc.UserId != user.Id && !isAdmin)
            return Forbid();

        var uploadsDir = Path.GetFullPath(Path.Combine(_env.WebRootPath, "Uploads", "Documents"));
        var storedFileName = Path.GetFileName(doc.FilePath);
        var fullPath = Path.GetFullPath(Path.Combine(uploadsDir, storedFileName));

        if (!fullPath.StartsWith(uploadsDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !System.IO.File.Exists(fullPath))
        {
            return NotFound();
        }

        return PhysicalFile(fullPath, GetContentType(doc.OriginalFileName), doc.OriginalFileName);
    }

    // ONAY BEKLEYEN BAĞIŞ GÜNCELLEME SAYFASI
    public IActionResult EditDonation(int id)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var donation = _context.Donations
            .Include(d => d.Campaign)
            .FirstOrDefault(d => d.Id == id && d.UserId == user.Id);

        if (donation == null || donation.IsDeleted)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["Hata"] = "Onaylanmış bağışlar güncellenemez.";
            return RedirectToAction("MyDonations");
        }

        if (donation.ApprovalStatus == "Rejected")
        {
            TempData["Hata"] = "Reddedilmiş bağışlar güncellenemez.";
            return RedirectToAction("MyDonations");
        }

        ViewBag.Campaigns = new SelectList(_context.Campaigns.Where(c => !c.IsDeleted).ToList(), "Id", "Title", donation.CampaignId);
        return View(donation);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult EditDonation(int id, int campaignId, decimal amount, string? message)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var donation = _context.Donations.FirstOrDefault(d => d.Id == id && d.UserId == user.Id);
        if (donation == null || donation.IsDeleted)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["Hata"] = "Onaylanmış bağışlar güncellenemez.";
            return RedirectToAction("MyDonations");
        }

        if (donation.ApprovalStatus == "Rejected")
        {
            TempData["Hata"] = "Reddedilmiş bağışlar güncellenemez.";
            return RedirectToAction("MyDonations");
        }

        if (campaignId <= 0 || amount <= 0 || !_context.Campaigns.Any(c => c.Id == campaignId && !c.IsDeleted))
        {
            ViewBag.Hata = "Lütfen geçerli bir aktif kampanya ve 0'dan büyük bir tutar girin.";
            ViewBag.Campaigns = new SelectList(_context.Campaigns.Where(c => !c.IsDeleted).ToList(), "Id", "Title", donation.CampaignId);
            return View(donation);
        }

        donation.CampaignId = campaignId;
        donation.Amount = amount;
        donation.Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();

        _context.SaveChanges();

        TempData["Basarili"] = "Onay bekleyen bağışınız güncellendi.";
        return RedirectToAction("MyDonations");
    }

    // ONAY BEKLEYEN BAĞIŞ SİLME SAYFASI
    public IActionResult DeleteDonation(int id)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var donation = _context.Donations
            .Include(d => d.Campaign)
            .FirstOrDefault(d => d.Id == id && d.UserId == user.Id);

        if (donation == null || donation.IsDeleted)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["Hata"] = "Onaylanmış bağışlar silinemez.";
            return RedirectToAction("MyDonations");
        }

        return View(donation);
    }

    [HttpPost, ActionName("DeleteDonation")]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteDonationConfirmed(int id)
    {
        var user = GetApprovedCurrentUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        var donation = _context.Donations.FirstOrDefault(d => d.Id == id && d.UserId == user.Id);
        if (donation == null || donation.IsDeleted)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["Hata"] = "Onaylanmış bağışlar silinemez.";
            return RedirectToAction("MyDonations");
        }

        donation.IsDeleted = true;
        donation.DeletedAt = DateTime.Now;
        _context.SaveChanges();

        TempData["Basarili"] = "Bağış kaydınız silindi (çöp kutusuna taşındı).";
        return RedirectToAction("MyDonations");
    }
}
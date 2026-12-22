using System.Globalization;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using bagischamp.Data;
using bagischamp.Models;

namespace bagischamp.Controllers;

public class AdminController : Controller
{
    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _env;

    public AdminController(AppDbContext context, IWebHostEnvironment env)
    {
        _context = context;
        _env = env;
    }

    private bool IsAdmin()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var userRole = HttpContext.Session.GetString("UserRole");
        if (!userId.HasValue || userRole != "Admin")
            return false;

        var user = _context.Users.AsNoTracking().Include(u => u.Role).FirstOrDefault(u => u.Id == userId.Value);
        return user != null && user.IsApproved && (user.RoleId == 1 || user.Role?.RoleName == "Admin");
    }

    private IActionResult RedirectUnauthorized()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var userRole = HttpContext.Session.GetString("UserRole");
        if (userId.HasValue && userRole == "Üye")
            return RedirectToAction("Index", "User");

        return RedirectToAction("Login", "Account");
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

    private IQueryable<Donation> BuildDonationsQuery(DonationFilterModel filter)
    {
        IQueryable<Donation> query = _context.Donations
            .Include(d => d.Campaign)
                .ThenInclude(c => c!.City)
            .Include(d => d.User)
            .Include(d => d.Documents)
            .Where(d => !d.IsDeleted);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLower();
            query = query.Where(d =>
                d.DonorName.ToLower().Contains(term) ||
                (d.User != null && d.User.FullName.ToLower().Contains(term)) ||
                (d.Campaign != null && (d.Campaign.Title.ToLower().Contains(term) || d.Campaign.CategoryName.ToLower().Contains(term))) ||
                (d.Message != null && d.Message.ToLower().Contains(term)));
        }

        if (filter.CityId.HasValue && filter.CityId.Value > 0)
        {
            query = query.Where(d => d.Campaign != null && d.Campaign.CityId == filter.CityId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.ApprovalStatus) &&
            (filter.ApprovalStatus == "Pending" || filter.ApprovalStatus == "Approved" || filter.ApprovalStatus == "Rejected"))
        {
            query = query.Where(d => d.ApprovalStatus == filter.ApprovalStatus);
        }

        if (filter.MinAmount.HasValue)
        {
            query = query.Where(d => d.Amount >= filter.MinAmount.Value);
        }

        if (filter.MaxAmount.HasValue)
        {
            query = query.Where(d => d.Amount <= filter.MaxAmount.Value);
        }

        if (filter.StartDate.HasValue)
        {
            var start = filter.StartDate.Value.Date;
            query = query.Where(d => d.DonationDate >= start);
        }

        if (filter.EndDate.HasValue)
        {
            var endExclusive = filter.EndDate.Value.Date.AddDays(1);
            query = query.Where(d => d.DonationDate < endExclusive);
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

    private static string GetStatusText(Donation d)
    {
        return d.ApprovalStatus switch
        {
            "Approved" => "Onaylandı",
            "Rejected" => "Reddedildi",
            _ => d.IsApproved ? "Onaylandı" : "Onay Bekliyor"
        };
    }

    private static string GetDocumentSummary(Donation d)
    {
        var count = d.Documents?.Count ?? 0;
        if (count > 0)
            return $"{count} belge yüklendi";

        return d.ApprovalStatus == "Approved" || d.IsApproved
            ? "Belge yüklenmedi"
            : "Onay gerekli";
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

    public IActionResult Login()
    {
        return RedirectToAction("Login", "Account");
    }

    public IActionResult Logout()
    {
        return RedirectToAction("Logout", "Account");
    }

    // DASHBOARD ANA SAYFASI
    public IActionResult Index()
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var activeCampaigns = _context.Campaigns.Where(c => !c.IsDeleted);
        var activeDonations = _context.Donations.Where(d => !d.IsDeleted);

        var model = new DashboardViewModel
        {
            UserFullName = HttpContext.Session.GetString("UserName") ?? "Admin",
            IsAdmin = true,
            ActiveCampaignCount = activeCampaigns.Count(),
            TotalApprovedDonationAmount = (decimal)(activeDonations.Where(d => d.ApprovalStatus == "Approved" || d.IsApproved).Sum(d => (double?)d.Amount) ?? 0.0),
            ApprovedDonationCount = activeDonations.Count(d => d.ApprovalStatus == "Approved" || d.IsApproved),
            PendingDonationCount = activeDonations.Count(d => d.ApprovalStatus == "Pending" && !d.IsApproved),
            RejectedDonationCount = activeDonations.Count(d => d.ApprovalStatus == "Rejected"),
            TotalUsersCount = _context.Users.Count(),
            PendingUsersCount = _context.Users.Count(u => !u.IsApproved),
            CategoryCount = activeCampaigns.Where(c => c.CategoryName != "").Select(c => c.CategoryName).Distinct().Count(),
            CityCount = _context.Cities.Count(),
            DeletedRecordsCount = _context.Campaigns.Count(c => c.IsDeleted) + _context.Donations.Count(d => d.IsDeleted),
            UploadedDocumentCount = _context.DonationDocuments.Count(dd => dd.Donation != null && !dd.Donation.IsDeleted),
            RecentCampaigns = activeCampaigns
                .Include(c => c.City)
                .OrderByDescending(c => c.Id)
                .Take(5)
                .ToList(),
            RecentDonations = activeDonations
                .Include(d => d.Campaign)
                .Include(d => d.User)
                .Include(d => d.Documents)
                .OrderByDescending(d => d.DonationDate)
                .Take(5)
                .ToList()
        };

        return View(model);
    }

    // KAMPANYA LİSTELEME VE DİNAMİK FİLTRELEME
    public IActionResult Campaigns([FromQuery] CampaignFilterModel filter)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var campaigns = BuildCampaignsQuery(filter)
            .OrderByDescending(c => c.Id)
            .ToList();

        PopulateCityDropdown(filter.CityId);
        ViewBag.Filter = filter;
        return View(campaigns);
    }

    // KAMPANYA DETAY SAYFASI
    public IActionResult CampaignDetails(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var campaign = _context.Campaigns
            .Include(c => c.City)
            .FirstOrDefault(c => c.Id == id);

        if (campaign == null || campaign.IsDeleted)
            return NotFound();

        ViewBag.Donations = _context.Donations
            .Include(d => d.User)
            .Include(d => d.Documents)
            .Where(d => d.CampaignId == id && !d.IsDeleted)
            .OrderByDescending(d => d.DonationDate)
            .ToList();

        return View(campaign);
    }

    // BAĞIŞ YÖNETİMİ, ONAY/RED VE DİNAMİK FİLTRELEME
    public IActionResult Donations([FromQuery] DonationFilterModel filter)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donations = BuildDonationsQuery(filter)
            .OrderBy(d => d.ApprovalStatus == "Pending" ? 0 : d.ApprovalStatus == "Approved" ? 1 : 2)
            .ThenByDescending(d => d.DonationDate)
            .ToList();

        PopulateCityDropdown(filter.CityId);
        ViewBag.Filter = filter;
        return View(donations);
    }

    // EXCEL DIŞA AKTARIM (ClosedXML - Filtre Uyumlu)
    public IActionResult ExportDonationsExcel([FromQuery] DonationFilterModel filter)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donations = BuildDonationsQuery(filter)
            .OrderBy(d => d.ApprovalStatus == "Pending" ? 0 : d.ApprovalStatus == "Approved" ? 1 : 2)
            .ThenByDescending(d => d.DonationDate)
            .ToList();

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Bağış Listesi");

        string[] headers =
        {
            "ID",
            "Bağışçı (Üye)",
            "Kampanya",
            "Kategori",
            "Şehir",
            "Tutar (TL)",
            "Tarih",
            "Admin Onay Durumu",
            "Yüklenen Belge",
            "Bağışçı Notu"
        };

        for (int col = 0; col < headers.Length; col++)
        {
            var cell = ws.Cell(1, col + 1);
            cell.Value = headers[col];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F766E");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#0D5E58");
        }
        ws.Row(1).Height = 24;

        int row = 2;
        foreach (var d in donations)
        {
            ws.Cell(row, 1).Value = d.Id;
            ws.Cell(row, 2).Value = d.User?.FullName ?? d.DonorName;
            ws.Cell(row, 3).Value = d.Campaign != null
                ? (d.Campaign.IsDeleted ? $"{d.Campaign.Title} (Silinmiş)" : d.Campaign.Title)
                : "-";
            ws.Cell(row, 4).Value = string.IsNullOrWhiteSpace(d.Campaign?.CategoryName) ? "-" : d.Campaign.CategoryName;
            ws.Cell(row, 5).Value = d.Campaign?.City?.CityName ?? "-";
            ws.Cell(row, 6).Value = d.Amount;
            ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 7).Value = d.DonationDate;
            ws.Cell(row, 7).Style.DateFormat.Format = "dd.MM.yyyy HH:mm";
            ws.Cell(row, 8).Value = GetStatusText(d);
            ws.Cell(row, 9).Value = GetDocumentSummary(d);
            ws.Cell(row, 10).Value = string.IsNullOrWhiteSpace(d.Message) ? "-" : d.Message;

            if (row % 2 == 1)
            {
                ws.Range(row, 1, row, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#F0FDFA");
            }

            for (int col = 1; col <= headers.Length; col++)
            {
                ws.Cell(row, col).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Cell(row, col).Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
            }

            row++;
        }

        if (donations.Any())
        {
            ws.Cell(row, 5).Value = "Toplam:";
            ws.Cell(row, 5).Style.Font.Bold = true;
            ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            ws.Cell(row, 6).FormulaA1 = $"SUM(F2:F{row - 1})";
            ws.Cell(row, 6).Style.Font.Bold = true;
            ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
            ws.Range(row, 1, row, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        }

        ws.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var fileName = $"Kayit_Listesi_{DateTime.Now:yyyyMMdd}.xlsx";
        return File(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    // PDF RAPOR ÜRETİMİ (QuestPDF - Filtre Uyumlu)
    public IActionResult ExportDonationsPdf([FromQuery] DonationFilterModel filter)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donations = BuildDonationsQuery(filter)
            .OrderBy(d => d.ApprovalStatus == "Pending" ? 0 : d.ApprovalStatus == "Approved" ? 1 : 2)
            .ThenByDescending(d => d.DonationDate)
            .ToList();

        var trCulture = new CultureInfo("tr-TR");
        var generatedAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm", trCulture);
        var totalAmount = donations.Sum(d => d.Amount);
        var approvedAmount = donations.Where(d => d.ApprovalStatus == "Approved" || d.IsApproved).Sum(d => d.Amount);

        var filterParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(filter.Search)) filterParts.Add($"Arama: \"{filter.Search.Trim()}\"");
        if (filter.CityId.HasValue && filter.CityId.Value > 0)
        {
            var cityName = _context.Cities.Where(c => c.Id == filter.CityId.Value).Select(c => c.CityName).FirstOrDefault();
            if (!string.IsNullOrEmpty(cityName)) filterParts.Add($"Şehir: {cityName}");
        }
        if (!string.IsNullOrWhiteSpace(filter.ApprovalStatus))
        {
            var statusLabel = filter.ApprovalStatus switch
            {
                "Approved" => "Onaylandı",
                "Rejected" => "Reddedildi",
                "Pending" => "Onay Bekliyor",
                _ => filter.ApprovalStatus
            };
            filterParts.Add($"Durum: {statusLabel}");
        }
        if (filter.MinAmount.HasValue) filterParts.Add($"Min: {filter.MinAmount.Value.ToString("N2", trCulture)} TL");
        if (filter.MaxAmount.HasValue) filterParts.Add($"Max: {filter.MaxAmount.Value.ToString("N2", trCulture)} TL");
        if (filter.StartDate.HasValue) filterParts.Add($"Başlangıç: {filter.StartDate.Value:dd.MM.yyyy}");
        if (filter.EndDate.HasValue) filterParts.Add($"Bitiş: {filter.EndDate.Value:dd.MM.yyyy}");
        var filterSummary = filterParts.Count > 0 ? string.Join(" | ", filterParts) : "Tüm aktif kayıtlar";

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(28);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("Bağış Kayıtları Raporu")
                                .FontSize(18).Bold().FontColor("#0F766E");
                            left.Item().Text("Bağış Fonu — Bağış Kampanyası Yönetim Sistemi")
                                .FontSize(10).FontColor(Colors.Grey.Darken2);
                        });

                        row.ConstantItem(180).AlignRight().Column(right =>
                        {
                            right.Item().Text("Oluşturulma Tarihi").FontSize(8).FontColor(Colors.Grey.Darken1);
                            right.Item().Text(generatedAt).FontSize(10).SemiBold();
                        });
                    });

                    col.Item().PaddingTop(6).LineHorizontal(1.5f).LineColor("#0F766E");
                    col.Item().PaddingTop(5).PaddingBottom(8).Row(meta =>
                    {
                        meta.RelativeItem().Text($"Filtre: {filterSummary}").FontSize(8).FontColor(Colors.Grey.Darken2);
                        meta.ConstantItem(240).AlignRight().Text(
                            $"Kayıt: {donations.Count} | Onaylı: {approvedAmount.ToString("N2", trCulture)} TL | Toplam: {totalAmount.ToString("N2", trCulture)} TL")
                            .FontSize(8).SemiBold().FontColor(Colors.Grey.Darken3);
                    });
                });

                page.Content().Element(content =>
                {
                    if (!donations.Any())
                    {
                        content.PaddingVertical(40).AlignCenter()
                            .Text("Seçili kriterlere uygun aktif bağış kaydı bulunamadı.")
                            .FontSize(12).Italic().FontColor(Colors.Grey.Darken1);
                        return;
                    }

                    content.Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2.1f); // Bağışçı
                            columns.RelativeColumn(2.8f); // Kampanya
                            columns.RelativeColumn(1.3f); // Tutar
                            columns.RelativeColumn(1.4f); // Tarih
                            columns.RelativeColumn(1.3f); // Durum
                            columns.RelativeColumn(1.8f); // Belge
                        });

                        table.Header(header =>
                        {
                            static IContainer HeaderCell(IContainer c) => c
                                .Background("#0F766E")
                                .PaddingVertical(6)
                                .PaddingHorizontal(6)
                                .Border(0.5f)
                                .BorderColor("#0D5E58");

                            header.Cell().Element(HeaderCell).Text("Bağışçı").FontColor(Colors.White).Bold();
                            header.Cell().Element(HeaderCell).Text("Kampanya").FontColor(Colors.White).Bold();
                            header.Cell().Element(HeaderCell).AlignRight().Text("Tutar (TL)").FontColor(Colors.White).Bold();
                            header.Cell().Element(HeaderCell).AlignCenter().Text("Tarih").FontColor(Colors.White).Bold();
                            header.Cell().Element(HeaderCell).AlignCenter().Text("Admin Onay Durumu").FontColor(Colors.White).Bold();
                            header.Cell().Element(HeaderCell).Text("Yüklenen Belge").FontColor(Colors.White).Bold();
                        });

                        for (int i = 0; i < donations.Count; i++)
                        {
                            var d = donations[i];
                            var bg = i % 2 == 1 ? "#F0FDFA" : "#FFFFFF";

                            IContainer DataCell(IContainer c) => c
                                .Background(bg)
                                .PaddingVertical(5)
                                .PaddingHorizontal(6)
                                .Border(0.5f)
                                .BorderColor("#CBD5E1");

                            var campaignTitle = d.Campaign != null
                                ? (d.Campaign.IsDeleted ? $"{d.Campaign.Title} (Silinmiş)" : d.Campaign.Title)
                                : "-";
                            var statusColor = d.ApprovalStatus switch
                            {
                                "Approved" => "#15803D",
                                "Rejected" => "#B91C1C",
                                _ => "#B45309"
                            };

                            table.Cell().Element(DataCell).Text(d.User?.FullName ?? d.DonorName);
                            table.Cell().Element(DataCell).Text(campaignTitle);
                            table.Cell().Element(DataCell).AlignRight().Text($"{d.Amount.ToString("N2", trCulture)} TL");
                            table.Cell().Element(DataCell).AlignCenter().Text(d.DonationDate.ToString("dd.MM.yyyy HH:mm"));
                            table.Cell().Element(DataCell).AlignCenter().Text(GetStatusText(d)).SemiBold().FontColor(statusColor);
                            table.Cell().Element(DataCell).Text(GetDocumentSummary(d));
                        }
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor("#CBD5E1").PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text("Bağış Fonu — Gizlilik ve Denetim Amaçlı Rapor")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                    row.ConstantItem(120).AlignRight().Text(text =>
                    {
                        text.Span("Sayfa ").FontSize(8).FontColor(Colors.Grey.Darken1);
                        text.CurrentPageNumber().FontSize(8).SemiBold();
                        text.Span(" / ").FontSize(8).FontColor(Colors.Grey.Darken1);
                        text.TotalPages().FontSize(8).SemiBold();
                    });
                });
            });
        }).GeneratePdf();

        var fileName = $"Bagis_Raporu_{DateTime.Now:yyyyMMdd}.pdf";
        return File(pdfBytes, "application/pdf", fileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ApproveDonation(int id, string? returnUrl = null, int? campaignId = null)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donation = _context.Donations
            .Include(d => d.Campaign)
            .FirstOrDefault(d => d.Id == id && !d.IsDeleted);

        if (donation == null)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["AdminError"] = "Bu bağış zaten onaylanmış.";
            return RedirectAfterDonationAction(returnUrl, campaignId);
        }

        if (donation.Campaign == null || donation.Campaign.IsDeleted)
        {
            TempData["AdminError"] = "Bağlı kampanya silindiği için bağış onaylanamaz ve bakiyeye eklenemez.";
            return RedirectAfterDonationAction(returnUrl, campaignId);
        }

        donation.IsApproved = true;
        donation.ApprovalStatus = "Approved";
        donation.Campaign.CurrentAmount += donation.Amount;

        _context.SaveChanges();

        TempData["AdminSuccess"] = $"{donation.Amount:N2} TL tutarındaki bağış onaylandı ve kampanya bakiyesine eklendi.";
        return RedirectAfterDonationAction(returnUrl, campaignId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult RejectDonation(int id, string? returnUrl = null, int? campaignId = null)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donation = _context.Donations
            .FirstOrDefault(d => d.Id == id && !d.IsDeleted);

        if (donation == null)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["AdminError"] = "Onaylanmış bir bağış reddedilemez.";
            return RedirectAfterDonationAction(returnUrl, campaignId);
        }

        if (donation.ApprovalStatus == "Rejected")
        {
            TempData["AdminError"] = "Bu bağış zaten reddedilmiş.";
            return RedirectAfterDonationAction(returnUrl, campaignId);
        }

        donation.IsApproved = false;
        donation.ApprovalStatus = "Rejected";
        _context.SaveChanges();

        TempData["AdminSuccess"] = "Bağış reddedildi. Kampanya bakiyesine ekleme yapılmadı.";
        return RedirectAfterDonationAction(returnUrl, campaignId);
    }

    // BAĞIŞ SOFT DELETE (Sadece onaylanmamış kayıtlar)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteDonation(int id, string? returnUrl = null, int? campaignId = null)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donation = _context.Donations.FirstOrDefault(d => d.Id == id && !d.IsDeleted);
        if (donation == null)
            return NotFound();

        if (donation.IsApproved || donation.ApprovalStatus == "Approved")
        {
            TempData["AdminError"] = "Onaylanmış bağışlar bakiye bütünlüğü için silinemez.";
            return RedirectAfterDonationAction(returnUrl, campaignId);
        }

        donation.IsDeleted = true;
        donation.DeletedAt = DateTime.Now;
        _context.SaveChanges();

        TempData["AdminSuccess"] = "Bağış kaydı çöp kutusuna taşındı.";
        return RedirectAfterDonationAction(returnUrl, campaignId);
    }

    private IActionResult RedirectAfterDonationAction(string? returnUrl, int? campaignId)
    {
        if (returnUrl == "Index")
            return RedirectToAction("Index");

        if (returnUrl == "CampaignDetails" && campaignId.HasValue)
            return RedirectToAction("CampaignDetails", new { id = campaignId.Value });

        return RedirectToAction("Donations");
    }

    // YÜKLENEN BELGE İNDİRME (Admin)
    public IActionResult DownloadDocument(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var doc = _context.DonationDocuments
            .Include(dd => dd.Donation)
            .FirstOrDefault(dd => dd.Id == id);

        if (doc == null || doc.Donation == null || doc.Donation.IsDeleted)
            return NotFound();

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

    // ÇÖP KUTUSU (Sadece silinmiş Campaign ve Donation kayıtları)
    public IActionResult Trash()
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var model = new TrashViewModel
        {
            DeletedCampaigns = _context.Campaigns
                .Include(c => c.City)
                .Where(c => c.IsDeleted)
                .OrderByDescending(c => c.DeletedAt)
                .ToList(),
            DeletedDonations = _context.Donations
                .Include(d => d.Campaign)
                .Include(d => d.User)
                .Where(d => d.IsDeleted)
                .OrderByDescending(d => d.DeletedAt)
                .ToList()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult RestoreCampaign(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var campaign = _context.Campaigns.FirstOrDefault(c => c.Id == id && c.IsDeleted);
        if (campaign == null)
            return NotFound();

        campaign.IsDeleted = false;
        campaign.DeletedAt = null;
        _context.SaveChanges();

        TempData["AdminSuccess"] = $"'{campaign.Title}' kampanyası başarıyla geri yüklendi.";
        return RedirectToAction("Trash");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult RestoreDonation(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var donation = _context.Donations.FirstOrDefault(d => d.Id == id && d.IsDeleted);
        if (donation == null)
            return NotFound();

        donation.IsDeleted = false;
        donation.DeletedAt = null;
        _context.SaveChanges();

        TempData["AdminSuccess"] = $"#{donation.Id} numaralı bağış kaydı başarıyla geri yüklendi.";
        return RedirectToAction("Trash");
    }

    // KULLANICI VE ROL YÖNETİMİ
    public IActionResult UserManagement()
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var users = _context.Users
            .Include(u => u.Role)
            .OrderBy(u => u.IsApproved)
            .ThenBy(u => u.Id)
            .ToList();

        var roles = _context.Roles
            .OrderBy(r => r.Id)
            .ToList();

        ViewBag.Roles = new SelectList(roles, "Id", "RoleName");
        return View(users);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ApproveUser(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var user = _context.Users.Find(id);
        if (user == null)
        {
            TempData["AdminError"] = "Kullanıcı bulunamadı.";
            return RedirectToAction("UserManagement");
        }

        user.IsApproved = true;
        _context.SaveChanges();

        TempData["AdminSuccess"] = $"{user.FullName} (@{user.Username}) onaylandı.";
        return RedirectToAction("UserManagement");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ChangeUserRole(int id, int roleId)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var user = _context.Users.Find(id);
        if (user == null)
        {
            TempData["AdminError"] = "Kullanıcı bulunamadı.";
            return RedirectToAction("UserManagement");
        }

        var role = _context.Roles.Find(roleId);
        if (role == null)
        {
            TempData["AdminError"] = "Geçersiz rol seçimi.";
            return RedirectToAction("UserManagement");
        }

        var currentUserId = HttpContext.Session.GetInt32("UserId");
        if (currentUserId.HasValue && currentUserId.Value == user.Id && user.RoleId != roleId)
        {
            TempData["AdminError"] = "Kendi rolünüzü değiştiremezsiniz.";
            return RedirectToAction("UserManagement");
        }

        user.RoleId = roleId;
        _context.SaveChanges();

        TempData["AdminSuccess"] = $"{user.FullName} kullanıcısının rolü '{role.RoleName}' olarak güncellendi.";
        return RedirectToAction("UserManagement");
    }

    // KAMPANYA EKLEME SAYFASI
    public IActionResult CreateCampaign()
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        PopulateCityDropdown();
        return View();
    }

    private string? ValidateCampaignInput(Campaign campaign)
    {
        if (string.IsNullOrWhiteSpace(campaign.Title))
            return "Kampanya başlığı boş olamaz.";
        if (campaign.TargetAmount <= 0)
            return "Hedef tutar 0'dan büyük olmalıdır.";
        if (campaign.CityId <= 0 || !_context.Cities.Any(c => c.Id == campaign.CityId))
            return "Lütfen geçerli bir şehir seçiniz.";
        return null;
    }

    // KAMPANYA EKLEME KAYIT
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult CreateCampaign(Campaign campaign)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var validationError = ValidateCampaignInput(campaign);
        if (validationError != null)
        {
            TempData["AdminError"] = validationError;
            PopulateCityDropdown(campaign.CityId);
            return View(campaign);
        }

        campaign.Title = campaign.Title.Trim();
        campaign.CategoryName = campaign.CategoryName?.Trim() ?? string.Empty;
        campaign.IsDeleted = false;
        campaign.DeletedAt = null;
        _context.Campaigns.Add(campaign);
        _context.SaveChanges();
        TempData["AdminSuccess"] = "Kampanya başarıyla eklendi.";
        return RedirectToAction("Campaigns");
    }

    // KAMPANYA GÜNCELLEME SAYFASI
    public IActionResult EditCampaign(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var kampanya = _context.Campaigns.FirstOrDefault(c => c.Id == id);
        if (kampanya == null || kampanya.IsDeleted)
            return NotFound();

        PopulateCityDropdown(kampanya.CityId);
        return View(kampanya);
    }

    // KAMPANYA GÜNCELLEME KAYIT
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult EditCampaign(Campaign campaign)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var existing = _context.Campaigns.FirstOrDefault(c => c.Id == campaign.Id);
        if (existing == null || existing.IsDeleted)
            return NotFound();

        var validationError = ValidateCampaignInput(campaign);
        if (validationError != null)
        {
            TempData["AdminError"] = validationError;
            campaign.CurrentAmount = existing.CurrentAmount;
            PopulateCityDropdown(campaign.CityId);
            return View(campaign);
        }

        existing.Title = campaign.Title.Trim();
        existing.Description = campaign.Description;
        existing.CategoryName = campaign.CategoryName?.Trim() ?? string.Empty;
        existing.CityId = campaign.CityId;
        existing.TargetAmount = campaign.TargetAmount;

        _context.SaveChanges();
        TempData["AdminSuccess"] = "Kampanya başarıyla güncellendi.";
        return RedirectToAction("Campaigns");
    }

    // KAMPANYA SOFT DELETE (Çöp Kutusuna Taşıma)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteCampaign(int id)
    {
        if (!IsAdmin())
            return RedirectUnauthorized();

        var kampanya = _context.Campaigns.FirstOrDefault(c => c.Id == id && !c.IsDeleted);
        if (kampanya == null)
            return NotFound();

        kampanya.IsDeleted = true;
        kampanya.DeletedAt = DateTime.Now;
        _context.SaveChanges();

        TempData["AdminSuccess"] = $"'{kampanya.Title}' kampanyası çöp kutusuna taşındı.";
        return RedirectToAction("Campaigns");
    }
}

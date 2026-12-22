using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using QuestPDF.Infrastructure;
using bagischamp.Data;
using bagischamp.Models;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// Data Protection Keys local path
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "keys")));

// Database Configuration (SQLite)
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=bagis.db"));

// Session Configuration
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    EnsureSchemaAndSeed(db);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseSession();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}")
    .WithStaticAssets();

app.Run();

static void EnsureSchemaAndSeed(AppDbContext db)
{
    var conn = db.Database.GetDbConnection();
    if (conn.State != ConnectionState.Open)
        conn.Open();

    bool HasColumn(string tableName, string columnName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{tableName}\");";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader["name"]?.ToString(), columnName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    bool HasTable(string tableName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND lower(name)=lower(@name);";
        var p = cmd.CreateParameter();
        p.ParameterName = "@name";
        p.Value = tableName;
        cmd.Parameters.Add(p);
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    if (!HasColumn("Users", "IsApproved"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Users ADD COLUMN IsApproved INTEGER NOT NULL DEFAULT 0;");
        db.Database.ExecuteSqlRaw("UPDATE Users SET IsApproved = 1;");
    }

    if (!HasColumn("Donations", "UserId"))
    {
        using (var fkOff = conn.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        using (var tx = conn.BeginTransaction())
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
CREATE TABLE ""Donations_new"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Donations"" PRIMARY KEY AUTOINCREMENT,
    ""CampaignId"" INTEGER NOT NULL,
    ""UserId"" INTEGER NOT NULL,
    ""DonorName"" TEXT NOT NULL,
    ""Amount"" TEXT NOT NULL,
    ""Message"" TEXT NULL,
    ""DonationDate"" TEXT NOT NULL,
    CONSTRAINT ""FK_Donations_Campaigns_CampaignId"" FOREIGN KEY (""CampaignId"") REFERENCES ""Campaigns"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_Donations_Users_UserId"" FOREIGN KEY (""UserId"") REFERENCES ""Users"" (""Id"") ON DELETE CASCADE
);
INSERT INTO ""Donations_new"" (""Id"", ""CampaignId"", ""UserId"", ""DonorName"", ""Amount"", ""Message"", ""DonationDate"")
SELECT ""Id"", ""CampaignId"", COALESCE((SELECT ""Id"" FROM ""Users"" ORDER BY ""Id"" LIMIT 1), 1), ""DonorName"", ""Amount"", ""Message"", ""DonationDate"" FROM ""Donations"";
DROP TABLE ""Donations"";
ALTER TABLE ""Donations_new"" RENAME TO ""Donations"";";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        using (var fkOn = conn.CreateCommand())
        {
            fkOn.CommandText = "PRAGMA foreign_keys = ON;";
            fkOn.ExecuteNonQuery();
        }
    }

    if (!HasColumn("Donations", "IsApproved"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Donations ADD COLUMN IsApproved INTEGER NOT NULL DEFAULT 0;");
        db.Database.ExecuteSqlRaw("UPDATE Donations SET IsApproved = 1;");
    }

    // Soft Delete kolonları (Campaigns)
    if (!HasColumn("Campaigns", "IsDeleted"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Campaigns ADD COLUMN IsDeleted INTEGER NOT NULL DEFAULT 0;");
    }

    if (!HasColumn("Campaigns", "DeletedAt"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Campaigns ADD COLUMN DeletedAt TEXT NULL;");
    }

    // Kategori metin kolonu (Campaigns.CategoryName) ve eski CategoryId taşıma
    if (!HasColumn("Campaigns", "CategoryName"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Campaigns ADD COLUMN CategoryName TEXT NOT NULL DEFAULT '';");
    }

    if (HasTable("Categories") && HasColumn("Campaigns", "CategoryId"))
    {
        if (HasColumn("Categories", "CategoryName"))
        {
            db.Database.ExecuteSqlRaw(@"
UPDATE Campaigns
SET CategoryName = COALESCE(
    (SELECT cat.""CategoryName"" FROM Categories cat WHERE cat.Id = Campaigns.CategoryId),
    CategoryName
)
WHERE TRIM(COALESCE(CategoryName, '')) = '';");
        }
        else if (HasColumn("Categories", "Name"))
        {
            db.Database.ExecuteSqlRaw(@"
UPDATE Campaigns
SET CategoryName = COALESCE(
    (SELECT cat.""Name"" FROM Categories cat WHERE cat.Id = Campaigns.CategoryId),
    CategoryName
)
WHERE TRIM(COALESCE(CategoryName, '')) = '';");
        }
    }

    if (HasColumn("Campaigns", "CategoryId"))
    {
        using (var fkOff = conn.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        using (var tx = conn.BeginTransaction())
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
CREATE TABLE ""Campaigns_new"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Campaigns"" PRIMARY KEY AUTOINCREMENT,
    ""Title"" TEXT NOT NULL,
    ""Description"" TEXT NOT NULL,
    ""TargetAmount"" TEXT NOT NULL,
    ""CurrentAmount"" TEXT NOT NULL,
    ""CategoryName"" TEXT NOT NULL DEFAULT '',
    ""CityId"" INTEGER NOT NULL,
    ""IsDeleted"" INTEGER NOT NULL DEFAULT 0,
    ""DeletedAt"" TEXT NULL,
    CONSTRAINT ""FK_Campaigns_Cities_CityId"" FOREIGN KEY (""CityId"") REFERENCES ""Cities"" (""Id"") ON DELETE CASCADE
);
INSERT INTO ""Campaigns_new"" (""Id"", ""Title"", ""Description"", ""TargetAmount"", ""CurrentAmount"", ""CategoryName"", ""CityId"", ""IsDeleted"", ""DeletedAt"")
SELECT ""Id"", ""Title"", ""Description"", ""TargetAmount"", ""CurrentAmount"", COALESCE(""CategoryName"", ''), ""CityId"", COALESCE(""IsDeleted"", 0), ""DeletedAt"" FROM ""Campaigns"";
DROP TABLE ""Campaigns"";
ALTER TABLE ""Campaigns_new"" RENAME TO ""Campaigns"";
CREATE INDEX IF NOT EXISTS ""IX_Campaigns_CityId"" ON ""Campaigns"" (""CityId"");";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        using (var fkOn = conn.CreateCommand())
        {
            fkOn.CommandText = "PRAGMA foreign_keys = ON;";
            fkOn.ExecuteNonQuery();
        }
    }

    // Soft Delete ve Onay Durumu kolonları (Donations)
    if (!HasColumn("Donations", "IsDeleted"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Donations ADD COLUMN IsDeleted INTEGER NOT NULL DEFAULT 0;");
    }

    if (!HasColumn("Donations", "DeletedAt"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Donations ADD COLUMN DeletedAt TEXT NULL;");
    }

    if (!HasColumn("Donations", "ApprovalStatus"))
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Donations ADD COLUMN ApprovalStatus TEXT NOT NULL DEFAULT 'Pending';");
        db.Database.ExecuteSqlRaw("UPDATE Donations SET ApprovalStatus = CASE WHEN IsApproved = 1 THEN 'Approved' ELSE 'Pending' END;");
    }

    
    db.Database.ExecuteSqlRaw(@"
CREATE TABLE IF NOT EXISTS ""DonationDocuments"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_DonationDocuments"" PRIMARY KEY AUTOINCREMENT,
    ""DonationId"" INTEGER NOT NULL,
    ""UserId"" INTEGER NOT NULL,
    ""OriginalFileName"" TEXT NOT NULL,
    ""FilePath"" TEXT NOT NULL,
    ""UploadedAt"" TEXT NOT NULL,
    CONSTRAINT ""FK_DonationDocuments_Donations_DonationId"" FOREIGN KEY (""DonationId"") REFERENCES ""Donations"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_DonationDocuments_Users_UserId"" FOREIGN KEY (""UserId"") REFERENCES ""Users"" (""Id"") ON DELETE CASCADE
);");
    db.Database.ExecuteSqlRaw(@"CREATE INDEX IF NOT EXISTS ""IX_DonationDocuments_DonationId"" ON ""DonationDocuments"" (""DonationId"");");
    db.Database.ExecuteSqlRaw(@"CREATE INDEX IF NOT EXISTS ""IX_DonationDocuments_UserId"" ON ""DonationDocuments"" (""UserId"");");

    // Roles yardımcı tablosunu 1: Admin, 2: Üye olarak düzenle
    var adminRole = db.Roles.FirstOrDefault(r => r.Id == 1);
    if (adminRole == null)
    {
        db.Database.ExecuteSqlRaw("INSERT INTO Roles (Id, RoleName) VALUES (1, 'Admin');");
    }
    else if (adminRole.RoleName != "Admin")
    {
        adminRole.RoleName = "Admin";
    }

    var memberRole = db.Roles.FirstOrDefault(r => r.Id == 2);
    if (memberRole == null)
    {
        db.Database.ExecuteSqlRaw("INSERT INTO Roles (Id, RoleName) VALUES (2, 'Üye');");
    }
    else if (memberRole.RoleName != "Üye")
    {
        memberRole.RoleName = "Üye";
    }
    db.SaveChanges();

    if (!db.Users.Any())
    {
        db.Users.AddRange(
            new User { FullName = "Sistem Yöneticisi", Username = "admin", Password = "1234", RoleId = 1, IsApproved = true },
            new User { FullName = "Örnek Üye", Username = "uye", Password = "1234", RoleId = 2, IsApproved = true }
        );
        db.SaveChanges();
    }

    // Türkiye'nin 81 ilini mevcut kayıtları ve ID'lerini bozmadan ekle
    string[] allTurkishCities =
    {
        "Adana", "Adıyaman", "Afyonkarahisar", "Ağrı", "Amasya", "Ankara", "Antalya", "Artvin", "Aydın",
        "Balıkesir", "Bilecik", "Bingöl", "Bitlis", "Bolu", "Burdur", "Bursa", "Çanakkale", "Çankırı",
        "Çorum", "Denizli", "Diyarbakır", "Edirne", "Elazığ", "Erzincan", "Erzurum", "Eskişehir",
        "Gaziantep", "Giresun", "Gümüşhane", "Hakkari", "Hatay", "Isparta", "Mersin", "İstanbul",
        "İzmir", "Kars", "Kastamonu", "Kayseri", "Kırklareli", "Kırşehir", "Kocaeli", "Konya",
        "Kütahya", "Malatya", "Manisa", "Kahramanmaraş", "Mardin", "Muğla", "Muş", "Nevşehir",
        "Niğde", "Ordu", "Rize", "Sakarya", "Samsun", "Siirt", "Sinop", "Sivas", "Tekirdağ",
        "Tokat", "Trabzon", "Tunceli", "Şanlıurfa", "Uşak", "Van", "Yozgat", "Zonguldak",
        "Aksaray", "Bayburt", "Karaman", "Kırıkkale", "Batman", "Şırnak", "Bartın", "Ardahan",
        "Iğdır", "Yalova", "Karabük", "Kilis", "Osmaniye", "Düzce"
    };

    static string NormalizeCityKey(string name)
    {
        return name.Trim()
            .Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i')
            .Replace('Ş', 's').Replace('ş', 's')
            .Replace('Ğ', 'g').Replace('ğ', 'g')
            .Replace('Ü', 'u').Replace('ü', 'u')
            .Replace('Ö', 'o').Replace('ö', 'o')
            .Replace('Ç', 'c').Replace('ç', 'c')
            .ToLowerInvariant();
    }

    var existingCityNames = new HashSet<string>(
        db.Cities.Select(c => c.CityName).ToList().Select(NormalizeCityKey));

    var missingCities = new List<City>();
    foreach (var cityName in allTurkishCities)
    {
        var key = NormalizeCityKey(cityName);
        if (!existingCityNames.Contains(key))
        {
            missingCities.Add(new City { CityName = cityName });
            existingCityNames.Add(key);
        }
    }

    if (missingCities.Count > 0)
    {
        db.Cities.AddRange(missingCities);
        db.SaveChanges();
    }
}
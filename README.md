# Bağış Fonu (`bagischamp`)

ASP.NET Core MVC ve SQLite kullanılarak geliştirilmiş, rol tabanlı ve admin onaylı bir bağış kampanyası yönetim sistemidir. Sistemde veri kaybını önlemek amacıyla kampanya ve bağış kayıtlarında **Soft Delete (Geçici Silme)** ve **Çöp Kutusu / Geri Yükleme (Restore)** mekanizması uygulanmıştır.

## Özellikler

- **Rol ve Onay Tabanlı Giriş:** Oturum (Session) tabanlı kimlik doğrulama; yalnızca admin tarafından onaylanmış **Admin** ve **Üye** hesapları sisteme erişebilir.
- **Soft Delete ve Çöp Kutusu:** Silinen kampanya ve onaylanmamış bağış kayıtları veritabanından fiziksel olarak silinmez; `IsDeleted = true` ve `DeletedAt` alanlarıyla işaretlenip ana listelerden gizlenir. Silinmiş kayıtlara doğrudan URL ile erişilmeye çalışıldığında `NotFound()` döndürülür. Admin panelindeki **Çöp Kutusu (Trash)** sayfasından kayıtlar geri yüklenebilir (`Restore`).
- **Bağış Onay ve Bakiye Yönetimi:** Üyelerin yaptığı bağışlar `Pending` olarak kaydedilir; kampanya tutarına yalnızca Admin onayladığında eklenir. Onaylanmış bağışların düzenlenmesi, silinmesi ve reddedilmesi engellenmiştir.
- **Güvenli Belge/Dekont Yönetimi:** Üyeler yalnızca kendi onaylanmış bağışlarına en fazla 5 MB boyutunda ve izinli uzantılarda (`.pdf`, `.docx`, `.xlsx`, `.jpg`, `.png`) belge yükleyebilir; indirme işlemi sadece belge sahibi veya Admin tarafından yapılabilir.
- **Dinamik Filtreleme ve Raporlama:** Kampanya ve bağışlarda arama, şehir, tutar, durum ve tarih filtreleme; aktif filtrelere göre **ClosedXML** ile Excel (`.xlsx`) ve **QuestPDF** ile PDF raporu indirme.

## Kullanılan Teknolojiler

- **Backend:** ASP.NET Core MVC (.NET 10, C#)
- **ORM:** Entity Framework Core
- **Veritabanı:** SQLite (`bagis.db`)
- **Raporlama:** ClosedXML (Excel), QuestPDF (PDF)
- **Arayüz:** Bootstrap 5 & Bootstrap Icons

## Yerel Ortamda Çalıştırma ve Veritabanı Kurulumu

1. Depoyu klonlayın ve proje klasörüne girin:
   ```bash
   git clone [https://github.com/enesskarann/BagisFonu.git](https://github.com/enesskarann/BagisFonu.git)
   cd BagisFonu
   ```
2. Bağımlılıkları yükleyip uygulamayı başlatın:
   ```bash
   dotnet restore
   dotnet run
   ```
3. **Veritabanı:** Uygulama ilk çalıştırıldığında `Program.cs` içindeki `EnsureCreated()` ve `EnsureSchemaAndSeed()` metotları sayesinde `bagis.db` şeması, `IsDeleted` / `DeletedAt` sütunları, roller (`Admin`, `Üye`) ve Türkiye'nin 81 ili otomatik olarak oluşturulur/güncellenir. Ekstra migration komutu çalıştırmaya gerek yoktur.
4. **Varsayılan Test Hesapları** *(veritabanı boşsa otomatik oluşturulur)*:
   - **Admin:** Kullanıcı adı `admin` / Şifre `1234`
   - **Üye:** Kullanıcı adı `uye` / Şifre `1234`
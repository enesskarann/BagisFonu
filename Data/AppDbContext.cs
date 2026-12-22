using Microsoft.EntityFrameworkCore;
using bagischamp.Models;

namespace bagischamp.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Campaign> Campaigns { get; set; }
    public DbSet<Donation> Donations { get; set; }
    public DbSet<Role> Roles { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<City> Cities { get; set; }
    public DbSet<DonationDocument> DonationDocuments { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Role>().HasData(
            new Role { Id = 1, RoleName = "Admin" },
            new Role { Id = 2, RoleName = "Üye" }
        );

        modelBuilder.Entity<User>()
            .HasOne(u => u.Role)
            .WithMany(r => r.Users)
            .HasForeignKey(u => u.RoleId);

        modelBuilder.Entity<Donation>()
            .HasOne(d => d.User)
            .WithMany(u => u.Donations)
            .HasForeignKey(d => d.UserId);

        modelBuilder.Entity<Donation>()
            .HasOne(d => d.Campaign)
            .WithMany(c => c.Donations)
            .HasForeignKey(d => d.CampaignId);

        modelBuilder.Entity<DonationDocument>()
            .HasOne(dd => dd.Donation)
            .WithMany(d => d.Documents)
            .HasForeignKey(dd => dd.DonationId);

        modelBuilder.Entity<DonationDocument>()
            .HasOne(dd => dd.User)
            .WithMany()
            .HasForeignKey(dd => dd.UserId);
    }
}

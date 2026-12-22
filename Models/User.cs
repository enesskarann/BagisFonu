namespace bagischamp.Models;

public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool IsApproved { get; set; } = false;

    public int RoleId { get; set; }
    public Role? Role { get; set; }

    public List<Donation> Donations { get; set; } = new();
}

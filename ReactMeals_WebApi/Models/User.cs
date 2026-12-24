using ReactMeals_WebApi.DTO;
using System.ComponentModel.DataAnnotations;

namespace ReactMeals_WebApi.Models;

public class User
{
    [Key]
    public string User_Id { get; set; } // "user_id" in Auth0
    public string Email { get; set; } // "email" in Auth0

    // These come from the user's metadata in Auth0
    public string Name { get; set; } // "name"
    public string LastName { get; set; } // "last_name"
    public string Address { get; set; } // "address"

    // Set when we delete the user. We clear their details but keep the row, because their orders need it
    public DateTime? DeletedAt { get; set; }

    public void SetDetails(UserDTO details)
    {
        Email = details.Email;
        Name = details.Name;
        LastName = details.LastName;
        Address = details.Address;
        DeletedAt = null;
    }

    public void Anonymize()
    {
        Email = Name = LastName = Address = null;
        DeletedAt = DateTime.UtcNow;
    }
}

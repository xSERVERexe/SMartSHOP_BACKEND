using System.ComponentModel.DataAnnotations;

namespace SMartSHOP.Api.DTOs;

public class UserAdminDto
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class UpdateUserRoleDto
{
    [Required]
    public string Role { get; set; } = string.Empty;
}

public class UpdateUserDto
{
    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = string.Empty;

    [MinLength(6)]
    [MaxLength(150)]
    public string? Password { get; set; }
}
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SMartSHOP.Api.Data;
using SMartSHOP.Api.DTOs;
using SMartSHOP.Api.Models;

namespace SMartSHOP.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly PasswordHasher<User> _passwordHasher = new();

    public UsersController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserAdminDto>>> GetUsers()
    {
        var users = await _context.Users
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new UserAdminDto
            {
                Id = u.Id,
                Email = u.Email,
                Role = u.Role,
                CreatedAt = u.CreatedAt
            })
            .ToListAsync();

        return Ok(users);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<UserAdminDto>> UpdateUser(int id, [FromBody] UpdateUserDto dto)
    {
        if (dto.Role is not ("Admin" or "User"))
        {
            return BadRequest(new { message = "Dozwolone role to Admin lub User." });
        }

        var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEmail))
        {
            return BadRequest(new { message = "Adres e-mail jest wymagany." });
        }

        var user = await _context.Users.FindAsync(id);
        if (user == null)
        {
            return NotFound(new { message = $"Użytkownik o ID {id} nie istnieje." });
        }

        var emailTaken = await _context.Users
            .AnyAsync(u => u.Id != id && u.Email.ToLower() == normalizedEmail);

        if (emailTaken)
        {
            return Conflict(new { message = "Konto o podanym adresie e-mail już istnieje." });
        }

        user.Email = normalizedEmail;
        user.Role = dto.Role;

        if (!string.IsNullOrWhiteSpace(dto.Password))
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, dto.Password);
        }

        await _context.SaveChangesAsync();

        return Ok(new UserAdminDto
        {
            Id = user.Id,
            Email = user.Email,
            Role = user.Role,
            CreatedAt = user.CreatedAt
        });
    }

    [HttpPut("{id}/role")]
    public async Task<ActionResult<UserAdminDto>> UpdateUserRole(int id, [FromBody] UpdateUserRoleDto dto)
    {
        if (dto.Role is not ("Admin" or "User"))
        {
            return BadRequest(new { message = "Dozwolone role to Admin lub User." });
        }

        var user = await _context.Users.FindAsync(id);
        if (user == null)
        {
            return NotFound(new { message = $"Użytkownik o ID {id} nie istnieje." });
        }

        user.Role = dto.Role;
        await _context.SaveChangesAsync();

        return Ok(new UserAdminDto
        {
            Id = user.Id,
            Email = user.Email,
            Role = user.Role,
            CreatedAt = user.CreatedAt
        });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        var user = await _context.Users
            .Include(u => u.Orders)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user == null)
        {
            return NotFound(new { message = $"Użytkownik o ID {id} nie istnieje." });
        }

        var currentEmail = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email");
        if (!string.IsNullOrWhiteSpace(currentEmail) &&
            string.Equals(user.Email, currentEmail, StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "Nie można usunąć aktualnie zalogowanego konta." });
        }

        if (user.Orders.Any())
        {
            return Conflict(new { message = "Nie można usunąć użytkownika, który posiada zamówienia." });
        }

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();

        return NoContent();
    }
}
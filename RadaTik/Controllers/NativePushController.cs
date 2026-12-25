using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Controllers;

[ApiController]
[Authorize]
[IgnoreAntiforgeryToken]
[Route("api/native/push")]
public sealed class NativePushController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NativePushController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public sealed class RegisterRequest
    {
        public string? Token { get; set; }
        public string? Platform { get; set; }
        public string? AppKind { get; set; }
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Unauthorized();
        }

        string token = (request.Token ?? string.Empty).Trim();
        if (token.Length is < 20 or > 512)
        {
            return BadRequest(new { error = "رمز الجهاز غير صالح." });
        }

        string platform = NormalizePlatform(request.Platform);
        string appKind = NativeAppContext.Normalize(request.AppKind) ?? NativeAppContext.Client;

        NativePushDevice? existing = await _db.NativePushDevices
            .FirstOrDefaultAsync(d => d.Token == token, cancellationToken);
        if (existing == null)
        {
            _db.NativePushDevices.Add(new NativePushDevice
            {
                UserId = user.Id,
                Token = token,
                Platform = platform,
                AppKind = appKind,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            existing.UserId = user.Id;
            existing.Platform = platform;
            existing.AppKind = appKind;
            existing.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new { ok = true });
    }

    [HttpPost("unregister")]
    public async Task<IActionResult> Unregister([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Unauthorized();
        }

        string token = (request.Token ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return BadRequest(new { error = "رمز الجهاز مطلوب." });
        }

        NativePushDevice? existing = await _db.NativePushDevices
            .FirstOrDefaultAsync(d => d.Token == token && d.UserId == user.Id, cancellationToken);
        if (existing != null)
        {
            _db.NativePushDevices.Remove(existing);
            await _db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new { ok = true });
    }

    private static string NormalizePlatform(string? platform)
    {
        string value = (platform ?? "android").Trim().ToLowerInvariant();
        return value is "ios" or "android" or "web" ? value : "android";
    }
}

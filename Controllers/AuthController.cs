using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;
using AppUser = UniSphere.Api.Models.User;

namespace UniSphere.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokens;
    private readonly IValidator<RegisterRequest> _registerValidator;
    private readonly IMemoryCache _cache;

    // Brute-force guard keyed by email: Blazor logs in server-side from 127.0.0.1, so an IP limit would lump every user together.
    private const int MaxFailedLogins = 5;
    private static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);

    public AuthController(AppDbContext db, TokenService tokens, IValidator<RegisterRequest> registerValidator, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
        _tokens = tokens;
        _registerValidator = registerValidator;
    }

    private static AuthUserDto ToDto(AppUser u) =>
        new(u.Id, u.FullName, u.Email, (int)u.Role, u.Role.ToString(), u.Major, u.AvatarUrl);

    private AuthResponse BuildResponse(AppUser user)
    {
        var (token, expires) = _tokens.Create(user);
        return new AuthResponse(token, expires, ToDto(user));
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest req)
    {
        var validation = await _registerValidator.ValidateAsync(req);
        if (!validation.IsValid)
            return BadRequest(new ValidationProblemDetails(validation.ToDictionary())
            {
                Title = "One or more validation errors occurred.",
                Status = StatusCodes.Status400BadRequest
            });

        var email = (req.Email ?? "").Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email))
            return Conflict("This email is already registered.");

        if (!RegistrationRules.TryParseUserType(req.Role, out var userType))
            return BadRequest("Role must be Student, Doctor or Graduate.");
        // UserType has no Admin member, so Admin can never be registered here.
        var role = RegistrationRules.ToUserRole(userType);

        int? universityId = null;
        if (req.UniversityId.HasValue)
        {
            if (!await _db.Universities.AnyAsync(u => u.Id == req.UniversityId.Value))
                return BadRequest("Selected university does not exist.");
            universityId = req.UniversityId.Value;
        }

        var fullName = string.Join(" ", new[] { req.FirstName?.Trim(), req.MiddleName?.Trim(), req.LastName?.Trim() }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var user = new AppUser
        {
            FirstName = req.FirstName?.Trim() ?? "",
            MiddleName = string.IsNullOrWhiteSpace(req.MiddleName) ? null : req.MiddleName.Trim(),
            LastName = req.LastName?.Trim() ?? "",
            FullName = fullName,
            PhoneNumber = req.PhoneNumber?.Trim() ?? "",
            Email = email,
            Address = req.Address?.Trim() ?? "",
            Gender = req.Gender.Trim(),
            Age = req.Age,
            Major = string.IsNullOrWhiteSpace(req.Department) ? "Undeclared" : req.Department.Trim(),
            Department = req.Department?.Trim() ?? "",
            UniversityId = universityId,
            AcademicYear = req.AcademicYear,
            Specialization = string.IsNullOrWhiteSpace(req.Specialization) ? null : req.Specialization.Trim(),
            GraduatedFrom = string.IsNullOrWhiteSpace(req.GraduatedFrom) ? null : req.GraduatedFrom.Trim(),
            GraduationYear = req.GraduationYear,
            PasswordHash = PasswordService.Hash(req.Password),
            Role = role,
            RoleVerified = role != UserRole.Doctor // anyone can say they are a doctor; an admin confirms it
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        // Empty academic record + welcome items so the dashboard works for a brand-new student / graduate.
        if (role is UserRole.Student or UserRole.Graduate)
            _db.SemesterRecords.Add(new SemesterRecord { UserId = user.Id, Label = "Current semester", IsCurrent = true });
        _db.Notifications.Add(new Notification { UserId = user.Id, Title = "Welcome to UniSphere 360+", Body = "Your account is ready. Explore your dashboard." });
        _db.Activities.Add(new ActivityItem { UserId = user.Id, Kind = "announcement", Message = "Welcome to UniSphere 360+" });
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Method = HttpContext.Request.Method,
            Path = HttpContext.Request.Path.Value ?? "/api/auth/register",
            StatusCode = StatusCodes.Status200OK,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "",
            UserAgent = HttpContext.Request.Headers.UserAgent.ToString()
        });
        await _db.SaveChangesAsync();

        return Ok(BuildResponse(user));
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req)
    {
        var email = (req.Email ?? "").Trim().ToLowerInvariant();
        var failKey = "login-fail:" + email;
        if (_cache.TryGetValue(failKey, out int fails) && fails >= MaxFailedLogins)
            return StatusCode(StatusCodes.Status429TooManyRequests, "Too many failed sign-in attempts. Try again in 15 minutes.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

        if (user is null || user.IsDeleted || string.IsNullOrEmpty(req.Password) || !PasswordService.Verify(req.Password, user.PasswordHash))
        {
            _cache.Set(failKey, fails + 1, LockoutWindow);
            return Unauthorized("Invalid email or password.");
        }
        _cache.Remove(failKey);

        if (!user.IsActive)
            return StatusCode(StatusCodes.Status403Forbidden, "This account has been deactivated. Contact an administrator.");

        if (req.RoleId is not null && req.RoleId != (int)user.Role)
            return Unauthorized("This account is not registered with the selected role.");

        user.LastLoginAtUtc = DateTime.UtcNow;
        _db.LoginRecords.Add(new LoginRecord { UserId = user.Id });
        await _db.SaveChangesAsync();

        return Ok(BuildResponse(user));
    }

    // Google / GitHub / Facebook sign-in: the browser signs in with Firebase and sends us its ID token.
    [AllowAnonymous]
    [HttpPost("firebase")]
    public async Task<ActionResult<AuthResponse>> FirebaseLogin(FirebaseLoginRequest req, [FromServices] IFirebaseTokenVerifier verifier)
    {
        if (!verifier.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Social sign-in is not set up on this server.");

        FirebaseIdentity? identity;
        try { identity = await verifier.VerifyAsync(req.IdToken ?? ""); }
        catch { return StatusCode(StatusCodes.Status503ServiceUnavailable, "Could not reach Google to check the sign-in. Try again."); }
        if (identity is null) return Unauthorized("The sign-in could not be verified. Try again.");

        var email = (identity.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0)
            return BadRequest("That account doesn't share an email address. Make your email visible on it, or sign in another way.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is not null)
        {
            if (user.IsDeleted) return Unauthorized("This account no longer exists. Contact an administrator.");
            // Only a provider-verified email may unlock an existing account, or anyone could claim it.
            if (!identity.EmailVerified)
                return Conflict("An account with this email already exists. Sign in with your password, or use Google with the same email.");
            if (!user.IsActive)
                return StatusCode(StatusCodes.Status403Forbidden, "This account has been deactivated. Contact an administrator.");
        }
        else
        {
            var parts = (identity.Name ?? "").Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0] : email.Split('@')[0];
            var last = parts.Length > 1 ? parts[1] : "";
            user = new AppUser
            {
                FirstName = first,
                LastName = last,
                FullName = $"{first} {last}".Trim(),
                Email = email,
                Major = "Undeclared",
                Role = UserRole.Student,
                // No usable password: this account signs in through its provider only.
                PasswordHash = PasswordService.Hash(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)))
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            _db.SemesterRecords.Add(new SemesterRecord { UserId = user.Id, Label = "Current semester", IsCurrent = true });
            _db.Notifications.Add(new Notification { UserId = user.Id, Title = "Welcome to UniSphere 360+", Body = "Your account is ready. Pick your university and subjects to get started." });
        }

        user.LastLoginAtUtc = DateTime.UtcNow;
        _db.LoginRecords.Add(new LoginRecord { UserId = user.Id });
        await _db.SaveChangesAsync();
        return Ok(BuildResponse(user));
    }

    // The setup page this account still has to finish (null when done); the layout sends users there.
    // A fresh token from the account as it is now (after an admin confirms a doctor, say).
    [Authorize]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh()
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == User.GetUserId());
        if (user is null || user.IsDeleted || !user.IsActive) return Unauthorized();
        return Ok(BuildResponse(user));
    }

    [Authorize]
    [HttpGet("setup-status")]
    public async Task<SetupStatusDto> SetupStatus([FromServices] AccountSetupService setup, CancellationToken ct) =>
        new(await setup.NextStepAsync(User.GetUserId(), ct));

    [Authorize]
    [HttpPost("complete-signup")]
    public async Task<ActionResult<AuthResponse>> CompleteSignup(CompleteSignupRequest req, [FromServices] AccountSetupService setup, CancellationToken ct)
    {
        var (session, error) = await setup.CompleteSignupAsync(User.GetUserId(), req, ct);
        return error is not null ? BadRequest(new { message = error }) : Ok(session);
    }

    [AllowAnonymous]
    [HttpGet("roles")]
    public async Task<IReadOnlyList<RoleDto>> Roles() =>
        await _db.Roles.AsNoTracking().OrderBy(r => r.Id).Select(r => new RoleDto(r.Id, r.Name)).ToListAsync();

    [AllowAnonymous]
    [HttpGet("universities")]
    public async Task<IReadOnlyList<UniversityDto>> Universities() =>
        await _db.Universities.AsNoTracking().OrderBy(u => u.Name)
            .Select(u => new UniversityDto(u.Id, u.Name, u.Logo)).ToListAsync();

    [AllowAnonymous]
    [HttpGet("roles/{roleId:int}")]
    public async Task<ActionResult<RoleDto>> RoleById(int roleId)
    {
        var role = await _db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId);
        return role is null ? NotFound($"Role {roleId} not found.") : new RoleDto(role.Id, role.Name);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<AuthUserDto>> Me()
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == User.GetUserId());
        return user is null ? Unauthorized() : ToDto(user);
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest req)
    {
        if (string.IsNullOrEmpty(req.NewPassword) || req.NewPassword.Length < 8)
            return BadRequest("New password must be at least 8 characters.");

        var user = await _db.Users.FindAsync(User.GetUserId());
        if (user is null) return Unauthorized();
        if (!PasswordService.Verify(req.CurrentPassword ?? "", user.PasswordHash))
            return BadRequest("Current password is incorrect.");

        user.PasswordHash = PasswordService.Hash(req.NewPassword);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Method = HttpContext.Request.Method,
            Path = HttpContext.Request.Path.Value ?? "/api/auth/change-password",
            StatusCode = StatusCodes.Status204NoContent,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "",
            UserAgent = HttpContext.Request.Headers.UserAgent.ToString()
        });
        await _db.SaveChangesAsync();
        return NoContent();
    }
}

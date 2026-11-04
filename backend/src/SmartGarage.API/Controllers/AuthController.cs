using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartGarage.API.Extensions;
using SmartGarage.Application.Common;
using SmartGarage.Application.Dtos.Auth;
using SmartGarage.Application.Services;

namespace SmartGarage.API.Controllers;

/// <summary>
/// Registration, sign-in and password recovery.
/// <para>
/// Registration and sign-in are anonymous, as the instructions allow. So is password recovery,
/// because its user is by definition someone who cannot sign in, and the instructions require
/// it in the mobile application. All four are rate limited per address. Renewing a session is
/// not anonymous: it needs the session's own access token, expired or not. Credentials always
/// travel in the POST body, never in the URL.
/// </para>
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth)
    {
        _auth = auth;
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Anonymous)]
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await _auth.RegisterAsync(request, ct));

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Anonymous)]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await _auth.LoginAsync(request, ct));

    [Authorize(AuthenticationSchemes = AuthSchemes.RefreshSession)]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct) =>
        Ok(await _auth.RefreshAsync(request, ct));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await _auth.LogoutAsync(ct);
        return NoContent();
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Anonymous)]
    [HttpPost("forgot-password")]
    public async Task<ActionResult<MessageResponse>> ForgotPassword(
        ForgotPasswordRequest request,
        CancellationToken ct)
    {
        await _auth.ForgotPasswordAsync(request, ct);

        return Ok(new MessageResponse(
            "Ako nalog postoji, na njegovu e-mail adresu je poslan kod za promjenu lozinke."));
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Anonymous)]
    [HttpPost("reset-password")]
    public async Task<ActionResult<MessageResponse>> ResetPassword(
        ResetPasswordRequest request,
        CancellationToken ct)
    {
        await _auth.ResetPasswordAsync(request, ct);

        return Ok(new MessageResponse(
            "Lozinka je uspješno promijenjena. Prijavite se novom lozinkom."));
    }

    [HttpPost("change-password")]
    public async Task<ActionResult<MessageResponse>> ChangePassword(
        ChangePasswordRequest request,
        CancellationToken ct)
    {
        await _auth.ChangePasswordAsync(request, ct);

        return Ok(new MessageResponse("Lozinka je uspješno promijenjena."));
    }
}

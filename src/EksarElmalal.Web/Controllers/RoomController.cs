using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Models;
using EksarElmalal.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using QRCoder;

namespace EksarElmalal.Web.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RoomController(GameService game, RoomCodeGuard guard, IOptions<GameLimits> limits) : Controller
{
    /// <summary>The page the whole game is played on, or the way in for someone who has the link but is not playing yet.</summary>
    [HttpGet("/r/{code}")]
    public async Task<IActionResult> Index(string code, CancellationToken ct)
    {
        if (RoomCode.Clean(code) is not { } roomCode) return HomeController.RoomNotFound(this);

        if (User.GetVisitorId() is { } visitor)
        {
            try
            {
                var view = await game.GetViewAsync(roomCode, visitor, ct);
                if (view.State.Phase is "lobby" or "playing") return View(view);

                // This visitor's own game is over. The code may already belong to a new room they were invited to.
                if (await game.FindInvitationAsync(roomCode, visitor, ct) is null && view.State.ResultsId is { } id)
                    return RedirectToAction("Results", "Home", new { id });
            }
            catch (SessionNotFoundException)
            {
                // Not playing here yet, so offer to join below.
            }
        }

        return await JoinPageAsync(roomCode, null, null, ct);
    }

    [HttpPost("/r/{code}/join")]
    [EnableRateLimiting(RateLimits.Create)]
    public async Task<IActionResult> Join(string code, string? nickname, CancellationToken ct)
    {
        if (RoomCode.Clean(code) is not { } roomCode) return HomeController.RoomNotFound(this);
        if (!guard.CanTry(HttpContext)) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var visitor = await game.GetOrAddVisitorAsync(User.GetVisitorId(), ct);
            await game.JoinAsync(roomCode, visitor, nickname, ct);
            await HttpContext.SignInVisitorAsync(visitor);
            return RedirectToAction("Index", new { code = roomCode });
        }
        catch (GameRuleException e)
        {
            Response.StatusCode = StatusCodes.Status409Conflict;
            return await JoinPageAsync(roomCode, nickname, GameMessages.For(e.Error, limits.Value), ct);
        }
        catch (SessionNotFoundException)
        {
            guard.CountWrongCode(HttpContext);
            return HomeController.RoomNotFound(this);
        }
    }

    /// <summary>A QR code for the room's link. It holds nothing beyond the code already in this address.</summary>
    [HttpGet("/r/{code}/qr.svg")]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Client)]
    public IActionResult Qr(string code)
    {
        if (RoomCode.Clean(code) is not { } roomCode) return NotFound();

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(Url.Action("Index", "Room", new { code = roomCode }, Request.Scheme)!, QRCodeGenerator.ECCLevel.M);
        using var qr = new SvgQRCode(data);
        return Content(qr.GetGraphic(8, "#17123A", "#FFFFFF", sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute), "image/svg+xml");
    }

    private async Task<IActionResult> JoinPageAsync(string roomCode, string? nickname, string? error, CancellationToken ct)
    {
        if (!guard.CanTry(HttpContext)) return StatusCode(StatusCodes.Status429TooManyRequests);
        if (await game.FindInvitationAsync(roomCode, User.GetVisitorId(), ct) is not { } invitation)
        {
            guard.CountWrongCode(HttpContext);
            return HomeController.RoomNotFound(this);
        }

        ViewData["Code"] = roomCode;
        ViewData["Nickname"] = nickname ?? invitation.PreviousName;
        ViewData["Error"] = error;
        return View("Join", invitation);
    }
}

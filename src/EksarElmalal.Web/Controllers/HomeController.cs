using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Web.Controllers;

public sealed class HomeController(GameService game, IOptions<GameLimits> limits) : Controller
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["OpenRoom"] = User.GetVisitorId() is { } visitor ? await game.FindOpenRoomAsync(visitor, ct) : null;
        return View();
    }

    /// <summary>Takes a code typed on the home page to its room.</summary>
    [HttpGet("/join")]
    public IActionResult Join(string? code)
    {
        if (RoomCode.Clean(code) is { } roomCode) return RedirectToAction("Index", "Room", new { code = roomCode });

        Response.StatusCode = StatusCodes.Status400BadRequest;
        ViewData["Error"] = $"الكود {limits.Value.RoomCodeLength} حروف وأرقام. راجعه وجرّب تاني.";
        return View("Index");
    }

    [HttpGet("/new")]
    public IActionResult New() => View(new NewGameForm());

    [HttpPost("/new")]
    public async Task<IActionResult> New(NewGameForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Refuse(GameError.InvalidSettings);
        try
        {
            var visitor = await game.GetOrAddVisitorAsync(User.GetVisitorId(), ct);
            var code = await game.CreateAsync(form.ToSettings(), form.Nickname, visitor, ct);
            await HttpContext.SignInVisitorAsync(visitor);
            return RedirectToAction("Index", "Room", new { code });
        }
        catch (GameRuleException e)
        {
            return Refuse(e.Error);
        }

        ViewResult Refuse(GameError error)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            ViewData["Error"] = GameMessages.For(error, limits.Value);
            return View("New", form);
        }
    }

    [HttpGet("/results/{id}")]
    public async Task<IActionResult> Results(string id, CancellationToken ct) =>
        PublicId.TryParse(id, null, out var sessionId) && await game.GetResultsAsync(sessionId, ct) is { } board
            ? View(board)
            : RoomNotFound(this);

    [Route("/error")]
    [IgnoreAntiforgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error() => View();

    internal static ViewResult RoomNotFound(Controller controller)
    {
        controller.Response.StatusCode = StatusCodes.Status404NotFound;
        return controller.View("RoomNotFound");
    }
}

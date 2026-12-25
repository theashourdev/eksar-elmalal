using System.Globalization;
using EksarElmalal.Application.Questions;
using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Models;
using EksarElmalal.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Web.Controllers;

public sealed class HomeController(GameService game, QuestionLibrary library, IOptions<GameLimits> limits) : Controller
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
    public async Task<IActionResult> New(CancellationToken ct) =>
        // People who wrote questions want to see them, so mix them in unless told otherwise.
        View(new NewGameForm { QuestionMix = await CountOwnQuestionsAsync(ct) > 0 ? QuestionMix.Both : QuestionMix.BankOnly });

    [HttpPost("/new")]
    [EnableRateLimiting(RateLimits.Create)]
    public async Task<IActionResult> New(NewGameForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await RefuseAsync(GameError.InvalidSettings);
        try
        {
            var visitor = await game.GetOrAddVisitorAsync(User.GetVisitorId(), ct);
            var code = await game.CreateAsync(form.ToSettings(), form.Nickname, visitor, ct);
            await HttpContext.SignInVisitorAsync(visitor);
            return RedirectToAction("Index", "Room", new { code });
        }
        catch (GameRuleException e)
        {
            return await RefuseAsync(e.Error);
        }

        async Task<ViewResult> RefuseAsync(GameError error)
        {
            await CountOwnQuestionsAsync(ct);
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

    /// <summary>Shown in place of a request that failed, whatever its method was.</summary>
    [Route("/error/{status:int}")]
    [IgnoreAntiforgeryToken]
    [DisableRateLimiting]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error()
    {
        // Not a parameter: binding one would read the form again, and a form that is too large is why we may be here.
        return View(int.Parse((string)RouteData.Values["status"]!, CultureInfo.InvariantCulture));
    }

    /// <summary>Also tells the form, which offers own questions only to people who have some.</summary>
    private async Task<int> CountOwnQuestionsAsync(CancellationToken ct)
    {
        var count = await game.FindVisitorAsync(User.GetVisitorId(), ct) is { } visitor ? await library.CountAsync(visitor.Id, ct) : 0;
        ViewData["OwnQuestions"] = count;
        return count;
    }

    internal static ViewResult RoomNotFound(Controller controller)
    {
        controller.Response.StatusCode = StatusCodes.Status404NotFound;
        return controller.View("RoomNotFound");
    }
}

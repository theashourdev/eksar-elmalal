using EksarElmalal.Application.Questions;
using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Models;
using EksarElmalal.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Web.Controllers;

/// <summary>A visitor's own questions. Every action works only on the questions of whoever holds the cookie.</summary>
[Route("/questions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class QuestionsController(GameService game, QuestionLibrary library, IOptions<GameLimits> limits) : Controller
{
    private const int MaxFileBytes = 2 * 1024 * 1024;

    // Above the file limit, so a file that is a little too big still gets a proper message.
    private const int MaxImportRequestBytes = 4 * 1024 * 1024;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View("Index", await ListAsync(ct));

    [HttpGet("new")]
    public IActionResult New() => View(new QuestionForm());

    [HttpPost("new")]
    [EnableRateLimiting(RateLimits.Create)]
    [RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> New(QuestionForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Refuse(QuestionMessages.For(QuestionError.UnknownType));
        try
        {
            var draft = form.ToDraft();
            await library.AddAsync((await SignInAsync(ct)).Id, draft, ct);
        }
        catch (InvalidQuestionException e)
        {
            return Refuse(QuestionMessages.For(e.Errors[0]));
        }
        catch (GameRuleException e)
        {
            return Refuse(GameMessages.For(e.Error, limits.Value));
        }

        TempData["Notice"] = "السؤال اتضاف.";
        return RedirectToAction("Index");

        ViewResult Refuse(string error)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            ViewData["Error"] = error;
            return View("New", form);
        }
    }

    [HttpPost("{id}/delete")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        // Someone else's question looks the same as one that is already gone.
        if (PublicId.TryParse(id, null, out var questionId)
            && await game.FindVisitorAsync(User.GetVisitorId(), ct) is { } visitor
            && await library.DeleteAsync(visitor.Id, questionId, ct))
            TempData["Notice"] = "السؤال اتمسح.";
        return RedirectToAction("Index");
    }

    [HttpPost("import")]
    [EnableRateLimiting(RateLimits.Create)]
    [RequestSizeLimit(MaxImportRequestBytes)]
    public async Task<IActionResult> Import(IFormFile? file, CancellationToken ct)
    {
        if (file is not { Length: > 0 }) return await RefuseAsync(QuestionMessages.FileMissing);
        if (file.Length > MaxFileBytes) return await RefuseAsync(QuestionMessages.FileTooLarge);
        try
        {
            await using var pack = file.OpenReadStream();
            var result = await library.ImportAsync((await SignInAsync(ct)).Id, pack, ct);
            TempData["Notice"] = $"اتضاف من الملف: {result.Added}. موجود عندك قبل كده: {result.AlreadyOwned}.";
            return RedirectToAction("Index");
        }
        catch (QuestionPackException e)
        {
            return await RefuseAsync(QuestionMessages.For(e));
        }
        catch (GameRuleException e)
        {
            return await RefuseAsync(GameMessages.For(e.Error, limits.Value));
        }

        async Task<IActionResult> RefuseAsync(string error)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            ViewData["Error"] = error;
            return await Index(ct);
        }
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(CancellationToken ct) =>
        File(QuestionPackWriter.Write(await ListAsync(ct)), "application/json", "eksar-elmalal-questions.json");

    private async Task<IReadOnlyList<Question>> ListAsync(CancellationToken ct) =>
        await game.FindVisitorAsync(User.GetVisitorId(), ct) is { } visitor ? await library.ListAsync(visitor.Id, ct) : [];

    private async Task<Visitor> SignInAsync(CancellationToken ct)
    {
        var visitor = await game.GetOrAddVisitorAsync(User.GetVisitorId(), ct);
        await HttpContext.SignInVisitorAsync(visitor);
        return visitor;
    }
}

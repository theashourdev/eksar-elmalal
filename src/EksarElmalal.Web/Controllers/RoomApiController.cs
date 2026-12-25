using EksarElmalal.Application.Sessions;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Web.Controllers;

[ApiController]
[Authorize]
[Route("/api/rooms/{code}")]
[RequestSizeLimit(4096)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[TypeFilter<GameErrorFilter>]
public sealed class RoomApiController(GameService game) : ControllerBase
{
    private PublicId Visitor => User.GetVisitorId() ?? throw new SessionNotFoundException();

    [HttpGet]
    public Task<SessionState> Get(string code, CancellationToken ct) => game.GetStateAsync(Clean(code), Visitor, ct);

    [HttpPost("players")]
    public Task<SessionState> AddPlayer(string code, AddPlayerRequest request, CancellationToken ct) =>
        game.AddPlayerAsync(Clean(code), Visitor, request.Nickname, ct);

    [HttpPost("players/{playerId}/remove")]
    public Task<SessionState> RemovePlayer(string code, string playerId, CancellationToken ct) =>
        game.RemovePlayerAsync(Clean(code), Visitor, playerId, ct);

    [HttpPost("start")]
    public Task<SessionState> Start(string code, CancellationToken ct) => game.StartAsync(Clean(code), Visitor, ct);

    [HttpPost("votes")]
    public Task<SessionState> Vote(string code, VoteRequest request, CancellationToken ct) =>
        game.VoteAsync(Clean(code), Visitor, request, ct);

    [HttpPost("reveal")]
    public Task<SessionState> Reveal(string code, RoundRequest request, CancellationToken ct) =>
        game.RevealAsync(Clean(code), Visitor, request.RoundNo, ct);

    [HttpPost("next")]
    public Task<SessionState> Next(string code, RoundRequest request, CancellationToken ct) =>
        game.NextRoundAsync(Clean(code), Visitor, request.RoundNo, ct);

    [HttpPost("end")]
    public Task<SessionState> End(string code, CancellationToken ct) => game.EndAsync(Clean(code), Visitor, ct);

    private static string Clean(string code) => RoomCode.Clean(code) ?? throw new SessionNotFoundException();
}

/// <summary>Turns refusals into a stable code for clients and a message for people.</summary>
internal sealed class GameErrorFilter(IOptions<GameLimits> limits) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var (status, error) = context.Exception switch
        {
            GameRuleException e => (StatusCodes.Status409Conflict, new ApiError(CodeOf(e.Error), GameMessages.For(e.Error, limits.Value))),
            SessionNotFoundException => (StatusCodes.Status404NotFound, new ApiError("notFound", GameMessages.RoomNotFound)),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, new ApiError("conflict", GameMessages.TryAgain)),
            _ => (0, null!),
        };
        if (status == 0) return;

        context.Result = new ObjectResult(error) { StatusCode = status };
        context.ExceptionHandled = true;
    }

    private static string CodeOf(GameError error) =>
        System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(error.ToString());
}

using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Web.Identity;
using Microsoft.AspNetCore.Mvc;

namespace EksarElmalal.Web.Controllers;

public sealed class RoomController(GameService game) : Controller
{
    /// <summary>The page the whole game is played on. Its script draws whatever the state says.</summary>
    [HttpGet("/r/{code}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Index(string code, CancellationToken ct)
    {
        if (RoomCode.Clean(code) is not { } roomCode || User.GetVisitorId() is not { } visitor)
            return HomeController.RoomNotFound(this);

        try
        {
            var state = await game.GetStateAsync(roomCode, visitor, ct);
            return state.Phase switch
            {
                "finished" => RedirectToAction("Results", "Home", new { id = state.ResultsId }),
                "abandoned" => HomeController.RoomNotFound(this),
                _ => View(state),
            };
        }
        catch (SessionNotFoundException)
        {
            return HomeController.RoomNotFound(this);
        }
    }
}

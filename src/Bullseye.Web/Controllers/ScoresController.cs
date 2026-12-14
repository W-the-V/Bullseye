using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

[Authorize, MembersOnly, Route("scores")]
public class ScoresController(ScoreService rounds) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default) => View(await rounds.GetAsync(UserId, page, ct));

    [HttpGet("new")]
    public IActionResult Create() => View(new RoundForm { Day = DateOnly.FromDateTime(DateTime.UtcNow) });

    [HttpPost("new"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Create(RoundForm form)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var round = form.ToRound(UserId);
        if (!await rounds.CreateAsync(round))
        {
            ModelState.AddModelError("", "You have reached the limit of 500 sessions. Delete some old ones first.");
            return View(form);
        }

        return RedirectToAction(nameof(Round), new { id = round.Id });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Round(int id, int? end, CancellationToken ct)
    {
        if (await rounds.FindAsync(UserId, id, ct) is not { } round)
        {
            return NotFound();
        }

        var done = round.Arrows.Select(a => a.End).ToHashSet();
        var next = Enumerable.Range(1, round.EndCount).FirstOrDefault(e => !done.Contains(e));
        return View(new RoundPage(round, ScoreService.Summarize(round), end is >= 1 && end <= round.EndCount ? end.Value : next));
    }

    [HttpPost("{id:int}/ends/{end:int}"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> SaveEnd(int id, int end, List<string?> scores, List<string?> positions)
    {
        var arrows = EndForm.Read(scores, positions);
        var saved = arrows is not null && await rounds.SaveEndAsync(UserId, id, end, arrows);
        if (!saved)
        {
            Notify(false, "Not saved. Enter a score for every arrow.");
        }

        return RedirectToAction(nameof(Round), saved ? new { id } : new { id, end });
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        await rounds.DeleteAsync(UserId, id);
        Notify(true, "Session deleted.");
        return RedirectToAction(nameof(Index));
    }
}

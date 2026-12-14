using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bullseye.Web.Controllers;

[Authorize, MembersOnly, Route("account/addresses")]
public class AddressesController(AddressService addresses) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await addresses.GetAsync(UserId, ct));

    [HttpGet("new")]
    public IActionResult Create() => View("Form", new AddressForm());

    [HttpPost("new")]
    public Task<IActionResult> Create(AddressForm form) => SaveAsync(null, form);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct) =>
        await addresses.FindAsync(UserId, id, ct) is { } saved
            ? View("Form", AddressForm.From<AddressForm>(saved.Address, f => (f.Id, f.IsAlreadyDefault) = (id, saved.IsDefault)))
            : NotFound();

    [HttpPost("{id:int}")]
    public Task<IActionResult> Edit(int id, AddressForm form) => SaveAsync(id, form);

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        await addresses.DeleteAsync(UserId, id);
        Notify(true, "Address deleted.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(int? id, AddressForm form)
    {
        form.Id = id;
        if (!ModelState.IsValid)
        {
            form.IsAlreadyDefault = id is { } saving && await addresses.FindAsync(UserId, saving) is { IsDefault: true };
            return View("Form", form);
        }

        var saved = await addresses.SaveAsync(UserId, id, form.ToAddress(), form.IsDefault);
        Notify(saved, saved ? "Address saved." : "Not saved. You may have reached the limit of 10 addresses.");
        return RedirectToAction(nameof(Index));
    }
}

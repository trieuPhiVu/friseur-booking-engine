using FriseurBooking.Application.Interfaces;
using FriseurBooking.WebApi.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace FriseurBooking.WebApi.Controllers;

[ApiController]
[Route("api/v1/public/[controller]")]
public class CatalogController(IPublicCatalogService catalogService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAvailableServices()
    {
        var result = await catalogService.GetAvailableServicesAsync();
        return result.ToActionResult();
    }
}
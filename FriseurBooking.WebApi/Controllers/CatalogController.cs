using FriseurBooking.Application.Interfaces;
using FriseurBooking.WebApi.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace FriseurBooking.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class CatalogController : ControllerBase
{
    private readonly IPublicCatalogService  _catalogService;

    public CatalogController(IPublicCatalogService catalogService)
    {
        _catalogService = catalogService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAvailableServices()
    {
        var result = await _catalogService.GetAvailableServicesAsync();
        return result.ToActionResult();
    }
}`
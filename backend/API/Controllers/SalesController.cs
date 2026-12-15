using System.Security.Claims;
using SteelTrack.Api.Hubs;
using SteelTrack.Application.Common;
using SteelTrack.Application.DTOs.Sales;
using SteelTrack.Application.Exceptions;
using SteelTrack.Application.Interfaces;
using SteelTrack.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace SteelTrack.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SalesController : ControllerBase
{
    private readonly ISaleService _saleService;
    private readonly IHubContext<SteelTrackHub>? _hubContext;

    public SalesController(ISaleService saleService, IHubContext<SteelTrackHub>? hubContext = null)
    {
        _saleService = saleService;
        _hubContext = hubContext;
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string Role => User.FindFirstValue(ClaimTypes.Role)!;

    [HttpGet]
    public async Task<ActionResult> GetAll(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? branch,
        CancellationToken cancellationToken,
        [FromQuery] bool history = false,
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 50,
        [FromQuery] bool includeArchived = false,
        [FromQuery] Guid? cashierId = null,
        [FromQuery] int? paymentMethod = null,
        [FromQuery] int? status = null,
        [FromQuery] string? search = null)
    {
        if (history && page.HasValue)
        {
            var paged = await _saleService.GetHistoryPagedAsync(
                from,
                to,
                page.Value,
                pageSize,
                includeArchived,
                cashierId,
                paymentMethod,
                status,
                search,
                UserId,
                Role,
                cancellationToken);
            return Ok(ApiResponse<SalesHistoryPageDto>.Ok(paged));
        }

        var sales = history
            ? await _saleService.GetHistoryAsync(from, to, UserId, Role, cancellationToken)
            : await _saleService.GetAllAsync(from, to, branch, UserId, Role, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<SaleDto>>.Ok(sales));
    }

    [HttpGet("by-number/{saleNumber}")]
    public async Task<ActionResult<ApiResponse<SaleDto>>> GetBySaleNumber(string saleNumber, CancellationToken cancellationToken)
    {
        var sale = await _saleService.GetBySaleNumberAsync(saleNumber, UserId, Role, cancellationToken);
        if (sale is null)
            return NotFound(ApiResponse<SaleDto>.Fail("Sale not found"));
        return Ok(ApiResponse<SaleDto>.Ok(sale));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<SaleDto>>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var sale = await _saleService.GetByIdAsync(id, UserId, Role, cancellationToken);
        return Ok(ApiResponse<SaleDto>.Ok(sale));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<SaleDto>>> Create([FromBody] CreateSaleRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var sale = await _saleService.CreateAsync(request, UserId, cancellationToken);
            if (_hubContext != null)
            {
                try
                {
                    await _hubContext.Clients.All.SendAsync("SaleCompleted", new
                    {
                        saleId = sale.Id.ToString(),
                        branch = sale.Branch ?? request.Branch ?? string.Empty,
                        totalAmount = sale.TotalAmount,
                        cashierName = sale.CashierName ?? string.Empty,
                        timestamp = DateTime.UtcNow
                    }, cancellationToken);

                    await _hubContext.Clients.All.SendAsync("InventoryChanged", new
                    {
                        productId = string.Empty,
                        branchId = sale.Branch ?? request.Branch ?? string.Empty,
                        newQuantity = 0,
                        timestamp = DateTime.UtcNow
                    }, cancellationToken);
                }
                catch { /* Non-fatal SignalR broadcast error */ }
            }
            return Ok(ApiResponse<SaleDto>.Ok(sale, "Sale completed"));
        }
        catch (AppException ex)
        {
            return BadRequest(ApiResponse<SaleDto>.Fail(ex.Message));
        }
        catch (DbUpdateException dbEx)
        {
            var detail = dbEx.InnerException?.Message ?? dbEx.Message;
            return BadRequest(ApiResponse<SaleDto>.Fail($"Database constraint error during checkout: {detail}"));
        }
        catch (Exception ex)
        {
            var detail = ex.InnerException?.Message ?? ex.Message;
            return StatusCode(500, ApiResponse<SaleDto>.Fail($"Transaction processing error: {detail}"));
        }
    }

    [HttpPost("{id:guid}/void")]
    [Authorize(Roles = RoleNames.Owner)]
    public async Task<ActionResult<ApiResponse<SaleDto>>> Void(
        Guid id,
        [FromBody] VoidSaleRequest request,
        CancellationToken cancellationToken)
    {
        var sale = await _saleService.VoidAsync(id, request, UserId, Role, cancellationToken);
        if (_hubContext != null)
        {
            try
            {
                await _hubContext.Clients.All.SendAsync("SaleCompleted", new
                {
                    saleId = sale.Id.ToString(),
                    branch = sale.Branch ?? string.Empty,
                    totalAmount = sale.TotalAmount,
                    cashierName = sale.CashierName ?? string.Empty,
                    timestamp = DateTime.UtcNow
                }, cancellationToken);
                await _hubContext.Clients.All.SendAsync("InventoryChanged", new
                {
                    productId = string.Empty,
                    branchId = sale.Branch ?? string.Empty,
                    newQuantity = 0,
                    timestamp = DateTime.UtcNow
                }, cancellationToken);
            }
            catch { /* Non-fatal SignalR broadcast error */ }
        }
        return Ok(ApiResponse<SaleDto>.Ok(sale, "Sale voided"));
    }

    [HttpPost("{id:guid}/correction")]
    [Authorize(Roles = RoleNames.Owner)]
    public async Task<ActionResult<ApiResponse<SaleDto>>> CreateCorrection(
        Guid id,
        [FromBody] CreateSaleRequest request,
        CancellationToken cancellationToken)
    {
        var sale = await _saleService.CreateCorrectionAsync(id, request, UserId, Role, cancellationToken);
        return Ok(ApiResponse<SaleDto>.Ok(sale, "Correction sale created"));
    }
}

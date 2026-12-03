using System.Security.Claims;
using SteelTrack.Application.Common;
using SteelTrack.Application.DTOs.Customers;
using SteelTrack.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SteelTrack.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _customerService;
    private readonly IReceivableExportService _exportService;

    public CustomersController(
        ICustomerService customerService,
        IReceivableExportService exportService)
    {
        _customerService = customerService;
        _exportService = exportService;
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string Role => User.FindFirstValue(ClaimTypes.Role)!;

    [HttpGet("summary")]
    public async Task<ActionResult<ApiResponse<CustomersSummaryDto>>> GetSummary(
        [FromQuery] string? search,
        [FromQuery] bool includeInactive = false,
        [FromQuery] string? branch = null,
        CancellationToken cancellationToken = default)
    {
        var summary = await _customerService.GetSummaryAsync(search, includeInactive, UserId, Role, branch, cancellationToken);
        return Ok(ApiResponse<CustomersSummaryDto>.Ok(summary));
    }

    [HttpGet]
    public async Task<ActionResult> GetAll(
        [FromQuery] CustomerListQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.Page > 0)
        {
            var paged = await _customerService.GetPagedAsync(query, UserId, Role, cancellationToken);
            return Ok(ApiResponse<PagedResult<CustomerDto>>.Ok(paged));
        }

        var list = await _customerService.GetAllAsync(query.Search, query.IncludeInactive, UserId, Role, query.Branch, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<CustomerDto>>.Ok(list));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<CustomerDto>>> GetById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await _customerService.GetByIdAsync(id, UserId, Role, cancellationToken);
        return Ok(ApiResponse<CustomerDto>.Ok(customer));
    }

    [HttpGet("{id:guid}/profile")]
    public async Task<ActionResult<ApiResponse<CustomerProfileDto>>> GetProfile(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var profile = await _customerService.GetProfileAsync(id, UserId, Role, cancellationToken);
        return Ok(ApiResponse<CustomerProfileDto>.Ok(profile));
    }

    [HttpGet("{id:guid}/ledger")]
    public async Task<ActionResult<ApiResponse<CustomerLedgerDetailDto>>> GetLedger(
        Guid id,
        [FromQuery] CustomerLedgerQuery query,
        CancellationToken cancellationToken = default)
    {
        var ledger = await _customerService.GetLedgerAsync(id, query, UserId, Role, cancellationToken);
        return Ok(ApiResponse<CustomerLedgerDetailDto>.Ok(ledger));
    }

    [HttpGet("{id:guid}/statement/export/pdf")]
    public async Task<IActionResult> ExportStatementPdf(Guid id, CancellationToken cancellationToken = default)
    {
        var bytes = await _exportService.ExportStatementPdfAsync(id, UserId, Role, cancellationToken);
        return File(bytes, "application/pdf", $"statement-{id}.pdf");
    }

    [HttpGet("payment-terms")]
    public ActionResult<ApiResponse<IReadOnlyList<object>>> GetPaymentTerms()
    {
        var terms = new[]
        {
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.Cod, code = "Cod", label = "Cash on Delivery (COD)", defaultDueDays = 0 },
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.Net7, code = "Net7", label = "Net 7 Days", defaultDueDays = 7 },
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.Net15, code = "Net15", label = "Net 15 Days", defaultDueDays = 15 },
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.Net30, code = "Net30", label = "Net 30 Days", defaultDueDays = 30 },
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.Net60, code = "Net60", label = "Net 60 Days", defaultDueDays = 60 },
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.ChequeBasis, code = "ChequeBasis", label = "Cheque Basis / PDC", defaultDueDays = 30 },
            new { value = (int)SteelTrack.Domain.Enums.SupplierPaymentTerms.Custom, code = "Custom", label = "Custom Terms", defaultDueDays = 30 },
        };
        return Ok(ApiResponse<IReadOnlyList<object>>.Ok(terms));
    }

    [HttpGet("next-code")]
    public async Task<ActionResult<ApiResponse<NextCustomerCodeDto>>> GetNextCode(CancellationToken cancellationToken)
    {
        var code = await _customerService.GetNextCustomerCodeAsync(cancellationToken);
        return Ok(ApiResponse<NextCustomerCodeDto>.Ok(new NextCustomerCodeDto { CustomerCode = code }));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<CustomerDto>>> Create(
        [FromBody] CreateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var created = await _customerService.CreateAsync(request, UserId, cancellationToken);
        return Ok(ApiResponse<CustomerDto>.Ok(created, "Customer created"));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ApiResponse<CustomerDto>>> Update(
        Guid id,
        [FromBody] UpdateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var updated = await _customerService.UpdateAsync(id, request, UserId, cancellationToken);
        return Ok(ApiResponse<CustomerDto>.Ok(updated, "Customer updated"));
    }
}

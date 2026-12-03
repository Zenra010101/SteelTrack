using SteelTrack.Infrastructure.Persistence;
using SteelTrack.Domain.Entities;
using SteelTrack.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace SteelTrack.Api;

internal static class AdminCli
{
    public static bool IsAdminCommand(string[] args) =>
        args.Length > 0 && args[0].Equals("admin", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        if (args.Length < 2)
        {
            PrintUsage();
            return 1;
        }

        var sub = args[1].ToLowerInvariant();
        return sub switch
        {
            "set-password" => await SetPasswordAsync(app, args),
            "disable-demo-users" => await DisableDemoUsersAsync(app),
            "inspect" => await InspectAsync(app),
            "db-counts" => await DbCountsAsync(app),
            "seed-sales" => await SeedSalesAsync(app, args),
            "seed-empty-and-today" => await SeedEmptyAndTodayAsync(app),
            "seed-today-and-stock" => await SeedTodayAndStockAsync(app, args),
            "seed-today-all-products" => await SeedTodayAllProductsAsync(app, args),
            _ => PrintUsage()
        };
    }

    private static async Task<int> InspectAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var branches = await db.Branches.AsNoTracking().ToListAsync();
        Console.WriteLine($"=== BRANCHES ({branches.Count}) ===");
        foreach (var b in branches)
        {
            var bpCount = await db.BranchProducts.CountAsync(bp => bp.BranchId == b.Id);
            Console.WriteLine($"Branch: {b.Name} (Code: {b.Code}, Id: {b.Id}) -> {bpCount} BranchProducts");
        }

        var users = await db.Users.Include(u => u.Role).Include(u => u.Branch).AsNoTracking().ToListAsync();
        Console.WriteLine($"\n=== USERS ({users.Count}) ===");
        foreach (var u in users)
        {
            Console.WriteLine($"User: {u.FullName} | Email: {u.Email} | Role: {u.Role?.Name} | Branch: {u.Branch?.Name ?? "None"} | Id: {u.Id}");
        }

        var salesCount = await db.Sales.CountAsync();
        var minDate = salesCount > 0 ? await db.Sales.MinAsync(s => s.CreatedAt) : (DateTime?)null;
        var maxDate = salesCount > 0 ? await db.Sales.MaxAsync(s => s.CreatedAt) : (DateTime?)null;
        Console.WriteLine($"\n=== SALES ({salesCount}) ===");
        Console.WriteLine($"Min Date: {minDate}, Max Date: {maxDate}");

        var customers = await db.Customers.AsNoTracking().Take(5).ToListAsync();
        Console.WriteLine($"\n=== CUSTOMERS (Sample {customers.Count}) ===");
        foreach (var c in customers)
        {
            Console.WriteLine($"Customer: {c.Name} (Id: {c.Id})");
        }

        var sampleBp = await db.BranchProducts
            .Include(bp => bp.Product)
            .Include(bp => bp.Branch)
            .Take(5)
            .AsNoTracking()
            .ToListAsync();
        Console.WriteLine($"\n=== SAMPLE BRANCH PRODUCTS ({sampleBp.Count}) ===");
        foreach (var bp in sampleBp)
        {
            Console.WriteLine($"Branch: {bp.Branch?.Name} | Product: {bp.Product?.Name} (Sku: {bp.Product?.Sku}) | Price: {bp.SellingPrice} | Cost: {bp.DefaultCostPrice}");
        }

        return 0;
    }

    private static async Task<int> DbCountsAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();

        var tables = new List<string>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY table_name;";
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                tables.Add(reader.GetString(0));
        }

        Console.WriteLine($"=== DATABASE TABLE ROW COUNTS ({tables.Count} tables) ===");
        foreach (var t in tables)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM \"{t}\";";
            var count = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            var marker = count == 0 ? " [EMPTY]" : "";
            Console.WriteLine($"{t,-38} : {count,8}{marker}");
        }

        return 0;
    }

    private static async Task<int> SeedSalesAsync(WebApplication app, string[] args)
    {
        var fromStr = GetOption(args, "--from") ?? "2026-05-01";
        var toStr = GetOption(args, "--to") ?? "2026-11-26";
        var clearExisting = args.Any(a => a.Equals("--clear-existing", StringComparison.OrdinalIgnoreCase) || a.Equals("--clean", StringComparison.OrdinalIgnoreCase));

        if (!DateTime.TryParse(fromStr, out var fromDate))
            fromDate = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        else
            fromDate = DateTime.SpecifyKind(fromDate, DateTimeKind.Utc);

        if (!DateTime.TryParse(toStr, out var toDate))
            toDate = new DateTime(2026, 11, 26, 23, 59, 59, DateTimeKind.Utc);
        else
            toDate = DateTime.SpecifyKind(toDate, DateTimeKind.Utc);

        Console.WriteLine("=== SEEDING SALES TABLES ===");
        Console.WriteLine($"Date Range: {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}");
        Console.WriteLine($"Clear Existing Sales: {clearExisting}");

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (clearExisting)
        {
            Console.WriteLine("Clearing existing sales, items, payments, return slips, and references...");
            await db.Database.ExecuteSqlRawAsync("""
                DELETE FROM "GoodsReturnSlipItems";
                DELETE FROM "GoodsReturnSlips";
                DELETE FROM "SalesReturnDeductions";
                DELETE FROM "SalePayments";
                DELETE FROM "SaleItems";
                DELETE FROM "SaleCheques";
                DELETE FROM "CustomerReceivables";
                DELETE FROM "Sales";
            """);
            Console.WriteLine("Existing sales cleared successfully.");
        }

        var branches = await db.Branches.Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        if (branches.Count == 0)
        {
            Console.Error.WriteLine("Error: No active branches found in database.");
            return 1;
        }

        var allUsers = await db.Users.Include(u => u.Role).Where(u => u.IsActive).ToListAsync();
        var defaultUser = allUsers.FirstOrDefault()
            ?? throw new InvalidOperationException("No active users found to assign sales to.");

        var customers = await db.Customers.Where(c => c.IsActive && !c.IsBlocked).ToListAsync();
        Console.WriteLine($"Loaded {branches.Count} active branches, {allUsers.Count} users, {customers.Count} customers.");

        // Load active branch products per branch
        var branchProductsMap = new Dictionary<Guid, List<BranchProduct>>();
        var productIndexMap = new Dictionary<Guid, int>();
        var seededProductIdsPerBranch = new Dictionary<Guid, HashSet<Guid>>();

        foreach (var branch in branches)
        {
            var bps = await db.BranchProducts
                .Include(bp => bp.Product)
                .Where(bp => bp.BranchId == branch.Id && bp.IsActive && bp.Product != null && bp.Product.IsActive)
                .ToListAsync();

            if (bps.Count == 0)
            {
                Console.WriteLine($"[Warning] Branch {branch.Name} has no BranchProducts!");
                continue;
            }

            // Deterministic shuffle per branch
            var rng = new Random(100 + branch.GetHashCode());
            bps = bps.OrderBy(_ => rng.Next()).ToList();

            branchProductsMap[branch.Id] = bps;
            productIndexMap[branch.Id] = 0;
            seededProductIdsPerBranch[branch.Id] = new HashSet<Guid>();
            Console.WriteLine($"Branch {branch.Name} ({branch.Code}): {bps.Count} active BranchProducts ready for sales seeding.");
        }

        var banks = new[] { "BDO Unibank", "BPI", "Metrobank", "Security Bank", "UnionBank", "RCBC" };
        var globalRng = new Random(42);

        var totalSalesCreated = 0;
        var totalItemsCreated = 0;
        var totalRevenueCreated = 0m;

        // Iterate month by month for performant batch saves
        var currentMonthStart = new DateTime(fromDate.Year, fromDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        while (currentMonthStart <= toDate)
        {
            var nextMonthStart = currentMonthStart.AddMonths(1);
            var monthEnd = nextMonthStart.AddTicks(-1);
            if (monthEnd > toDate) monthEnd = toDate;

            var dayStart = currentMonthStart < fromDate ? fromDate.Date : currentMonthStart.Date;
            var dayEnd = monthEnd.Date;

            Console.WriteLine($"\nGenerating sales for {currentMonthStart:yyyy-MM} ({dayStart:yyyy-MM-dd} to {dayEnd:yyyy-MM-dd})...");

            var monthSales = new List<Sale>();
            var monthItems = new List<SaleItem>();
            var monthPayments = new List<SalePayment>();

            for (var day = dayStart; day <= dayEnd; day = day.AddDays(1))
            {
                foreach (var branch in branches)
                {
                    if (!branchProductsMap.TryGetValue(branch.Id, out var bps) || bps.Count == 0)
                        continue;

                    // Cashier for branch
                    var branchUsers = allUsers.Where(u => u.BranchId == branch.Id).ToList();
                    var cashier = branchUsers.FirstOrDefault(u => u.Role?.Name == "Cashier")
                                  ?? branchUsers.FirstOrDefault(u => u.Role?.Name == "Branch Manager")
                                  ?? branchUsers.FirstOrDefault()
                                  ?? defaultUser;

                    // Daily volume based on day of week
                    int salesCountForDay;
                    if (day.DayOfWeek == DayOfWeek.Sunday)
                        salesCountForDay = globalRng.Next(1, 3);
                    else if (day.DayOfWeek == DayOfWeek.Saturday)
                        salesCountForDay = globalRng.Next(3, 6);
                    else
                        salesCountForDay = globalRng.Next(5, 9);

                    var bCode = string.IsNullOrWhiteSpace(branch.Code) ? "BR" : branch.Code.Trim().ToUpperInvariant();

                    for (var sIdx = 1; sIdx <= salesCountForDay; sIdx++)
                    {
                        var saleId = Guid.NewGuid();
                        var hour = globalRng.Next(8, 17);
                        var minute = globalRng.Next(0, 60);
                        var second = globalRng.Next(0, 60);
                        var saleDateUtc = new DateTime(day.Year, day.Month, day.Day, hour, minute, second, DateTimeKind.Utc);

                        var saleNumber = $"S{day:yyyyMMdd}-{bCode}-{sIdx:D3}";

                        // 1 to 4 line items per sale
                        var itemCount = globalRng.Next(1, 5);
                        var saleItemsList = new List<SaleItem>();

                        for (var i = 0; i < itemCount; i++)
                        {
                            var pIdx = productIndexMap[branch.Id]++;
                            var bp = bps[pIdx % bps.Count];
                            seededProductIdsPerBranch[branch.Id].Add(bp.ProductId);

                            var unitPrice = bp.SellingPrice > 0
                                ? bp.SellingPrice
                                : (bp.Product.UnitPrice > 0 ? bp.Product.UnitPrice : 750m);

                            var costPrice = bp.DefaultCostPrice > 0
                                ? bp.DefaultCostPrice
                                : (bp.Product.CostPrice > 0 ? bp.Product.CostPrice : Math.Round(unitPrice * 0.68m, 2));

                            var qty = globalRng.Next(1, 6);
                            var lineTotal = Math.Round(qty * unitPrice, 2);
                            var profit = Math.Round(lineTotal - (qty * costPrice), 2);

                            var item = new SaleItem
                            {
                                Id = Guid.NewGuid(),
                                SaleId = saleId,
                                ProductId = bp.ProductId,
                                ProductName = bp.Product.Name,
                                ProductSku = bp.Product.Sku,
                                Quantity = qty,
                                UnitPrice = unitPrice,
                                SellingPriceAtSale = unitPrice,
                                CostPriceAtSale = costPrice,
                                ProfitAmount = profit,
                                Discount = 0,
                                LineTotal = lineTotal,
                                ReturnedQuantity = 0,
                                PendingReturnQuantity = 0,
                                CreatedAt = saleDateUtc
                            };

                            saleItemsList.Add(item);
                            monthItems.Add(item);
                        }

                        var subTotal = saleItemsList.Sum(it => it.LineTotal);
                        var taxAmount = Math.Round(subTotal * 0.12m, 2);
                        var totalAmount = subTotal + taxAmount;
                        var grossProfit = saleItemsList.Sum(it => it.ProfitAmount);

                        // Payment method weighted distribution
                        var payRoll = globalRng.Next(100);
                        PaymentMethod method;
                        if (payRoll < 45) method = PaymentMethod.Cash;
                        else if (payRoll < 70) method = PaymentMethod.OnlineBank;
                        else if (payRoll < 85) method = PaymentMethod.QRPH;
                        else if (payRoll < 95) method = PaymentMethod.Charged;
                        else method = PaymentMethod.Cheque;

                        var amountPaid = totalAmount;
                        var changeAmount = 0m;
                        if (method == PaymentMethod.Cash)
                        {
                            if (globalRng.Next(100) < 40)
                            {
                                var rounded = Math.Ceiling(totalAmount / 100m) * 100m;
                                if (rounded >= totalAmount)
                                {
                                    amountPaid = rounded;
                                    changeAmount = amountPaid - totalAmount;
                                }
                            }
                        }

                        // Customer assignment
                        string custName;
                        Guid? custId = null;
                        if (customers.Count > 0 && (method == PaymentMethod.Charged || globalRng.Next(100) < 65))
                        {
                            var c = customers[globalRng.Next(customers.Count)];
                            custName = c.Name;
                            custId = c.Id;
                        }
                        else
                        {
                            custName = "Walk-in Client";
                        }

                        var sale = new Sale
                        {
                            Id = saleId,
                            SaleNumber = saleNumber,
                            UserId = cashier.Id,
                            BranchId = branch.Id,
                            SubTotal = subTotal,
                            DiscountPercent = 0,
                            DiscountAmount = 0,
                            TaxMode = SaleTaxMode.Vat12,
                            TaxTypeLabel = "VAT (12%)",
                            TaxRate = 12m,
                            TaxAmount = taxAmount,
                            WithholdingAmount = 0,
                            TotalAmount = totalAmount,
                            GrossProfit = grossProfit,
                            AmountPaid = amountPaid,
                            ChangeAmount = changeAmount,
                            PaymentMethod = method,
                            Status = SaleStatus.Completed,
                            IsArchived = false,
                            CustomerName = custName,
                            CustomerId = custId,
                            CreatedAt = saleDateUtc
                        };

                        var payment = new SalePayment
                        {
                            Id = Guid.NewGuid(),
                            SaleId = saleId,
                            Method = method,
                            Amount = totalAmount,
                            DatePaid = saleDateUtc,
                            CreatedAt = saleDateUtc
                        };

                        if (method == PaymentMethod.OnlineBank)
                        {
                            payment.BankName = banks[globalRng.Next(banks.Length)];
                            payment.BankReferenceNumber = $"REF-{globalRng.Next(100000, 999999)}";
                        }
                        else if (method == PaymentMethod.QRPH)
                        {
                            payment.QrphReference = $"QR-{globalRng.Next(100000, 999999)}";
                        }

                        monthSales.Add(sale);
                        monthPayments.Add(payment);
                    }
                }
            }

            // Save month batch
            await db.Sales.AddRangeAsync(monthSales);
            await db.SaleItems.AddRangeAsync(monthItems);
            await db.SalePayments.AddRangeAsync(monthPayments);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var monthRevenue = monthSales.Sum(s => s.TotalAmount);
            totalSalesCreated += monthSales.Count;
            totalItemsCreated += monthItems.Count;
            totalRevenueCreated += monthRevenue;

            Console.WriteLine($"[SAVED] {currentMonthStart:yyyy-MM}: {monthSales.Count:N0} sales, {monthItems.Count:N0} items, Subtotal Revenue: PHP {monthRevenue:N2}");

            currentMonthStart = nextMonthStart;
        }

        Console.WriteLine("\n=== SALES SEEDING COMPLETE ===");
        Console.WriteLine($"Total Sales Created: {totalSalesCreated:N0}");
        Console.WriteLine($"Total Line Items: {totalItemsCreated:N0}");
        Console.WriteLine($"Total Revenue Seeded: PHP {totalRevenueCreated:N2}");

        // Product coverage verification across branches
        Console.WriteLine("\n=== BRANCH PRODUCT COVERAGE AUDIT ===");
        foreach (var branch in branches)
        {
            if (branchProductsMap.TryGetValue(branch.Id, out var bps) && bps.Count > 0)
            {
                var seededCount = seededProductIdsPerBranch[branch.Id].Count;
                var totalCount = bps.Count;
                var coverage = (double)seededCount / totalCount * 100.0;
                Console.WriteLine($"Branch {branch.Name} ({branch.Code}): {seededCount} / {totalCount} distinct products sold ({coverage:F1}% coverage)");
            }
        }

        return 0;
    }

    private static async Task<int> SeedEmptyAndTodayAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rng = new Random(20261129);

        var branches = await db.Branches.Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        var users = await db.Users.Include(u => u.Role).Where(u => u.IsActive).ToListAsync();
        var customers = await db.Customers.Where(c => c.IsActive && !c.IsBlocked).ToListAsync();
        var owner = users.FirstOrDefault(u => u.Role?.Name == "Owner") ?? users.First();
        var banks = new[] { "BDO Unibank", "BPI", "Metrobank", "Security Bank", "UnionBank", "RCBC" };

        // 1. Seed sales from 2026-11-27 to today 2026-11-29 (inclusive) across all branches
        Console.WriteLine("=== 1. SEEDING RECENT & TODAY'S SALES (2026-11-27 to 2026-11-29) ===");
        var startDay = new DateTime(2026, 11, 27, 0, 0, 0, DateTimeKind.Utc);
        var today = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc);

        var existingNumbers = (await db.Sales
            .Where(s => s.CreatedAt >= startDay)
            .Select(s => s.SaleNumber)
            .ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var branchProductsMap = new Dictionary<Guid, List<BranchProduct>>();
        foreach (var b in branches)
        {
            branchProductsMap[b.Id] = await db.BranchProducts
                .Include(bp => bp.Product)
                .Where(bp => bp.BranchId == b.Id && bp.IsActive && bp.Product != null && bp.Product.IsActive)
                .ToListAsync();
        }

        var newSales = new List<Sale>();
        var newItems = new List<SaleItem>();
        var newPayments = new List<SalePayment>();
        var newInvTx = new List<InventoryTransaction>();

        for (var day = startDay; day <= today; day = day.AddDays(1))
        {
            foreach (var branch in branches)
            {
                var bps = branchProductsMap[branch.Id];
                if (bps.Count == 0) continue;

                var branchUsers = users.Where(u => u.BranchId == branch.Id).ToList();
                var cashier = branchUsers.FirstOrDefault(u => u.Role?.Name == "Cashier")
                              ?? branchUsers.FirstOrDefault()
                              ?? owner;
                var bCode = string.IsNullOrWhiteSpace(branch.Code) ? "BR" : branch.Code.Trim().ToUpperInvariant();

                // Ensure today (2026-11-29) has a healthy mix of all payment methods per branch
                var count = day == today ? 8 : 6;
                for (var sIdx = 1; sIdx <= count; sIdx++)
                {
                    var saleNumber = $"S{day:yyyyMMdd}-{bCode}-{sIdx:D3}";
                    if (existingNumbers.Contains(saleNumber))
                        continue;

                    var saleId = Guid.NewGuid();
                    var maxHour = day == today ? 14 : 17;
                    var saleDateUtc = new DateTime(day.Year, day.Month, day.Day, rng.Next(8, maxHour), rng.Next(0, 60), rng.Next(0, 60), DateTimeKind.Utc);

                    var itemCount = rng.Next(1, 5);
                    var saleItems = new List<SaleItem>();
                    for (var i = 0; i < itemCount; i++)
                    {
                        var bp = bps[rng.Next(bps.Count)];
                        var unitPrice = bp.SellingPrice > 0 ? bp.SellingPrice : (bp.Product.UnitPrice > 0 ? bp.Product.UnitPrice : 750m);
                        var costPrice = bp.DefaultCostPrice > 0 ? bp.DefaultCostPrice : (bp.Product.CostPrice > 0 ? bp.Product.CostPrice : Math.Round(unitPrice * 0.68m, 2));
                        var qty = rng.Next(1, 6);
                        var lineTotal = Math.Round(qty * unitPrice, 2);
                        var profit = Math.Round(lineTotal - (qty * costPrice), 2);

                        var item = new SaleItem
                        {
                            Id = Guid.NewGuid(),
                            SaleId = saleId,
                            ProductId = bp.ProductId,
                            ProductName = bp.Product.Name,
                            ProductSku = bp.Product.Sku,
                            Quantity = qty,
                            UnitPrice = unitPrice,
                            SellingPriceAtSale = unitPrice,
                            CostPriceAtSale = costPrice,
                            ProfitAmount = profit,
                            Discount = 0,
                            LineTotal = lineTotal,
                            CreatedAt = saleDateUtc
                        };
                        saleItems.Add(item);
                        newItems.Add(item);

                        newInvTx.Add(new InventoryTransaction
                        {
                            Id = Guid.NewGuid(),
                            ProductId = bp.ProductId,
                            Type = InventoryTransactionType.Sale,
                            Quantity = -qty,
                            StockBefore = Math.Max(qty + 10, bp.Product.StockQuantity),
                            StockAfter = Math.Max(10, bp.Product.StockQuantity - qty),
                            Reference = saleNumber,
                            Notes = $"POS Sale at {branch.Name}",
                            UserId = cashier.Id,
                            CreatedAt = saleDateUtc
                        });
                    }

                    var subTotal = saleItems.Sum(it => it.LineTotal);
                    var taxAmount = Math.Round(subTotal * 0.12m, 2);
                    var totalAmount = subTotal + taxAmount;
                    var grossProfit = saleItems.Sum(it => it.ProfitAmount);

                    // Guarantee Cash, OnlineBank, QRPH, Charged, and Cheque on today's sales
                    PaymentMethod method;
                    if (day == today && sIdx == 6) method = PaymentMethod.Charged;
                    else if (day == today && sIdx == 7) method = PaymentMethod.Cheque;
                    else if (day == today && sIdx == 8) method = PaymentMethod.OnlineBank;
                    else
                    {
                        var roll = rng.Next(100);
                        method = roll < 45 ? PaymentMethod.Cash
                            : roll < 70 ? PaymentMethod.OnlineBank
                            : roll < 85 ? PaymentMethod.QRPH
                            : roll < 93 ? PaymentMethod.Charged
                            : PaymentMethod.Cheque;
                    }

                    string custName = "Walk-in Client";
                    Guid? custId = null;
                    if (customers.Count > 0 && (method == PaymentMethod.Charged || method == PaymentMethod.Cheque || rng.Next(100) < 65))
                    {
                        var c = customers[rng.Next(customers.Count)];
                        custName = c.Name;
                        custId = c.Id;
                    }

                    var sale = new Sale
                    {
                        Id = saleId,
                        SaleNumber = saleNumber,
                        UserId = cashier.Id,
                        BranchId = branch.Id,
                        SubTotal = subTotal,
                        TaxMode = SaleTaxMode.Vat12,
                        TaxTypeLabel = "VAT 12%",
                        TaxRate = 12m,
                        TaxAmount = taxAmount,
                        TotalAmount = totalAmount,
                        GrossProfit = grossProfit,
                        AmountPaid = method == PaymentMethod.Charged || method == PaymentMethod.Cheque ? 0 : totalAmount,
                        ChangeAmount = 0,
                        PaymentMethod = method,
                        Status = SaleStatus.Completed,
                        CustomerName = custName,
                        CustomerId = custId,
                        CreatedAt = saleDateUtc
                    };

                    var payment = new SalePayment
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        Method = method,
                        Amount = totalAmount,
                        DatePaid = saleDateUtc,
                        BankName = method == PaymentMethod.OnlineBank ? banks[rng.Next(banks.Length)] : null,
                        BankReferenceNumber = method == PaymentMethod.OnlineBank ? $"REF-{rng.Next(100000, 999999)}" : null,
                        QrphReference = method == PaymentMethod.QRPH ? $"QR-{rng.Next(100000, 999999)}" : null,
                        CreatedAt = saleDateUtc
                    };

                    newSales.Add(sale);
                    newPayments.Add(payment);
                    existingNumbers.Add(saleNumber);
                }
            }
        }

        if (newSales.Count > 0)
        {
            await db.Sales.AddRangeAsync(newSales);
            await db.SaleItems.AddRangeAsync(newItems);
            await db.SalePayments.AddRangeAsync(newPayments);
            await db.InventoryTransactions.AddRangeAsync(newInvTx);
            await db.SaveChangesAsync();
        }
        Console.WriteLine($"Added {newSales.Count} recent/today sales, {newItems.Count} items, {newInvTx.Count} inventory transactions.");

        // 2. Seed CustomerReceivables & ReceivablePayments for Charged sales missing receivables
        Console.WriteLine("\n=== 2. SEEDING CUSTOMER RECEIVABLES & PAYMENTS ===");
        var existingRecSaleIds = (await db.CustomerReceivables.Select(r => r.SaleId).ToListAsync()).ToHashSet();
        var chargedSales = await db.Sales
            .Where(s => s.PaymentMethod == PaymentMethod.Charged && s.Status == SaleStatus.Completed)
            .OrderBy(s => s.CreatedAt)
            .ToListAsync();

        var newReceivables = new List<CustomerReceivable>();
        var newRecPayments = new List<ReceivablePayment>();

        foreach (var s in chargedSales)
        {
            if (existingRecSaleIds.Contains(s.Id)) continue;

            var dueDate = DateTime.SpecifyKind(s.CreatedAt.AddDays(30), DateTimeKind.Utc);
            var isTodayOrRecent = s.CreatedAt >= today.AddDays(-7);

            ReceivableStatus status;
            decimal paidAmount = 0m;
            if (isTodayOrRecent)
            {
                status = ReceivableStatus.Unpaid;
            }
            else if (rng.Next(100) < 55)
            {
                status = ReceivableStatus.Paid;
                paidAmount = s.TotalAmount;
            }
            else if (rng.Next(100) < 50)
            {
                status = ReceivableStatus.Partial;
                paidAmount = Math.Round(s.TotalAmount * 0.5m, 2);
            }
            else
            {
                status = dueDate < today ? ReceivableStatus.Overdue : ReceivableStatus.Unpaid;
            }

            var rec = new CustomerReceivable
            {
                Id = Guid.NewGuid(),
                SaleId = s.Id,
                CustomerId = s.CustomerId,
                CustomerName = s.CustomerName ?? "Corporate Account",
                TotalAmount = s.TotalAmount,
                PaidAmount = paidAmount,
                RemainingBalance = s.TotalAmount - paidAmount,
                DueDate = dueDate,
                Status = status,
                Notes = $"Credit terms Net 30 for {s.SaleNumber}",
                CreatedAt = s.CreatedAt
            };
            newReceivables.Add(rec);

            if (paidAmount > 0)
            {
                var payDate = DateTime.SpecifyKind(s.CreatedAt.AddDays(rng.Next(3, 20)), DateTimeKind.Utc);
                if (payDate > today.AddHours(12)) payDate = today.AddHours(10);

                newRecPayments.Add(new ReceivablePayment
                {
                    Id = Guid.NewGuid(),
                    CustomerReceivableId = rec.Id,
                    Amount = paidAmount,
                    BalanceBefore = s.TotalAmount,
                    BalanceAfter = rec.RemainingBalance,
                    PaymentDate = payDate,
                    PaymentMethod = PaymentMethod.OnlineBank,
                    Reference = $"AR-PAY-{rng.Next(10000, 99999)}",
                    Notes = status == ReceivableStatus.Paid ? "Full settlement" : "Partial installment",
                    RecordedByUserId = s.UserId,
                    CreatedAt = payDate
                });
            }
        }

        if (newReceivables.Count > 0)
        {
            await db.CustomerReceivables.AddRangeAsync(newReceivables);
            await db.ReceivablePayments.AddRangeAsync(newRecPayments);
            await db.SaveChangesAsync();
        }
        Console.WriteLine($"Added {newReceivables.Count} CustomerReceivables and {newRecPayments.Count} ReceivablePayments.");

        // 3. Seed SaleCheques & BouncedChequeHistories for Cheque sales missing cheques
        Console.WriteLine("\n=== 3. SEEDING SALE CHEQUES & BOUNCED HISTORY ===");
        var existingChequeSaleIds = (await db.SaleCheques.Select(c => c.SaleId).ToListAsync()).ToHashSet();
        var chequeSales = await db.Sales
            .Include(s => s.Branch)
            .Where(s => s.PaymentMethod == PaymentMethod.Cheque && s.Status == SaleStatus.Completed)
            .OrderBy(s => s.CreatedAt)
            .ToListAsync();

        var newCheques = new List<SaleCheque>();
        var newBounced = new List<BouncedChequeHistory>();
        var chequeSeq = 1001;

        foreach (var s in chequeSales)
        {
            if (existingChequeSaleIds.Contains(s.Id)) continue;

            var maturity = DateTime.SpecifyKind(s.CreatedAt.AddDays(rng.Next(7, 45)), DateTimeKind.Utc);
            var isRecent = s.CreatedAt >= today.AddDays(-5);

            ChequeStatus cStatus;
            if (isRecent || maturity > today)
                cStatus = rng.Next(100) < 30 ? ChequeStatus.Deposited : ChequeStatus.Pending;
            else
            {
                var r = rng.Next(100);
                cStatus = r < 82 ? ChequeStatus.Cleared : r < 92 ? ChequeStatus.Deposited : ChequeStatus.Bounced;
            }

            var bankName = banks[rng.Next(banks.Length)];
            var chqNum = $"CHK-2026-{chequeSeq++:D4}";
            var chqId = Guid.NewGuid();

            var chq = new SaleCheque
            {
                Id = chqId,
                SaleId = s.Id,
                Type = maturity.Date > s.CreatedAt.Date ? ChequeType.PostDated : ChequeType.Current,
                Status = cStatus,
                BankName = bankName,
                Branch = s.Branch?.Name ?? "Main",
                ChequeNumber = chqNum,
                AccountName = s.CustomerName ?? "Corporate Client",
                Amount = s.TotalAmount,
                MaturityDate = maturity,
                ClearedAt = cStatus == ChequeStatus.Cleared ? maturity.AddDays(1) : null,
                BouncedAt = cStatus == ChequeStatus.Bounced ? maturity.AddDays(1) : null,
                BounceReason = cStatus == ChequeStatus.Bounced ? "DAIF - Drawn Against Insufficient Funds" : null,
                ProcessedByUserId = s.UserId,
                CreatedAt = s.CreatedAt
            };
            newCheques.Add(chq);

            if (cStatus == ChequeStatus.Bounced)
            {
                newBounced.Add(new BouncedChequeHistory
                {
                    Id = Guid.NewGuid(),
                    SaleChequeId = chqId,
                    ChequeNumber = chqNum,
                    BankName = bankName,
                    Branch = chq.Branch,
                    CustomerName = chq.AccountName,
                    CustomerId = s.CustomerId,
                    InvoiceNumber = s.SaleNumber,
                    Amount = chq.Amount,
                    MaturityDate = maturity,
                    BouncedDate = chq.BouncedAt ?? maturity.AddDays(1),
                    Reason = chq.BounceReason!,
                    PenaltyAmount = 500m,
                    ProcessedByUserId = s.UserId,
                    CreatedAt = chq.BouncedAt ?? maturity.AddDays(1)
                });
            }
        }

        if (newCheques.Count > 0)
        {
            await db.SaleCheques.AddRangeAsync(newCheques);
            await db.BouncedChequeHistories.AddRangeAsync(newBounced);
            await db.SaveChangesAsync();
        }
        Console.WriteLine($"Added {newCheques.Count} SaleCheques and {newBounced.Count} BouncedChequeHistories.");

        // 4. Seed GoodsReturnSlips, GoodsReturnSlipItems & SalesReturnDeductions (including today)
        Console.WriteLine("\n=== 4. SEEDING GOODS RETURN SLIPS (GRS) ===");
        if (!await db.GoodsReturnSlips.AnyAsync())
        {
            var candidateSales = await db.Sales
                .Include(s => s.Items)
                .Where(s => s.Status == SaleStatus.Completed && (s.PaymentMethod == PaymentMethod.Cash || s.PaymentMethod == PaymentMethod.OnlineBank) && s.Items.Any())
                .OrderByDescending(s => s.CreatedAt)
                .Take(20)
                .ToListAsync();

            var grsReasons = new[] { "Wrong dimension ordered by client", "Excess quantity on site", "Grade substitution requested" };
            var newGrs = new List<GoodsReturnSlip>();
            var newGrsItems = new List<GoodsReturnSlipItem>();
            var newDeductions = new List<SalesReturnDeduction>();
            var grsIdx = 1;

            foreach (var s in candidateSales.Take(12))
            {
                var saleItem = s.Items.First();
                var returnQty = Math.Max(1, Math.Min(saleItem.Quantity, 1));
                var returnTotal = Math.Round(returnQty * saleItem.SellingPriceAtSale, 2);
                var returnDate = s.CreatedAt.Date == today.Date
                    ? s.CreatedAt.AddMinutes(30)
                    : DateTime.SpecifyKind(s.CreatedAt.AddDays(1), DateTimeKind.Utc);
                if (returnDate > today.AddHours(15)) returnDate = today.AddHours(12);

                var grsId = Guid.NewGuid();
                var grs = new GoodsReturnSlip
                {
                    Id = grsId,
                    GrsNumber = $"GRS-{returnDate:yyyyMMdd}-{grsIdx++:D3}",
                    OriginalSaleId = s.Id,
                    OriginalInvoiceNumber = s.SaleNumber,
                    CustomerName = s.CustomerName ?? "Walk-in Client",
                    OriginalSaleDate = s.CreatedAt,
                    ProcessedByUserId = s.UserId,
                    ReturnDate = returnDate,
                    TotalReturnAmount = returnTotal,
                    Reason = grsReasons[rng.Next(grsReasons.Length)],
                    GoodConditionConfirmed = true,
                    RefundMethod = s.PaymentMethod == PaymentMethod.Cash ? GrsRefundMethod.Cash : GrsRefundMethod.OnlineBank,
                    WorkflowKind = GrsWorkflowKind.LegacyRefund,
                    Status = GrsStatus.Completed,
                    StockRestoredAt = returnDate,
                    CreatedAt = returnDate
                };

                newGrs.Add(grs);
                newGrsItems.Add(new GoodsReturnSlipItem
                {
                    Id = Guid.NewGuid(),
                    GoodsReturnSlipId = grsId,
                    SaleItemId = saleItem.Id,
                    ProductId = saleItem.ProductId,
                    ProductName = saleItem.ProductName,
                    ProductSku = saleItem.ProductSku,
                    Quantity = returnQty,
                    SellingPriceAtSale = saleItem.SellingPriceAtSale,
                    CostPriceAtSale = saleItem.CostPriceAtSale,
                    UnitPrice = saleItem.UnitPrice,
                    LineTotal = returnTotal,
                    Condition = ReturnItemCondition.Good,
                    CreatedAt = returnDate
                });

                newDeductions.Add(new SalesReturnDeduction
                {
                    Id = Guid.NewGuid(),
                    GoodsReturnSlipId = grsId,
                    OriginalSaleId = s.Id,
                    OriginalInvoiceNumber = s.SaleNumber,
                    DeductionDate = returnDate,
                    OriginalSaleDate = s.CreatedAt,
                    Amount = returnTotal,
                    ProcessedByUserId = s.UserId,
                    CreatedAt = returnDate
                });

                saleItem.ReturnedQuantity += returnQty;
            }

            await db.GoodsReturnSlips.AddRangeAsync(newGrs);
            await db.GoodsReturnSlipItems.AddRangeAsync(newGrsItems);
            await db.SalesReturnDeductions.AddRangeAsync(newDeductions);
            await db.SaveChangesAsync();
            Console.WriteLine($"Added {newGrs.Count} GoodsReturnSlips, {newGrsItems.Count} items, {newDeductions.Count} deductions.");
        }

        // 5. Seed SupplierContacts if empty
        Console.WriteLine("\n=== 5. SEEDING SUPPLIER CONTACTS ===");
        if (!await db.SupplierContacts.AnyAsync())
        {
            var suppliers = await db.Suppliers.ToListAsync();
            var contacts = new List<SupplierContact>();
            foreach (var sup in suppliers)
            {
                contacts.AddRange([
                    new SupplierContact { Id = Guid.NewGuid(), SupplierId = sup.Id, Name = "Marco Villanueva", Role = SupplierContactRole.SalesRepresentative, Phone = "+63 917 555 0101", Email = "sales@" + (sup.Name.ToLower().Replace(" ", "")) + ".ph", IsPrimary = true },
                    new SupplierContact { Id = Guid.NewGuid(), SupplierId = sup.Id, Name = "Clarisse Mendoza", Role = SupplierContactRole.Accounting, Phone = "+63 917 555 0102", Email = "billing@" + (sup.Name.ToLower().Replace(" ", "")) + ".ph", IsPrimary = false },
                    new SupplierContact { Id = Guid.NewGuid(), SupplierId = sup.Id, Name = "Dante Soriano", Role = SupplierContactRole.Warehouse, Phone = "+63 917 555 0103", Email = "dispatch@" + (sup.Name.ToLower().Replace(" ", "")) + ".ph", IsPrimary = false }
                ]);
            }
            await db.SupplierContacts.AddRangeAsync(contacts);
            await db.SaveChangesAsync();
            Console.WriteLine($"Added {contacts.Count} SupplierContacts.");
        }

        // 6. Seed StockReceivings & StockReceivingItems if empty
        Console.WriteLine("\n=== 6. SEEDING STOCK RECEIVINGS ===");
        if (!await db.StockReceivings.AnyAsync())
        {
            var supplier = await db.Suppliers.FirstOrDefaultAsync();
            var products = await db.Products.Where(p => p.IsActive).Take(20).ToListAsync();
            if (supplier != null && products.Count > 0)
            {
                var receivings = new List<StockReceiving>();
                var recItems = new List<StockReceivingItem>();
                for (var i = 0; i < branches.Count * 2; i++)
                {
                    var branch = branches[i % branches.Count];
                    var delivDate = i >= branches.Count
                        ? today.AddHours(9 + i)
                        : DateTime.SpecifyKind(today.AddDays(-(10 + i * 5)), DateTimeKind.Utc);
                    var srId = Guid.NewGuid();
                    var isPending = i == branches.Count * 2 - 1;

                    receivings.Add(new StockReceiving
                    {
                        Id = srId,
                        ReceivingNumber = $"RCV-{delivDate:yyyyMMdd}-{i + 1:D3}",
                        SupplierId = supplier.Id,
                        ContainerNumber = $"MSCU-{482900 + i}",
                        StockNumber = $"STK-2026-{100 + i}",
                        ReferenceNumber = $"DR-SUP-{7000 + i}",
                        DeliveryReceiptNumber = $"DR-{delivDate:MMdd}-{i + 1:D2}",
                        DeliveryDate = delivDate,
                        Status = isPending ? StockReceivingStatus.Pending : StockReceivingStatus.Approved,
                        RequestedByUserId = owner.Id,
                        ReviewedByUserId = isPending ? null : owner.Id,
                        ReviewedAt = isPending ? null : delivDate.AddHours(2),
                        BranchId = branch.Id,
                        Notes = $"Mill delivery for {branch.Name} yard",
                        CreatedAt = delivDate
                    });

                    for (var j = 0; j < 3; j++)
                    {
                        var p = products[(i * 3 + j) % products.Count];
                        var qty = rng.Next(15, 50);
                        recItems.Add(new StockReceivingItem
                        {
                            Id = Guid.NewGuid(),
                            StockReceivingId = srId,
                            ProductId = p.Id,
                            Quantity = qty,
                            ExpectedQuantity = qty,
                            CostPrice = p.CostPrice > 0 ? p.CostPrice : 450m,
                            SellingPrice = p.UnitPrice > 0 ? p.UnitPrice : 650m,
                            Remarks = "Passed MTC inspection",
                            CreatedAt = delivDate
                        });
                    }
                }
                await db.StockReceivings.AddRangeAsync(receivings);
                await db.StockReceivingItems.AddRangeAsync(recItems);
                await db.SaveChangesAsync();
                Console.WriteLine($"Added {receivings.Count} StockReceivings and {recItems.Count} StockReceivingItems.");
            }
        }

        // 7. Seed StockTransfers if empty
        Console.WriteLine("\n=== 7. SEEDING STOCK TRANSFERS ===");
        if (!await db.StockTransfers.AnyAsync() && branches.Count >= 2)
        {
            var batches = await db.ProductBatches.Take(10).ToListAsync();
            var transfers = new List<StockTransfer>();
            var statuses = new[] { "Completed", "Completed", "In_Transit", "Pending_Approval" };
            for (var i = 0; i < 8; i++)
            {
                var src = branches[i % branches.Count];
                var dst = branches[(i + 1) % branches.Count];
                var status = statuses[i % statuses.Length];
                var reqAt = i >= 6 ? today.AddHours(8 + i) : DateTime.SpecifyKind(today.AddDays(-(i * 4 + 2)), DateTimeKind.Utc);
                var batch = batches.Count > 0 ? batches[i % batches.Count] : null;

                transfers.Add(new StockTransfer
                {
                    Id = Guid.NewGuid().ToString(),
                    TransferNumber = $"TRF-{reqAt:yyyyMMdd}-{i + 1:D3}",
                    BatchId = batch?.Id.ToString() ?? Guid.NewGuid().ToString(),
                    HeatNumber = batch?.BatchCode ?? $"HT-2026-{300 + i}",
                    SourceBranch = src.Name,
                    DestinationBranch = dst.Name,
                    WeightInTons = Math.Round((decimal)(rng.Next(2, 12) + rng.NextDouble()), 2),
                    RequestedBy = owner.FullName,
                    ApprovedBy = status == "Pending_Approval" ? null : owner.FullName,
                    Status = status,
                    Reason = $"Rebalancing stock allocation to {dst.Name}",
                    TrackingNumber = status == "Pending_Approval" ? null : $"TRK-{202600 + i}",
                    RequestedAt = reqAt,
                    ShippedAt = status == "In_Transit" || status == "Completed" ? reqAt.AddHours(3) : null,
                    CompletedAt = status == "Completed" ? reqAt.AddDays(1) : null
                });
            }
            await db.StockTransfers.AddRangeAsync(transfers);
            await db.SaveChangesAsync();
            Console.WriteLine($"Added {transfers.Count} StockTransfers.");
        }

        // 8. Seed ExpenseVouchers if empty
        Console.WriteLine("\n=== 8. SEEDING EXPENSE VOUCHERS ===");
        if (!await db.ExpenseVouchers.AnyAsync())
        {
            var expCats = await db.ExpenseCategories.ToListAsync();
            if (expCats.Count > 0)
            {
                var payees = new[] { "Davao Light & Power", "Petron Commercial Fleet", "Cebu Logistics Corp", "Mandaue Industrial Supply", "Mindanao Security Agency", "PLDT Enterprise" };
                var vouchers = new List<ExpenseVoucher>();
                for (var i = 0; i < 14; i++)
                {
                    var cat = expCats[i % expCats.Count];
                    var expDate = i >= 12 ? DateOnly.FromDateTime(today) : DateOnly.FromDateTime(today.AddDays(-(i * 7 + 3)));
                    var createdUtc = DateTime.SpecifyKind(expDate.ToDateTime(new TimeOnly(10, 0)), DateTimeKind.Utc);
                    var isPaid = i < 12;

                    vouchers.Add(new ExpenseVoucher
                    {
                        Id = Guid.NewGuid(),
                        VoucherNumber = $"EV-{expDate:yyyyMMdd}-{i + 1:D3}",
                        ExpenseDate = expDate,
                        CategoryId = cat.Id,
                        Payee = payees[i % payees.Length],
                        Particulars = $"{cat.Name} operational billing for {expDate:MMM yyyy}",
                        Amount = Math.Round((decimal)rng.Next(2500, 38000), 2),
                        PaymentMethod = isPaid ? ExpensePaymentMethod.BankTransfer : ExpensePaymentMethod.Cash,
                        Bank = isPaid ? "BDO Unibank" : null,
                        ReferenceNumber = isPaid ? $"EVREF-{rng.Next(10000, 99999)}" : null,
                        Status = isPaid ? ExpenseVoucherStatus.Paid : ExpenseVoucherStatus.Unpaid,
                        CreatedByUserId = owner.Id,
                        PaidByUserId = isPaid ? owner.Id : null,
                        PaidAt = isPaid ? createdUtc.AddHours(4) : null,
                        CreatedAt = createdUtc
                    });
                }
                await db.ExpenseVouchers.AddRangeAsync(vouchers);
                await db.SaveChangesAsync();
                Console.WriteLine($"Added {vouchers.Count} ExpenseVouchers.");
            }
        }

        Console.WriteLine("\n=== ALL EMPTY TABLES & TODAY'S SALES SEEDED SUCCESSFULLY ===");
        return 0;
    }

    private static async Task<int> SeedTodayAndStockAsync(WebApplication app, string[] args)
    {
        var qtyOption = GetOption(args, "--qty");
        var addQty = int.TryParse(qtyOption, out var parsedQty) && parsedQty > 0 ? parsedQty : 50;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rng = new Random(20261130);
        var today = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
        var todayDateOnly = DateOnly.FromDateTime(today);

        // 1. Increase stock counts by +50 for each BranchProduct across all branches
        Console.WriteLine($"=== 1. INCREASING STOCK BY +{addQty} QTY FOR EACH BRANCH PRODUCT ===");
        var branches = await db.Branches.Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        var branchProducts = await db.BranchProducts
            .Include(bp => bp.Product)
            .Include(bp => bp.Branch)
            .Where(bp => bp.IsActive && bp.Product != null && bp.Product.IsActive)
            .ToListAsync();

        var existingBatches = await db.ProductBatches
            .Where(b => b.IsActive && b.BranchId != null)
            .ToListAsync();

        var batchLookup = existingBatches
            .GroupBy(b => (b.BranchId!.Value, b.ProductId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First());

        var batchesCreated = 0;
        var batchesUpdated = 0;
        var newBatches = new List<ProductBatch>();

        foreach (var bp in branchProducts)
        {
            if (batchLookup.TryGetValue((bp.BranchId, bp.ProductId), out var batch))
            {
                batch.Quantity += addQty;
                batch.ReceivedQuantity += addQty;
                batch.UpdatedAt = DateTime.UtcNow;
                batchesUpdated++;
            }
            else
            {
                var bCode = string.IsNullOrWhiteSpace(bp.Branch?.Code) ? "BR" : bp.Branch.Code.Trim().ToUpperInvariant();
                var newBatch = new ProductBatch
                {
                    Id = Guid.NewGuid(),
                    ProductId = bp.ProductId,
                    BranchId = bp.BranchId,
                    BatchCode = $"STK-{bCode}-{bp.Product.Sku}",
                    CostPrice = bp.DefaultCostPrice > 0 ? bp.DefaultCostPrice : bp.Product.CostPrice,
                    SellingPrice = bp.SellingPrice > 0 ? bp.SellingPrice : bp.Product.UnitPrice,
                    ReceivedQuantity = addQty,
                    Quantity = addQty,
                    ReceivedDate = todayDateOnly,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };
                newBatches.Add(newBatch);
                batchLookup[(bp.BranchId, bp.ProductId)] = newBatch;
                batchesCreated++;
            }
        }

        if (newBatches.Count > 0)
            await db.ProductBatches.AddRangeAsync(newBatches);

        await db.SaveChangesAsync();

        // Sync Product.StockQuantity with total active batch quantities
        var allProducts = await db.Products.Where(p => p.IsActive).ToListAsync();
        var totalsByProduct = await db.ProductBatches
            .Where(b => b.IsActive && b.Quantity > 0)
            .GroupBy(b => b.ProductId)
            .Select(g => new { ProductId = g.Key, Total = g.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Total);

        foreach (var p in allProducts)
        {
            if (totalsByProduct.TryGetValue(p.Id, out var total))
                p.StockQuantity = total;
        }
        await db.SaveChangesAsync();

        Console.WriteLine($"Stock updated for {branchProducts.Count} BranchProducts ({batchesUpdated} existing batches +{addQty}, {batchesCreated} new batches created with {addQty} qty).");

        // 2. Seed today's (2026-11-30) sales transactions across all branches
        Console.WriteLine($"\n=== 2. SEEDING TODAY'S SALES ({today:yyyy-MM-dd}) ===");
        var users = await db.Users.Include(u => u.Role).Where(u => u.IsActive).ToListAsync();
        var customers = await db.Customers.Where(c => c.IsActive && !c.IsBlocked).ToListAsync();
        var owner = users.FirstOrDefault(u => u.Role?.Name == "Owner") ?? users.First();
        var banks = new[] { "BDO Unibank", "BPI", "Metrobank", "Security Bank", "UnionBank", "RCBC" };

        var existingNumbers = (await db.Sales
            .Where(s => s.CreatedAt >= today)
            .Select(s => s.SaleNumber)
            .ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var newSales = new List<Sale>();
        var newItems = new List<SaleItem>();
        var newPayments = new List<SalePayment>();
        var newInvTx = new List<InventoryTransaction>();
        var newReceivables = new List<CustomerReceivable>();
        var newCheques = new List<SaleCheque>();
        var chqSeq = 3001;

        foreach (var branch in branches)
        {
            var bps = branchProducts.Where(bp => bp.BranchId == branch.Id).ToList();
            if (bps.Count == 0) continue;

            var branchUsers = users.Where(u => u.BranchId == branch.Id).ToList();
            var cashier = branchUsers.FirstOrDefault(u => u.Role?.Name == "Cashier")
                          ?? branchUsers.FirstOrDefault()
                          ?? owner;
            var bCode = string.IsNullOrWhiteSpace(branch.Code) ? "BR" : branch.Code.Trim().ToUpperInvariant();

            for (var sIdx = 1; sIdx <= 8; sIdx++)
            {
                var saleNumber = $"S{today:yyyyMMdd}-{bCode}-{sIdx:D3}";
                if (existingNumbers.Contains(saleNumber)) continue;

                var saleId = Guid.NewGuid();
                var saleDateUtc = new DateTime(today.Year, today.Month, today.Day, rng.Next(8, 14), rng.Next(0, 60), rng.Next(0, 60), DateTimeKind.Utc);
                var itemCount = rng.Next(1, 5);
                var saleItems = new List<SaleItem>();

                for (var i = 0; i < itemCount; i++)
                {
                    var bp = bps[rng.Next(bps.Count)];
                    var unitPrice = bp.SellingPrice > 0 ? bp.SellingPrice : (bp.Product.UnitPrice > 0 ? bp.Product.UnitPrice : 750m);
                    var costPrice = bp.DefaultCostPrice > 0 ? bp.DefaultCostPrice : (bp.Product.CostPrice > 0 ? bp.Product.CostPrice : Math.Round(unitPrice * 0.68m, 2));
                    var qty = rng.Next(1, 6);
                    var lineTotal = Math.Round(qty * unitPrice, 2);
                    var profit = Math.Round(lineTotal - (qty * costPrice), 2);

                    batchLookup.TryGetValue((branch.Id, bp.ProductId), out var batch);

                    var item = new SaleItem
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        ProductId = bp.ProductId,
                        ProductBatchId = batch?.Id,
                        BatchCodeAtSale = batch?.BatchCode,
                        ProductName = bp.Product.Name,
                        ProductSku = bp.Product.Sku,
                        Quantity = qty,
                        UnitPrice = unitPrice,
                        SellingPriceAtSale = unitPrice,
                        CostPriceAtSale = costPrice,
                        ProfitAmount = profit,
                        Discount = 0,
                        LineTotal = lineTotal,
                        CreatedAt = saleDateUtc
                    };
                    saleItems.Add(item);
                    newItems.Add(item);

                    newInvTx.Add(new InventoryTransaction
                    {
                        Id = Guid.NewGuid(),
                        ProductId = bp.ProductId,
                        ProductBatchId = batch?.Id,
                        Type = InventoryTransactionType.Sale,
                        Quantity = -qty,
                        StockBefore = batch?.Quantity ?? 50,
                        StockAfter = Math.Max(0, (batch?.Quantity ?? 50) - qty),
                        Reference = saleNumber,
                        Notes = $"POS Sale at {branch.Name}",
                        UserId = cashier.Id,
                        CreatedAt = saleDateUtc
                    });
                }

                var subTotal = saleItems.Sum(it => it.LineTotal);
                var taxAmount = Math.Round(subTotal * 0.12m, 2);
                var totalAmount = subTotal + taxAmount;
                var grossProfit = saleItems.Sum(it => it.ProfitAmount);

                PaymentMethod method = sIdx switch
                {
                    6 => PaymentMethod.Charged,
                    7 => PaymentMethod.Cheque,
                    8 => PaymentMethod.OnlineBank,
                    _ => rng.Next(100) < 55 ? PaymentMethod.Cash : PaymentMethod.QRPH
                };

                string custName = "Walk-in Client";
                Guid? custId = null;
                if (customers.Count > 0 && (method == PaymentMethod.Charged || method == PaymentMethod.Cheque || rng.Next(100) < 65))
                {
                    var c = customers[rng.Next(customers.Count)];
                    custName = c.Name;
                    custId = c.Id;
                }

                var sale = new Sale
                {
                    Id = saleId,
                    SaleNumber = saleNumber,
                    UserId = cashier.Id,
                    BranchId = branch.Id,
                    SubTotal = subTotal,
                    TaxMode = SaleTaxMode.Vat12,
                    TaxTypeLabel = "VAT 12%",
                    TaxRate = 12m,
                    TaxAmount = taxAmount,
                    TotalAmount = totalAmount,
                    GrossProfit = grossProfit,
                    AmountPaid = method == PaymentMethod.Charged || method == PaymentMethod.Cheque ? 0 : totalAmount,
                    ChangeAmount = 0,
                    PaymentMethod = method,
                    Status = SaleStatus.Completed,
                    CustomerName = custName,
                    CustomerId = custId,
                    CreatedAt = saleDateUtc
                };

                var payment = new SalePayment
                {
                    Id = Guid.NewGuid(),
                    SaleId = saleId,
                    Method = method,
                    Amount = totalAmount,
                    DatePaid = saleDateUtc,
                    BankName = method == PaymentMethod.OnlineBank ? banks[rng.Next(banks.Length)] : null,
                    BankReferenceNumber = method == PaymentMethod.OnlineBank ? $"REF-{rng.Next(100000, 999999)}" : null,
                    QrphReference = method == PaymentMethod.QRPH ? $"QR-{rng.Next(100000, 999999)}" : null,
                    CreatedAt = saleDateUtc
                };

                if (method == PaymentMethod.Charged)
                {
                    newReceivables.Add(new CustomerReceivable
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        CustomerId = custId,
                        CustomerName = custName,
                        TotalAmount = totalAmount,
                        PaidAmount = 0,
                        RemainingBalance = totalAmount,
                        DueDate = saleDateUtc.AddDays(30),
                        Status = ReceivableStatus.Unpaid,
                        Notes = $"Credit terms Net 30 for {saleNumber}",
                        CreatedAt = saleDateUtc
                    });
                }
                else if (method == PaymentMethod.Cheque)
                {
                    newCheques.Add(new SaleCheque
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        Type = ChequeType.PostDated,
                        Status = ChequeStatus.Pending,
                        BankName = banks[rng.Next(banks.Length)],
                        Branch = branch.Name,
                        ChequeNumber = $"CHK-2026-{chqSeq++:D4}",
                        AccountName = custName,
                        Amount = totalAmount,
                        MaturityDate = saleDateUtc.AddDays(15),
                        ProcessedByUserId = cashier.Id,
                        CreatedAt = saleDateUtc
                    });
                }

                newSales.Add(sale);
                newPayments.Add(payment);
                existingNumbers.Add(saleNumber);
            }
        }

        if (newSales.Count > 0)
        {
            await db.Sales.AddRangeAsync(newSales);
            await db.SaleItems.AddRangeAsync(newItems);
            await db.SalePayments.AddRangeAsync(newPayments);
            await db.InventoryTransactions.AddRangeAsync(newInvTx);
            if (newReceivables.Count > 0) await db.CustomerReceivables.AddRangeAsync(newReceivables);
            if (newCheques.Count > 0) await db.SaleCheques.AddRangeAsync(newCheques);
            await db.SaveChangesAsync();
        }

        Console.WriteLine($"Seeded {newSales.Count} sales for {today:yyyy-MM-dd} ({newItems.Count} items, {newReceivables.Count} receivables, {newCheques.Count} cheques, {newInvTx.Count} inventory transactions).");
        return 0;
    }

    private static async Task<int> SeedTodayAllProductsAsync(WebApplication app, string[] args)
    {
        var dateStr = GetOption(args, "--date") ?? "2026-12-01";
        if (!DateTime.TryParse(dateStr, out var targetDate))
            targetDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        else
            targetDate = DateTime.SpecifyKind(targetDate.Date, DateTimeKind.Utc);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rng = new Random(20261201);

        var branches = await db.Branches.Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        var users = await db.Users.Include(u => u.Role).Where(u => u.IsActive).ToListAsync();
        var customers = await db.Customers.Where(c => c.IsActive && !c.IsBlocked).ToListAsync();
        var owner = users.FirstOrDefault(u => u.Role?.Name == "Owner") ?? users.First();
        var banks = new[] { "BDO Unibank", "BPI", "Metrobank", "Security Bank", "UnionBank", "RCBC" };

        var existingNumbers = (await db.Sales
            .Where(s => s.CreatedAt >= targetDate && s.CreatedAt < targetDate.AddDays(1))
            .Select(s => s.SaleNumber)
            .ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var activeBatches = await db.ProductBatches
            .Where(b => b.IsActive && b.BranchId != null)
            .ToListAsync();
        var batchLookup = activeBatches
            .GroupBy(b => (b.BranchId!.Value, b.ProductId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Quantity).First());

        Console.WriteLine($"=== SEEDING TODAY'S TRANSACTIONS ({targetDate:yyyy-MM-dd}) FOR ALL BRANCH PRODUCTS (1-10 QTY, 12% VAT) ===");

        var totalSales = 0;
        var totalItems = 0;
        var totalVat = 0m;
        var totalRevenue = 0m;
        var chqSeq = 5001;

        foreach (var branch in branches)
        {
            var existingBranchCount = await db.Sales.CountAsync(s =>
                s.BranchId == branch.Id && s.CreatedAt >= targetDate && s.CreatedAt < targetDate.AddDays(1));
            if (existingBranchCount >= 100)
            {
                Console.WriteLine($"Branch {branch.Name} ({branch.Code}): already has {existingBranchCount} sales for {targetDate:yyyy-MM-dd}, skipping.");
                continue;
            }

            var bps = await db.BranchProducts
                .Include(bp => bp.Product)
                .Where(bp => bp.BranchId == branch.Id && bp.IsActive && bp.Product != null && bp.Product.IsActive)
                .ToListAsync();

            if (bps.Count == 0) continue;

            // Shuffle products deterministically
            bps = bps.OrderBy(_ => rng.Next()).ToList();

            var branchUsers = users.Where(u => u.BranchId == branch.Id).ToList();
            var cashier = branchUsers.FirstOrDefault(u => u.Role?.Name == "Cashier")
                          ?? branchUsers.FirstOrDefault(u => u.Role?.Name == "Branch Manager")
                          ?? branchUsers.FirstOrDefault()
                          ?? owner;
            var bCode = string.IsNullOrWhiteSpace(branch.Code) ? "BR" : branch.Code.Trim().ToUpperInvariant();

            var branchSales = new List<Sale>();
            var branchItems = new List<SaleItem>();
            var branchPayments = new List<SalePayment>();
            var branchInvTx = new List<InventoryTransaction>();
            var branchReceivables = new List<CustomerReceivable>();
            var branchCheques = new List<SaleCheque>();
            var coveredProductIds = new HashSet<Guid>();

            const int itemsPerReceipt = 5;
            var sIdx = 1;

            for (var offset = 0; offset < bps.Count; offset += itemsPerReceipt)
            {
                var saleNumber = $"S{targetDate:yyyyMMdd}-{bCode}-{sIdx:D3}";
                while (existingNumbers.Contains(saleNumber))
                {
                    sIdx++;
                    saleNumber = $"S{targetDate:yyyyMMdd}-{bCode}-{sIdx:D3}";
                }
                existingNumbers.Add(saleNumber);
                sIdx++;

                var saleId = Guid.NewGuid();
                // Times spread between 01:00 UTC (09:00 PHT) and 05:30 UTC (13:30 PHT)
                var saleDateUtc = targetDate.AddMinutes(rng.Next(60, 330)).AddSeconds(rng.Next(0, 60));

                var chunk = bps.Skip(offset).Take(itemsPerReceipt).ToList();
                var saleItems = new List<SaleItem>();

                foreach (var bp in chunk)
                {
                    coveredProductIds.Add(bp.ProductId);

                    var unitPrice = bp.SellingPrice > 0
                        ? bp.SellingPrice
                        : (bp.Product.UnitPrice > 0 ? bp.Product.UnitPrice : 750m);
                    var costPrice = bp.DefaultCostPrice > 0
                        ? bp.DefaultCostPrice
                        : (bp.Product.CostPrice > 0 ? bp.Product.CostPrice : Math.Round(unitPrice * 0.68m, 2, MidpointRounding.AwayFromZero));

                    var qty = rng.Next(1, 11); // 1 to 10 qty (tons) per product
                    var lineTotal = Math.Round(qty * unitPrice, 2, MidpointRounding.AwayFromZero);
                    var profit = Math.Round(lineTotal - (qty * costPrice), 2, MidpointRounding.AwayFromZero);

                    batchLookup.TryGetValue((branch.Id, bp.ProductId), out var batch);
                    var stockBefore = batch?.Quantity ?? 50;
                    if (batch != null && batch.Quantity > qty)
                        batch.Quantity -= qty;

                    var item = new SaleItem
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        ProductId = bp.ProductId,
                        ProductBatchId = batch?.Id,
                        BatchCodeAtSale = batch?.BatchCode,
                        ProductName = bp.Product.Name,
                        ProductSku = bp.Product.Sku,
                        Quantity = qty,
                        UnitPrice = unitPrice,
                        SellingPriceAtSale = unitPrice,
                        CostPriceAtSale = costPrice,
                        ProfitAmount = profit,
                        Discount = 0,
                        LineTotal = lineTotal,
                        CreatedAt = saleDateUtc
                    };
                    saleItems.Add(item);
                    branchItems.Add(item);

                    branchInvTx.Add(new InventoryTransaction
                    {
                        Id = Guid.NewGuid(),
                        ProductId = bp.ProductId,
                        ProductBatchId = batch?.Id,
                        Type = InventoryTransactionType.Sale,
                        Quantity = -qty,
                        StockBefore = stockBefore,
                        StockAfter = Math.Max(0, stockBefore - qty),
                        Reference = saleNumber,
                        Notes = $"POS Sale at {branch.Name}",
                        UserId = cashier.Id,
                        CreatedAt = saleDateUtc
                    });
                }

                var subTotal = saleItems.Sum(it => it.LineTotal);
                var taxAmount = Math.Round(subTotal * 0.12m, 2, MidpointRounding.AwayFromZero);
                var totalAmount = subTotal + taxAmount;
                var grossProfit = saleItems.Sum(it => it.ProfitAmount);

                var payRoll = rng.Next(100);
                PaymentMethod method = payRoll < 45 ? PaymentMethod.Cash
                    : payRoll < 70 ? PaymentMethod.OnlineBank
                    : payRoll < 85 ? PaymentMethod.QRPH
                    : payRoll < 94 ? PaymentMethod.Charged
                    : PaymentMethod.Cheque;

                string custName = "Walk-in Client";
                Guid? custId = null;
                if (customers.Count > 0 && (method == PaymentMethod.Charged || method == PaymentMethod.Cheque || rng.Next(100) < 65))
                {
                    var c = customers[rng.Next(customers.Count)];
                    custName = c.Name;
                    custId = c.Id;
                }

                var sale = new Sale
                {
                    Id = saleId,
                    SaleNumber = saleNumber,
                    UserId = cashier.Id,
                    BranchId = branch.Id,
                    SubTotal = subTotal,
                    DiscountPercent = 0,
                    DiscountAmount = 0,
                    TaxMode = SaleTaxMode.Vat12,
                    TaxTypeLabel = "VAT 12%",
                    TaxRate = 0.12m,
                    TaxAmount = taxAmount,
                    WithholdingAmount = 0,
                    TotalAmount = totalAmount,
                    GrossProfit = grossProfit,
                    AmountPaid = method == PaymentMethod.Charged || method == PaymentMethod.Cheque ? 0 : totalAmount,
                    ChangeAmount = 0,
                    PaymentMethod = method,
                    Status = SaleStatus.Completed,
                    CustomerName = custName,
                    CustomerId = custId,
                    CreatedAt = saleDateUtc
                };

                var payment = new SalePayment
                {
                    Id = Guid.NewGuid(),
                    SaleId = saleId,
                    Method = method,
                    Amount = totalAmount,
                    DatePaid = saleDateUtc,
                    BankName = method == PaymentMethod.OnlineBank ? banks[rng.Next(banks.Length)] : null,
                    BankReferenceNumber = method == PaymentMethod.OnlineBank ? $"REF-{rng.Next(100000, 999999)}" : null,
                    QrphReference = method == PaymentMethod.QRPH ? $"QR-{rng.Next(100000, 999999)}" : null,
                    CreatedAt = saleDateUtc
                };

                if (method == PaymentMethod.Charged)
                {
                    branchReceivables.Add(new CustomerReceivable
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        CustomerId = custId,
                        CustomerName = custName,
                        TotalAmount = totalAmount,
                        PaidAmount = 0,
                        RemainingBalance = totalAmount,
                        DueDate = saleDateUtc.AddDays(30),
                        Status = ReceivableStatus.Unpaid,
                        Notes = $"Credit terms Net 30 for {saleNumber}",
                        CreatedAt = saleDateUtc
                    });
                }
                else if (method == PaymentMethod.Cheque)
                {
                    branchCheques.Add(new SaleCheque
                    {
                        Id = Guid.NewGuid(),
                        SaleId = saleId,
                        Type = ChequeType.PostDated,
                        Status = ChequeStatus.Pending,
                        BankName = banks[rng.Next(banks.Length)],
                        Branch = branch.Name,
                        ChequeNumber = $"CHK-2026-{chqSeq++:D4}",
                        AccountName = custName,
                        Amount = totalAmount,
                        MaturityDate = saleDateUtc.AddDays(15),
                        ProcessedByUserId = cashier.Id,
                        CreatedAt = saleDateUtc
                    });
                }

                branchSales.Add(sale);
                branchPayments.Add(payment);
            }

            await db.Sales.AddRangeAsync(branchSales);
            await db.SaleItems.AddRangeAsync(branchItems);
            await db.SalePayments.AddRangeAsync(branchPayments);
            await db.InventoryTransactions.AddRangeAsync(branchInvTx);
            if (branchReceivables.Count > 0) await db.CustomerReceivables.AddRangeAsync(branchReceivables);
            if (branchCheques.Count > 0) await db.SaleCheques.AddRangeAsync(branchCheques);
            await db.SaveChangesAsync();

            var branchVat = branchSales.Sum(s => s.TaxAmount);
            var branchRev = branchSales.Sum(s => s.TotalAmount);
            totalSales += branchSales.Count;
            totalItems += branchItems.Count;
            totalVat += branchVat;
            totalRevenue += branchRev;

            Console.WriteLine($"Branch {branch.Name} ({branch.Code}): {branchSales.Count} sales, {coveredProductIds.Count}/{bps.Count} distinct products sold (1-10 qty), VAT: PHP {branchVat:N2}, Total: PHP {branchRev:N2}");
        }

        Console.WriteLine($"\n=== COMPLETE ({targetDate:yyyy-MM-dd}) ===");
        Console.WriteLine($"Total Sales: {totalSales:N0} | Total Items: {totalItems:N0} | Total VAT (12%): PHP {totalVat:N2} | Total Revenue: PHP {totalRevenue:N2}");
        return 0;
    }

    private static async Task<int> SetPasswordAsync(WebApplication app, string[] args)
    {
        var email = GetOption(args, "--email")?.Trim().ToLowerInvariant();
        var password = GetOption(args, "--password");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Usage: admin set-password --email <email> --password <password>");
            return 1;
        }

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            Console.Error.WriteLine($"User not found: {email}");
            return 1;
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
        await db.SaveChangesAsync();
        Console.WriteLine($"Password updated for {email}");
        return 0;
    }

    private static async Task<int> DisableDemoUsersAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var demos = new[] { "demo.owner@steeltrack.com", "demo.cashier@steeltrack.com" };
        var users = await db.Users.Where(u => demos.Contains(u.Email)).ToListAsync();
        foreach (var u in users)
            u.IsActive = false;

        await db.SaveChangesAsync();
        Console.WriteLine($"Deactivated {users.Count} demo account(s). Create new users in Settings → Users.");
        return 0;
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }

        return null;
    }

    private static int PrintUsage()
    {
        Console.WriteLine("""
            Admin commands (run after deploy):
              admin set-password --email <email> --password <password>
              admin disable-demo-users
              admin db-counts
              admin seed-sales [--from YYYY-MM-DD] [--to YYYY-MM-DD] [--clear-existing]
              admin seed-empty-and-today
              admin seed-today-and-stock [--qty 50]
              admin seed-today-all-products [--date YYYY-MM-DD]
            """);
        return 1;
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoService.App;
using AutoService.App.Utils; // SessionContext
using AutoService.Data.Reports.ViewModels;

namespace AutoService.Data.Reports
{
    /// <summary>
    /// Единая точка получения данных под печатные шаблоны.
    /// Один вход (id документа) -> одна строгая VM под шаблон.
    /// </summary>
    public static class ReportQueries
    {
        /// <summary>
        /// Данные для шаблона «Заказ-наряд (A4)».
        /// Налог: для запчастей — 20% по умолчанию; для работ — не начисляется.
        /// </summary>
        public static async Task<WorkOrderReportVM> GetWorkOrder(SessionContext session, Guid woId, CancellationToken ct = default)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            // 1) Заголовок/клиент/ТС
            const string Q_HEADER = @"
SELECT w.""WONumber"" AS Number, w.""WODate"" AS Date, w.""Status"",
       c.""Name""   AS CustomerName, c.""Phone"" AS CustomerPhone, c.""Email"" AS CustomerEmail, c.""Address"" AS CustomerAddress,
       v.""VIN""    AS Vin, v.""PlateNumber"" AS Plate, v.""Make"", v.""Model"", v.""Year""
FROM doc.""WorkOrder"" w
LEFT JOIN ref.""Customer"" c ON c.""CustomerID"" = w.""CustomerID""
LEFT JOIN ref.""Vehicle""  v ON v.""VehicleID""  = w.""VehicleID""
WHERE w.""WOID"" = @wo;";

            var h = await session.Sql.QuerySingleOrDefaultAsync<dynamic>(Q_HEADER, new { wo = woId });
            if (h == null)
                throw new InvalidOperationException($"Work order {woId} not found.");

            // 2) Работы (налог по работам не считаем)
            const string Q_LABOR = @"
SELECT so.""Name""                         AS Operation,
       wl.""QtyHours""::numeric(18,2)      AS Hours,
       wl.""PricePerHour""::numeric(18,2)  AS Rate,
       wl.""DiscountPct""::numeric(18,2)   AS DiscountPct,
       wl.""LineTotal""::numeric(18,2)     AS Amount,
       NULL::numeric(18,2)                 AS TaxRate
FROM doc.""WOLabor"" wl
JOIN ref.""ServiceOperation"" so ON so.""ServiceID"" = wl.""ServiceID""
WHERE wl.""WOID"" = @wo
ORDER BY so.""Name"";";

            // 3) Запчасти (ставка берётся в коде — 20%)
            const string Q_PARTS = @"
SELECT p.""SKU""                          AS Sku,
       p.""Name""                         AS Name,
       'шт.'::text                        AS Unit,
       wp.""QtyUsed""::numeric(18,2)      AS Qty,
       wp.""PricePerUnit""::numeric(18,2) AS Price,
       wp.""DiscountPct""::numeric(18,2)  AS DiscountPct,
       wp.""LineTotal""::numeric(18,2)    AS Amount,
       NULL::numeric(18,2)                AS TaxRate
FROM doc.""WOPart"" wp
JOIN ref.""Part"" p   ON p.""PartID"" = wp.""PartID""
WHERE wp.""WOID"" = @wo
ORDER BY p.""Name"";";

            var laborRows = (await session.Sql.QueryAsync<dynamic>(Q_LABOR, new { wo = woId })).ToList();
            var partRows = (await session.Sql.QueryAsync<dynamic>(Q_PARTS, new { wo = woId })).ToList();

            // 4) Map -> VM
            var vm = new WorkOrderReportVM
            {
                title = $"Заказ-наряд {DGet<string>(h, "Number") ?? ""} от {(DGet<DateTime?>(h, "Date") ?? DateTime.Today):dd.MM.yyyy}",
                header = new WorkOrderReportVM.HeaderVM
                {
                    number = DGet<string>(h, "Number"),
                    date = DGet<DateTime?>(h, "Date"),
                    status = DGet<string>(h, "Status")
                },
                customer = new WorkOrderReportVM.CustomerVM
                {
                    name = DGet<string>(h, "CustomerName"),
                    phone = DGet<string>(h, "CustomerPhone"),
                    email = DGet<string>(h, "CustomerEmail"),
                    address = DGet<string>(h, "CustomerAddress")
                },
                vehicle = new WorkOrderReportVM.VehicleVM
                {
                    vin = DGet<string>(h, "Vin"),
                    plate = DGet<string>(h, "Plate"),
                    make = DGet<string>(h, "Make"),
                    model = DGet<string>(h, "Model"),
                    year = DGet<int?>(h, "Year")
                }
            };

            // Работы
            decimal laborSubtotal = 0m;
            foreach (var x in laborRows)
            {
                var hours = DGet<decimal>(x, "Hours");
                var rate = DGet<decimal>(x, "Rate");
                var disc = DGet<decimal?>(x, "DiscountPct") ?? 0m;
                var amountDb = DGet<decimal?>(x, "Amount") ?? 0m;

                var amount = amountDb > 0m ? amountDb : Money(hours * rate * (1 - disc / 100m));

                vm.labor.Add(new WorkOrderReportVM.LaborLineVM
                {
                    operation = DGet<string>(x, "Operation") ?? string.Empty,
                    hours = hours,
                    rate = rate,
                    amount = amount
                });

                laborSubtotal = Money(laborSubtotal + amount);
            }

            // Запчасти
            const decimal DEFAULT_PARTS_TAX = 20m;
            decimal partsSubtotal = 0m;
            decimal partsTaxTotal = 0m;

            foreach (var x in partRows)
            {
                var qty = DGet<decimal>(x, "Qty");
                var price = DGet<decimal>(x, "Price");
                var disc = DGet<decimal?>(x, "DiscountPct") ?? 0m;
                var amountDb = DGet<decimal?>(x, "Amount") ?? 0m;

                var amount = amountDb > 0m ? amountDb : Money(qty * price * (1 - disc / 100m));
                var tax = Money(amount * DEFAULT_PARTS_TAX / 100m);

                vm.parts.Add(new WorkOrderReportVM.PartLineVM
                {
                    sku = DGet<string>(x, "Sku"),
                    name = DGet<string>(x, "Name") ?? string.Empty,
                    unit = DGet<string>(x, "Unit") ?? "шт.",
                    qty = qty,
                    price = price,
                    amount = amount
                });

                partsSubtotal = Money(partsSubtotal + amount);
                partsTaxTotal = Money(partsTaxTotal + tax);
            }

            vm.totals = new WorkOrderReportVM.TotalsVM
            {
                labor = laborSubtotal,
                parts = partsSubtotal,
                tax = Money(partsTaxTotal),        // по работам 0
                grand = Money(laborSubtotal + partsSubtotal + partsTaxTotal)
            };

            vm.signatures = new WorkOrderReportVM.SignaturesVM
            {
                advisor = "",
                customer = ""
            };

            return vm;
        }

        /// <summary>
        /// Данные для шаблонов счёта клиенту (Invoice).
        /// </summary>
        public static async Task<CustomerInvoiceVM> GetCustomerInvoice(SessionContext session, Guid invId, CancellationToken ct = default)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            // 1) Заголовок счёта + клиент + связь с нарядом (если есть)
            const string Q_INV = @"
SELECT i.""CustomerInvoiceID""                  AS InvId,
       i.""InvoiceNumber""                      AS Number,
       i.""InvoiceDate""                        AS Date,
       i.""Status""                             AS Status,
       COALESCE(i.""TotalAmount"",0)::numeric(18,2) AS TotalAmount,
       i.""CustomerID""                         AS CustomerId,
       i.""WOID""                               AS WorkOrderId,
       c.""Name""                               AS CustomerName,
       c.""Phone""                              AS CustomerPhone,
       c.""Email""                              AS CustomerEmail,
       c.""Address""                            AS CustomerAddress,
       w.""WONumber""                           AS WorkOrderNumber
FROM doc.""CustomerInvoice"" i
LEFT JOIN ref.""Customer"" c ON c.""CustomerID"" = i.""CustomerID""
LEFT JOIN doc.""WorkOrder"" w ON w.""WOID"" = i.""WOID""
WHERE i.""CustomerInvoiceID"" = @id;";

            var hdr = await session.Sql.QuerySingleOrDefaultAsync<dynamic>(Q_INV, new { id = invId });
            if (hdr == null)
                throw new InvalidOperationException($"Invoice {invId} not found.");

            var vm = new CustomerInvoiceVM
            {
                title = $"Счёт {DGet<string>(hdr, "Number") ?? ""} от {(DGet<DateTime?>(hdr, "Date") ?? DateTime.Today):dd.MM.yyyy}",
                header = new CustomerInvoiceVM.HeaderVM
                {
                    number = DGet<string>(hdr, "Number"),
                    date = DGet<DateTime?>(hdr, "Date"),
                    status = DGet<string>(hdr, "Status"),
                    work_order_number = DGet<string>(hdr, "WorkOrderNumber")
                },
                customer = new CustomerInvoiceVM.CustomerVM
                {
                    name = DGet<string>(hdr, "CustomerName"),
                    phone = DGet<string>(hdr, "CustomerPhone"),
                    email = DGet<string>(hdr, "CustomerEmail"),
                    address = DGet<string>(hdr, "CustomerAddress")
                }
            };

            // --- аккуратно извлекаем WOID без Nullable<Guid>.HasValue ---
            var woRaw = DGetObj(hdr, "WorkOrderId");
            var hasWo = false;
            Guid woGuid = Guid.Empty;
            if (woRaw is Guid g1) { woGuid = g1; hasWo = true; }
            else if (woRaw is string s1 && Guid.TryParse(s1, out var g2)) { woGuid = g2; hasWo = true; }

            // 2) Линии счёта: сперва пробуем строки самого счёта, иначе — строки наряда
            var invoiceLines = new List<CustomerInvoiceVM.LineVM>();
            var linesFromInvoice = false;

            try
            {
                const string Q_INV_LINES = @"
SELECT l.""Type""                 AS Type,
       l.""Description""          AS Description,
       l.""Qty""::numeric(18,2)   AS Qty,
       l.""Price""::numeric(18,2) AS Price,
       l.""Amount""::numeric(18,2) AS Amount
FROM doc.""CustomerInvoiceLine"" l
WHERE l.""CustomerInvoiceID"" = @inv
ORDER BY l.""LineNo"";";
                var raw = (await session.Sql.QueryAsync<dynamic>(Q_INV_LINES, new { inv = invId })).ToList();

                foreach (var x in raw)
                {
                    var typeRaw = (DGet<string>(x, "Type") ?? "").Trim();
                    var type = typeRaw switch
                    {
                        "Labor" => "Работа",
                        "Part" => "Запчасть",
                        _ => string.IsNullOrEmpty(typeRaw) ? "Запчасть" : typeRaw
                    };

                    var qty = DGet<decimal?>(x, "Qty") ?? 0m;
                    var price = DGet<decimal?>(x, "Price") ?? 0m;
                    var amountDb = DGet<decimal?>(x, "Amount") ?? 0m;
                    var amount = amountDb > 0m ? amountDb : Money(qty * price);

                    invoiceLines.Add(new CustomerInvoiceVM.LineVM
                    {
                        type = type,
                        description = DGet<string>(x, "Description") ?? "",
                        qty = qty,
                        price = price,
                        amount = amount
                    });
                }

                linesFromInvoice = invoiceLines.Count > 0;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ReportQueries] Invoice lines table not used: {ex.Message}");
            }

            if (!linesFromInvoice && hasWo)
            {
                const string Q_LABOR_FROM_WO = @"
SELECT so.""Name"" AS Operation,
       wl.""QtyHours""::numeric(18,2)     AS Qty,
       wl.""PricePerHour""::numeric(18,2) AS Price,
       wl.""LineTotal""::numeric(18,2)    AS Amount
FROM doc.""WOLabor"" wl
JOIN ref.""ServiceOperation"" so ON so.""ServiceID"" = wl.""ServiceID""
WHERE wl.""WOID"" = @wo
ORDER BY so.""Name"";";

                const string Q_PARTS_FROM_WO = @"
SELECT p.""Name"" AS Name,
       wp.""QtyUsed""::numeric(18,2)      AS Qty,
       wp.""PricePerUnit""::numeric(18,2) AS Price,
       wp.""LineTotal""::numeric(18,2)    AS Amount
FROM doc.""WOPart"" wp
JOIN ref.""Part"" p ON p.""PartID"" = wp.""PartID""
WHERE wp.""WOID"" = @wo
ORDER BY p.""Name"";";

                var lab = (await session.Sql.QueryAsync<dynamic>(Q_LABOR_FROM_WO, new { wo = woGuid })).ToList();
                foreach (var x in lab)
                {
                    var qty = DGet<decimal?>(x, "Qty") ?? 0m;
                    var price = DGet<decimal?>(x, "Price") ?? 0m;
                    var amountDb = DGet<decimal?>(x, "Amount") ?? 0m;
                    var amount = amountDb > 0m ? amountDb : Money(qty * price);

                    invoiceLines.Add(new CustomerInvoiceVM.LineVM
                    {
                        type = "Работа",
                        description = DGet<string>(x, "Operation") ?? "",
                        qty = qty,
                        price = price,
                        amount = amount
                    });
                }

                var partsS = (await session.Sql.QueryAsync<dynamic>(Q_PARTS_FROM_WO, new { wo = woGuid })).ToList();
                foreach (var x in partsS)
                {
                    var qty = DGet<decimal?>(x, "Qty") ?? 0m;
                    var price = DGet<decimal?>(x, "Price") ?? 0m;
                    var amountDb = DGet<decimal?>(x, "Amount") ?? 0m;
                    var amount = amountDb > 0m ? amountDb : Money(qty * price);

                    invoiceLines.Add(new CustomerInvoiceVM.LineVM
                    {
                        type = "Запчасть",
                        description = DGet<string>(x, "Name") ?? "",
                        qty = qty,
                        price = price,
                        amount = amount
                    });
                }
            }

            vm.lines = invoiceLines;

            // 3) Totals: налог считаем как 20% от запчастей
            decimal labor = 0m, parts = 0m;
            foreach (var ln in invoiceLines)
            {
                if (string.Equals(ln.type, "Работа", StringComparison.OrdinalIgnoreCase))
                    labor = Money(labor + ln.amount);
                else
                    parts = Money(parts + ln.amount);
            }

            const decimal TAX_PCT = 20m;
            var tax = Money(parts * TAX_PCT / 100m);
            var grand = Money(labor + parts + tax);

            // 4) Платежи по счёту
            var payments = new List<CustomerInvoiceVM.PaymentVM>();
            decimal paidSum = 0m;
            try
            {
                const string Q_PAY = @"
SELECT p.""PaymentDate""                    AS Date,
       pm.""Name""                          AS Method,
       COALESCE(p.""Amount"",0)::numeric(18,2) AS Amount
FROM doc.""CustomerPayment"" p
LEFT JOIN ref.""PaymentMethod"" pm ON pm.""PaymentMethodID"" = p.""PaymentMethodID""
WHERE p.""CustomerInvoiceID"" = @inv
ORDER BY p.""PaymentDate"";";

                var pr = (await session.Sql.QueryAsync<dynamic>(Q_PAY, new { inv = invId })).ToList();
                foreach (var x in pr)
                {
                    var amount = DGet<decimal?>(x, "Amount") ?? 0m;
                    payments.Add(new CustomerInvoiceVM.PaymentVM
                    {
                        date = DGet<DateTime?>(x, "Date") ?? DateTime.MinValue,
                        method = DGet<string>(x, "Method") ?? "",
                        amount = amount
                    });
                    paidSum = Money(paidSum + amount);
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ReportQueries] Payments not loaded: {ex.Message}");
            }

            var due = Money(grand - paidSum);
            var paidFlag = due == 0m;

            vm.totals = new CustomerInvoiceVM.TotalsVM
            {
                labor = labor,
                parts = parts,
                tax = tax,
                grand = grand,
                due = due,
                paid = paidFlag
            };
            vm.payments = payments;

            // 5) Контрольная проверка суммы документа (если поле заполняется)
            var docTotal = DGet<decimal?>(hdr, "TotalAmount") ?? 0m;
            if (docTotal != grand)
                Trace.WriteLine($"[ReportQueries] WARNING: invoice grand ({grand:N2}) != header TotalAmount ({docTotal:N2}) for InvID={invId}");

            return vm;
        }

        /// <summary>
        /// Данные для «Требование-накладная (списание по наряду)».
        /// </summary>
        public static async Task<WOGoodsIssueVM> GetWOGoodsIssue(SessionContext session, Guid woId, CancellationToken ct = default)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            // Заголовок: номер/дата наряда
            const string Q_WO = @"
SELECT w.""WONumber"" AS Number, w.""WODate"" AS Date
FROM doc.""WorkOrder"" w
WHERE w.""WOID"" = @wo;";

            // Уникальные склады по строкам списания
            const string Q_WAREHOUSES = @"
SELECT DISTINCT wh.""Code"" AS Code
FROM doc.""WOPart"" wp
JOIN ref.""Warehouse"" wh ON wh.""WarehouseID"" = wp.""WarehouseID""
WHERE wp.""WOID"" = @wo
ORDER BY wh.""Code"";";

            // Строки списания
            const string Q_PARTS = @"
SELECT p.""SKU""                          AS Sku,
       p.""Name""                         AS Name,
       wp.""QtyUsed""::numeric(18,2)      AS Qty,
       wp.""PricePerUnit""::numeric(18,2) AS Price,
       wp.""LineTotal""::numeric(18,2)    AS Amount
FROM doc.""WOPart"" wp
JOIN ref.""Part"" p ON p.""PartID"" = wp.""PartID""
WHERE wp.""WOID"" = @wo
ORDER BY p.""Name"";";

            var hdr = await session.Sql.QuerySingleOrDefaultAsync<dynamic>(Q_WO, new { wo = woId });
            if (hdr == null)
                throw new InvalidOperationException($"Work order {woId} not found.");

            // Склады
            List<string> whCodes;
            try
            {
                whCodes = (await session.Sql.QueryAsync<string>(Q_WAREHOUSES, new { wo = woId })).ToList();
            }
            catch
            {
                var dyn = (await session.Sql.QueryAsync<dynamic>(Q_WAREHOUSES, new { wo = woId })).ToList();
                whCodes = dyn
                    .Select(x => (string)(DGet<string>(x, "Code") ?? string.Empty))
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct()
                    .OrderBy(s => s)
                    .ToList();
            }

            // Строки списания
            var rows = (await session.Sql.QueryAsync<dynamic>(Q_PARTS, new { wo = woId })).ToList();

            var vm = new WOGoodsIssueVM
            {
                wo_number = DGet<string>(hdr, "Number") ?? "",
                date = DGet<DateTime?>(hdr, "Date"),
            };

            // Заголовок
            var dt = vm.date ?? DateTime.Today;
            vm.title = $"Списание по наряду {vm.wo_number} от {dt:dd.MM.yyyy}";

            // Склад-источник
            if (whCodes.Count == 0) vm.warehouse = "";
            else if (whCodes.Count == 1) vm.warehouse = whCodes[0];
            else
            {
                var preview = string.Join(", ", whCodes.Take(4));
                vm.warehouse = whCodes.Count > 4 ? $"Несколько: {preview}…" : $"Несколько: {preview}";
            }

            // Линии
            foreach (var x in rows)
            {
                var qty = DGet<decimal?>(x, "Qty") ?? 0m;
                var price = DGet<decimal?>(x, "Price") ?? 0m;
                var amountDb = DGet<decimal?>(x, "Amount") ?? 0m;
                var amount = amountDb > 0m ? amountDb : Money(qty * price);

                vm.parts.Add(new WOGoodsIssueVM.LineVM
                {
                    sku = DGet<string>(x, "Sku"),
                    name = DGet<string>(x, "Name") ?? "",
                    unit = "шт.",
                    qty = qty,
                    price = price,
                    amount = amount
                });
            }

            // Ответственные — пока пустые
            vm.storekeeper = "";
            vm.mechanic = "";

            return vm;
        }

        // === Helpers ===

        private static decimal Money(decimal v) =>
            Math.Round(v, 2, MidpointRounding.AwayFromZero);

        private static object? DGetObj(dynamic d, string name)
        {
            if (d is null) return null;

            if (d is IDictionary<string, object> dict)
            {
                if (dict.TryGetValue(name, out var v)) return v;
                var lower = name.ToLowerInvariant();
                foreach (var kv in dict)
                    if (string.Equals(kv.Key, lower, StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                return null;
            }

            var t = d.GetType();
            var pi = t.GetProperty(name)
                  ?? t.GetProperty(name.ToLowerInvariant())
                  ?? t.GetProperty(name.ToUpperInvariant());
            return pi?.GetValue(d);
        }

        private static T? DGet<T>(dynamic d, string name)
        {
            var v = DGetObj(d, name);
            if (v == null || v is DBNull) return default;

            var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
            try { return (T)Convert.ChangeType(v, target); }
            catch { return (T)v; }
        }

        private static Guid? AsGuidNullable(object? v)
        {
            if (v == null || v is DBNull) return null;
            if (v is Guid g) return g;
            if (v is string s && Guid.TryParse(s, out var gx)) return gx;
            return null;
        }
    }
}

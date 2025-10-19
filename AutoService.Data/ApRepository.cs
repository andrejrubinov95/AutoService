using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoService.Data
{
    public interface IApRepository
    {
        Task<PurchaseOrderDto> CreatePOAsync(PurchaseOrderCreate dto, CancellationToken ct = default);
        Task<SupplierInvoiceDto> PostSupplierInvoiceAsync(SupplierInvoicePost dto, CancellationToken ct = default);
        Task ApplySupplierPaymentAsync(Guid supplierPaymentId, CancellationToken ct = default);
    }

    public sealed class ApRepository : IApRepository
    {
        private readonly ISqlRunner _sql;
        public ApRepository(ISqlRunner sql) => _sql = sql;

        /// <summary>
        /// Создаёт заказ поставщику + позиции (POItem). Статус по умолчанию Draft.
        /// </summary>
        public async Task<PurchaseOrderDto> CreatePOAsync(PurchaseOrderCreate dto, CancellationToken ct = default)
        {
            return await _sql.WithTransactionAsync(async tx =>
            {
                const string insPO = @"
INSERT INTO doc.""PurchaseOrder""
  (""POID"", ""SupplierID"", ""CreatedBy_EmployeeID"", ""PONumber"", ""PODate"", ""Status"", ""ExpectedDate"", ""Notes"")
VALUES
  (COALESCE(@POID, gen_random_uuid()), @SupplierId, @CreatedByEmployeeId,
   COALESCE(@PONumber, 'PO-'||to_char(now(),'YYYYMMDD')||'-'||lpad((floor(random()*100000))::int::text,5,'0')),
   COALESCE(@PODate, current_date), COALESCE(@Status,'Draft'), @ExpectedDate, @Notes)
RETURNING
  ""POID"" as POId, ""PONumber"" as PONumber, ""PODate"" as PODate, ""Status"" as Status,
  ""SupplierID"" as SupplierId, ""CreatedBy_EmployeeID"" as CreatedByEmployeeId, ""ExpectedDate"", ""Notes"";
";
                var po = await _sql.QuerySingleAsync<PurchaseOrderDto>(insPO, new
                {
                    dto.POId,
                    dto.SupplierId,
                    dto.CreatedByEmployeeId,
                    dto.PONumber,
                    dto.PODate,
                    dto.Status,
                    dto.ExpectedDate,
                    dto.Notes
                }, tx: tx);

                if (dto.Items != null)
                {
                    const string insItem = @"
INSERT INTO doc.""POItem""
  (""POItemID"", ""POID"", ""PartID"", ""QtyOrdered"", ""UnitPrice"", ""TaxRateID_Override"")
VALUES
  (COALESCE(@POItemId, gen_random_uuid()), @POId, @PartId, @QtyOrdered, @UnitPrice, @TaxRateIdOverride)
RETURNING
  ""POItemID"" as POItemId, ""POID"" as POId, ""PartID"" as PartId, ""QtyOrdered"", ""UnitPrice"", ""TaxRateID_Override"" as TaxRateIdOverride;
";
                    foreach (var it in dto.Items)
                        _ = await _sql.QuerySingleAsync<POItemDto>(insItem, new
                        {
                            it.POItemId, POId = po.POId, it.PartId, it.QtyOrdered, it.UnitPrice, it.TaxRateIdOverride
                        }, tx: tx);
                }

                return po;
            }, ct: ct);
        }

        /// <summary>
        /// Регистрирует поступление от поставщика (SupplierInvoice) и формирует приход на склад (StockMovement IN).
        /// Так как в схеме нет строк инвойса, приход формируем по переданному списку позиций.
        /// </summary>
        public async Task<SupplierInvoiceDto> PostSupplierInvoiceAsync(SupplierInvoicePost dto, CancellationToken ct = default)
        {
            return await _sql.WithTransactionAsync(async tx =>
            {
                // 1) Создаём SupplierInvoice (итоги посчитаем из позиций)
                const string insInv = @"
INSERT INTO doc.""SupplierInvoice""
  (""SuppInvID"", ""SupplierID"", ""ReceivedBy_EmployeeID"", ""InvNumber"", ""InvDate"", ""TotalAmount"", ""TaxAmount"", ""Status"", ""Notes"")
VALUES
  (COALESCE(@SuppInvId, gen_random_uuid()), @SupplierId, @ReceivedByEmployeeId, @InvNumber,
   COALESCE(@InvDate, current_date), 0, 0, 'Open', @Notes)
RETURNING
  ""SuppInvID"" as SuppInvId, ""SupplierID"" as SupplierId, ""ReceivedBy_EmployeeID"" as ReceivedByEmployeeId,
  ""InvNumber"", ""InvDate"", ""TotalAmount"", ""TaxAmount"", ""Status"", ""Notes"";
";
                var inv = await _sql.QuerySingleAsync<SupplierInvoiceDto>(insInv, new
                {
                    dto.SuppInvId,
                    dto.SupplierId,
                    dto.ReceivedByEmployeeId,
                    dto.InvNumber,
                    dto.InvDate,
                    dto.Notes
                }, tx: tx);

                // 2) По каждой позиции создаём приход IN + копим суммы
                decimal total = 0m;
                decimal totalTax = 0m;

                const string insMove = @"
INSERT INTO inv.""StockMovement""
  (""StockMoveID"", ""WarehouseID"", ""PartID"", ""MoveType"", ""Qty"", ""UnitPrice"", ""MoveDateTime"", ""SourceDocType"", ""SourceDocID"", ""Notes"")
VALUES
  (gen_random_uuid(), @WarehouseId, @PartId, 'IN', @Qty, @UnitPrice, now(), 'SupplierInvoice', @SuppInvId, @Note);
";

                const string selTax = @"SELECT ""TaxRateID"" FROM ref.""Part"" WHERE ""PartID""=@PartId;";

                if (dto.Items != null)
                {
                    foreach (var it in dto.Items)
                    {
                        // движение IN
                        await _sql.ExecuteAsync(insMove, new
                        {
                            it.WarehouseId, it.PartId, it.Qty, it.UnitPrice,
                            SuppInvId = inv.SuppInvId,
                            Note = "Supplier invoice " + inv.InvNumber
                        }, tx: tx);

                        // сумма и налог
                        var lineAmount = it.Qty * it.UnitPrice;
                        total += lineAmount;

                        var taxRateId = await _sql.QuerySingleOrDefaultAsync<Guid?>(selTax, new { it.PartId }, tx: tx);
                        if (taxRateId.HasValue)
                        {
                            var tax = await _sql.QuerySingleAsync<decimal>(
                                "ref.tax_calc",
                                new { p_taxrate = taxRateId.Value, p_amount = lineAmount },
                                commandType: System.Data.CommandType.StoredProcedure,
                                tx: tx);
                            totalTax += tax;
                        }
                    }
                }

                // 3) Обновим итоговые суммы инвойса
                const string updTotals = @"
UPDATE doc.""SupplierInvoice""
SET ""TotalAmount""=@Total, ""TaxAmount""=@Tax
WHERE ""SuppInvID""=@SuppInvId
RETURNING
  ""SuppInvID"" as SuppInvId, ""SupplierID"" as SupplierId, ""ReceivedBy_EmployeeID"" as ReceivedByEmployeeId,
  ""InvNumber"", ""InvDate"", ""TotalAmount"", ""TaxAmount"", ""Status"", ""Notes"";
";
                inv = await _sql.QuerySingleAsync<SupplierInvoiceDto>(updTotals,
                    new { SuppInvId = inv.SuppInvId, Total = total, Tax = totalTax }, tx: tx);

                return inv;
            }, ct: ct);
        }

        /// <summary>
        /// Подтверждает платеж поставщику (вызов процедуры БД).
        /// Запись платежа создаётся в другом месте; здесь — только подтверждение бизнес-правилом.
        /// </summary>
        public Task ApplySupplierPaymentAsync(Guid supplierPaymentId, CancellationToken ct = default)
            => _sql.ExecuteProcAsync("doc.ap_apply_payment", new { p_pay = supplierPaymentId }, ct: ct);
    }

    // =================== DTOs / Create ===================

    public sealed record PurchaseOrderCreate(
        Guid? POId,
        Guid SupplierId,
        Guid CreatedByEmployeeId,
        string? PONumber,
        DateTime? PODate,
        string? Status,
        DateTime? ExpectedDate,
        string? Notes,
        IReadOnlyList<POItemCreate>? Items);

    public sealed record POItemCreate(Guid? POItemId, Guid PartId, decimal QtyOrdered, decimal UnitPrice, Guid? TaxRateIdOverride);

    public sealed record PurchaseOrderDto(Guid POId, string PONumber, DateTime PODate, string Status, Guid SupplierId, Guid CreatedByEmployeeId, DateTime? ExpectedDate, string? Notes);
    public sealed record POItemDto(Guid POItemId, Guid POId, Guid PartId, decimal QtyOrdered, decimal UnitPrice, Guid? TaxRateIdOverride);

    public sealed record SupplierInvoicePost(
        Guid? SuppInvId,
        Guid SupplierId,
        Guid ReceivedByEmployeeId,
        string InvNumber,
        DateTime? InvDate,
        string? Notes,
        IReadOnlyList<SupplierInvoiceItem>? Items);

    public sealed record SupplierInvoiceItem(Guid WarehouseId, Guid PartId, decimal Qty, decimal UnitPrice);

    public sealed record SupplierInvoiceDto(Guid SuppInvId, Guid SupplierId, Guid ReceivedByEmployeeId, string InvNumber, DateTime InvDate, decimal TotalAmount, decimal TaxAmount, string Status, string? Notes);
}

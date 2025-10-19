using System;
using System.Collections.Generic;
using System.Linq;                 // <-- нужно для ToList()
using System.Threading;
using System.Threading.Tasks;

namespace AutoService.Data
{
    public interface IInvRepository
    {
        /// <summary>
        /// Остатки на текущий момент из rpt.vw_InventoryOnDate.
        /// Фильтры: по складу и строке поиска (SKU/Название).
        /// </summary>
        Task<IReadOnlyList<InventoryRowDto>> GetInventoryAsync(
            Guid? warehouseId = null, string? search = null, CancellationToken ct = default);

        /// <summary>
        /// Алерты «ниже минимального остатка» (из rpt.vw_MinStockAlerts).
        /// </summary>
        Task<IReadOnlyList<MinStockAlertDto>> GetMinStockAlertsAsync(CancellationToken ct = default);

        /// <summary>
        /// Инвентаризация: проставляет метку времени snapshot для всех остатков.
        /// Корректировки выполняются отдельными движениями ADJ.
        /// </summary>
        Task InventorySnapshotAsync(DateTimeOffset at, CancellationToken ct = default);
    }

    public sealed class InvRepository : IInvRepository
    {
        private readonly ISqlRunner _sql;
        public InvRepository(ISqlRunner sql) => _sql = sql;

        public async Task<IReadOnlyList<InventoryRowDto>> GetInventoryAsync(
            Guid? warehouseId = null, string? search = null, CancellationToken ct = default)
        {
            const string sql = @"
SELECT
  ""WarehouseID""   AS WarehouseId,
  ""WarehouseCode"" AS WarehouseCode,
  ""PartID""        AS PartId,
  ""SKU"",
  ""PartName""      AS PartName,
  ""QtyOnHand"",
  ""QtyReserved"",
  ""RecalcDate""
FROM rpt.""vw_InventoryOnDate""
WHERE (@wh IS NULL OR ""WarehouseID"" = @wh)
  AND (@q  IS NULL OR ""SKU"" ILIKE '%'||@q||'%' OR ""PartName"" ILIKE '%'||@q||'%')
ORDER BY ""WarehouseCode"", ""SKU"";";

            var rows = await _sql.QueryAsync<InventoryRowDto>(
                sql,
                new { wh = warehouseId, q = string.IsNullOrWhiteSpace(search) ? null : search },
                ct: ct);

            return rows.ToList(); // List<T> реализует IReadOnlyList<T>
        }

        public async Task<IReadOnlyList<MinStockAlertDto>> GetMinStockAlertsAsync(CancellationToken ct = default)
        {
            const string sql = @"
SELECT
  a.""WarehouseID"" AS WarehouseId,
  a.""PartID""      AS PartId,
  p.""SKU"",
  p.""Name""        AS PartName,
  b.""QtyOnHand""   AS QtyOnHand,
  p.""MinStock""    AS MinStock
FROM rpt.""vw_MinStockAlerts"" a
JOIN inv.""StockBalance"" b ON b.""WarehouseID"" = a.""WarehouseID"" AND b.""PartID"" = a.""PartID""
JOIN ref.""Part"" p         ON p.""PartID""      = a.""PartID""
ORDER BY p.""SKU"";";

            var rows = await _sql.QueryAsync<MinStockAlertDto>(sql, ct: ct);
            return rows.ToList();
        }

        public Task InventorySnapshotAsync(DateTimeOffset at, CancellationToken ct = default)
            => _sql.ExecuteProcAsync("inv.inv_inventory_snapshot", new { p_at = at }, ct: ct);
    }

    // ======================= DTOs =======================

    public sealed record InventoryRowDto(
        Guid WarehouseId,
        string WarehouseCode,
        Guid PartId,
        string SKU,
        string PartName,
        decimal QtyOnHand,
        decimal QtyReserved,
        DateTime RecalcDate);

    public sealed record MinStockAlertDto(
        Guid WarehouseId,
        Guid PartId,
        string SKU,
        string PartName,
        decimal QtyOnHand,
        decimal MinStock);
}

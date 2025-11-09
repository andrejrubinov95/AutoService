using System;
using System.Threading;
using System.Threading.Tasks;

namespace AutoService.Data
{
    public interface IWoRepository
    {
        Task<WorkOrderDto> CreateWOAsync(WoCreate dto, CancellationToken ct = default);
        Task<WOLaborDto> AddLaborAsync(WoLaborCreate dto, CancellationToken ct = default);
        Task<WOPartDto> AddPartAsync(WoPartCreate dto, CancellationToken ct = default);
        Task ConductWOAsync(Guid woId, CancellationToken ct = default);
    }

    public sealed class WoRepository : IWoRepository
    {
        private readonly ISqlRunner _sql;
        public WoRepository(ISqlRunner sql) => _sql = sql;

        /// <summary>
        /// Создаёт заказ-наряд. Если WONumber не задан — генерируется вид WO-YYYYMMDD-xxxxx.
        /// </summary>
        public Task<WorkOrderDto> CreateWOAsync(WoCreate dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO doc.""WorkOrder""
    (""WOID"", ""VehicleID"", ""CustomerID"", ""CreatedBy_EmployeeID"", ""WONumber"", ""WODate"", ""Status"", ""MileageAtIn"", ""WarrantyFlag"", ""Notes"")
VALUES
    (COALESCE(@WOID, gen_random_uuid()),
     @VehicleId, @CustomerId, @CreatedByEmployeeId,
     COALESCE(@WONumber, 'WO-'||to_char(now(),'YYYYMMDD')||'-'||lpad((floor(random()*100000))::int::text,5,'0')),
     COALESCE(@WODate, current_date),
     COALESCE(@Status,'Draft'),
     @MileageAtIn, COALESCE(@WarrantyFlag,false), @Notes)
RETURNING
    ""WOID""                  AS ""WoId"",
    ""WONumber""              AS ""WONumber"",
    ""WODate""                AS ""WODate"",
    ""Status""                AS ""Status"",
    ""CustomerID""            AS ""CustomerId"",
    ""VehicleID""             AS ""VehicleId"",
    ""CreatedBy_EmployeeID""  AS ""CreatedByEmployeeId"",
    ""MileageAtIn""           AS ""MileageAtIn"",
    ""WarrantyFlag""          AS ""WarrantyFlag"",
    ""Notes""                 AS ""Notes"";";

            return _sql.QuerySingleAsync<WorkOrderDto>(sql, new
            {
                dto.WOID,
                dto.VehicleId,
                dto.CustomerId,
                dto.CreatedByEmployeeId,
                dto.WONumber,
                dto.WODate,
                dto.Status,
                dto.MileageAtIn,
                dto.WarrantyFlag,
                dto.Notes
            }, ct: ct);
        }

        /// <summary>
        /// Добавляет строку работ. Если PricePerHour не задана — берётся ref.price_get(service,'Service',today).
        /// </summary>
        public Task<WOLaborDto> AddLaborAsync(WoLaborCreate dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO doc.""WOLabor""
    (""WOLaborID"", ""WOID"", ""ServiceID"", ""QtyHours"", ""PricePerHour"", ""DiscountPct"", ""Notes"")
VALUES
    (COALESCE(@WOLaborId, gen_random_uuid()),
     @WOId, @ServiceId, @QtyHours,
     COALESCE(@PricePerHour, ref.price_get(@ServiceId, 'Service', current_date)),
     COALESCE(@DiscountPct,0), @Notes)
RETURNING
    ""WOLaborID""    AS ""WOLaborId"",
    ""WOID""         AS ""WOId"",
    ""ServiceID""    AS ""ServiceId"",
    ""QtyHours""     AS ""QtyHours"",
    ""PricePerHour"" AS ""PricePerHour"",
    ""DiscountPct""  AS ""DiscountPct"",
    ""LineTotal""    AS ""LineTotal"",
    ""Notes""        AS ""Notes"";";

            return _sql.QuerySingleAsync<WOLaborDto>(sql, new
            {
                dto.WOLaborId,
                dto.WOId,
                dto.ServiceId,
                dto.QtyHours,
                dto.PricePerHour,
                dto.DiscountPct,
                dto.Notes
            }, ct: ct);
        }

        /// <summary>
        /// Добавляет строку запчастей. Если PricePerUnit не задана — ref.price_get(part,'Part',today).
        /// </summary>
        public Task<WOPartDto> AddPartAsync(WoPartCreate dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO doc.""WOPart""
    (""WOPartID"", ""WOID"", ""PartID"", ""WarehouseID"", ""QtyUsed"", ""PricePerUnit"", ""DiscountPct"", ""Notes"")
VALUES
    (COALESCE(@WOPartId, gen_random_uuid()),
     @WOId, @PartId, @WarehouseId, @QtyUsed,
     COALESCE(@PricePerUnit, ref.price_get(@PartId, 'Part', current_date)),
     COALESCE(@DiscountPct,0), @Notes)
RETURNING
    ""WOPartID""     AS ""WOPartId"",
    ""WOID""         AS ""WOId"",
    ""PartID""       AS ""PartId"",
    ""WarehouseID""  AS ""WarehouseId"",
    ""QtyUsed""      AS ""QtyUsed"",
    ""PricePerUnit"" AS ""PricePerUnit"",
    ""DiscountPct""  AS ""DiscountPct"",
    ""LineTotal""    AS ""LineTotal"",
    ""Notes""        AS ""Notes"";";

            return _sql.QuerySingleAsync<WOPartDto>(sql, new
            {
                dto.WOPartId,
                dto.WOId,
                dto.PartId,
                dto.WarehouseId,
                dto.QtyUsed,
                dto.PricePerUnit,
                dto.DiscountPct,
                dto.Notes
            }, ct: ct);
        }

        /// <summary>Проводит заказ-наряд (хранимая процедура в БД).</summary>
        public Task ConductWOAsync(Guid woId, CancellationToken ct = default)
            => _sql.ExecuteAsync(@"SELECT doc.svc_conduct_workorder(@p_wo)", new { p_wo = woId }, ct: ct);
    }

    // ================= DTO (POCO) =================

    public sealed class WorkOrderDto
    {
        public WorkOrderDto() { }
        public Guid WoId { get; set; }
        public string WONumber { get; set; } = "";
        public DateTime WODate { get; set; }
        public string Status { get; set; } = "";
        public Guid CustomerId { get; set; }
        public Guid? VehicleId { get; set; }         // может быть NULL
        public Guid CreatedByEmployeeId { get; set; }
        public int? MileageAtIn { get; set; }
        public bool WarrantyFlag { get; set; }
        public string? Notes { get; set; }
    }

    public sealed class WOLaborDto
    {
        public WOLaborDto() { }
        public Guid WOLaborId { get; set; }
        public Guid WOId { get; set; }
        public Guid ServiceId { get; set; }
        public decimal QtyHours { get; set; }
        public decimal PricePerHour { get; set; }
        public decimal DiscountPct { get; set; }
        public decimal LineTotal { get; set; }
        public string? Notes { get; set; }
    }

    public sealed class WOPartDto
    {
        public WOPartDto() { }
        public Guid WOPartId { get; set; }
        public Guid WOId { get; set; }
        public Guid PartId { get; set; }
        public Guid WarehouseId { get; set; }
        public decimal QtyUsed { get; set; }
        public decimal PricePerUnit { get; set; }
        public decimal DiscountPct { get; set; }
        public decimal LineTotal { get; set; }
        public string? Notes { get; set; }
    }

    // =============== Create-модели (вход) ===============

    public sealed record WoCreate(
        Guid? WOID,
        Guid VehicleId,
        Guid CustomerId,
        Guid CreatedByEmployeeId,
        string? WONumber,
        DateTime? WODate,
        string? Status,
        int? MileageAtIn,
        bool? WarrantyFlag,
        string? Notes);

    public sealed record WoLaborCreate(
        Guid? WOLaborId,
        Guid WOId,
        Guid ServiceId,
        decimal QtyHours,
        decimal? PricePerHour,
        decimal? DiscountPct,
        string? Notes);

    public sealed record WoPartCreate(
        Guid? WOPartId,
        Guid WOId,
        Guid PartId,
        Guid WarehouseId,
        decimal QtyUsed,
        decimal? PricePerUnit,
        decimal? DiscountPct,
        string? Notes);
}

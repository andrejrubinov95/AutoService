using System;
using System.Collections.Generic;

namespace AutoService.Data.Reports.ViewModels
{
    /// <summary>
    /// Строгая модель отчёта «Заказ-наряд (A4)» для шаблона WO_A4.sbnhtml.
    /// Имена свойств/полей соответствуют используемым в шаблоне (lower_case).
    /// </summary>
    public sealed class WorkOrderReportVM
    {
        public string title { get; set; } = "";
        public HeaderVM header { get; set; } = new();
        public CustomerVM customer { get; set; } = new();
        public VehicleVM vehicle { get; set; } = new();
        public List<LaborLineVM> labor { get; set; } = new();
        public List<PartLineVM> parts { get; set; } = new();
        public TotalsVM totals { get; set; } = new();
        public SignaturesVM signatures { get; set; } = new();

        public sealed class HeaderVM
        {
            public string? number;
            public DateTime? date;
            public string? status;
        }

        public sealed class CustomerVM
        {
            public string? name;
            public string? phone;
            public string? email;
            public string? address;
        }

        public sealed class VehicleVM
        {
            public string? vin;
            public string? plate;
            public string? make;
            public string? model;
            public int? year;
        }

        public sealed class LaborLineVM
        {
            public string operation = "";
            public decimal hours;
            public decimal rate;
            public decimal amount;
        }

        public sealed class PartLineVM
        {
            public string? sku;
            public string name = "";
            public string unit = "шт.";
            public decimal qty;
            public decimal price;
            public decimal amount;
        }

        public sealed class TotalsVM
        {
            public decimal labor;
            public decimal parts;
            public decimal tax;
            public decimal grand;
        }

        public sealed class SignaturesVM
        {
            public string advisor = "";
            public string customer = "";
        }
    }
}

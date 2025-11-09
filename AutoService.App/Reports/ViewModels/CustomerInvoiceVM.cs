using System;
using System.Collections.Generic;

namespace AutoService.Data.Reports.ViewModels
{
    /// <summary>
    /// Строгая VM для печатного шаблона счёта клиенту (Invoice).
    /// Имена свойств — в lower_case, чтобы 1:1 совпадать с полями в Scriban-шаблонах.
    /// </summary>
    public sealed class CustomerInvoiceVM
    {
        public string title { get; set; } = "";
        public HeaderVM header { get; set; } = new();
        public CustomerVM customer { get; set; } = new();
        public List<LineVM> lines { get; set; } = new();
        public TotalsVM totals { get; set; } = new();
        public List<PaymentVM> payments { get; set; } = new();

        public sealed class HeaderVM
        {
            public string? number { get; set; }
            public DateTime? date { get; set; }
            public string? status { get; set; }
            public string? work_order_number { get; set; }
        }

        public sealed class CustomerVM
        {
            public string? name { get; set; }
            public string? phone { get; set; }
            public string? email { get; set; }
            public string? address { get; set; }
        }

        public sealed class LineVM
        {
            /// <summary>Тип строки: "Работа" или "Запчасть".</summary>
            public string type { get; set; } = "";
            public string description { get; set; } = "";
            public decimal qty { get; set; }
            public decimal price { get; set; }
            public decimal amount { get; set; }
        }

        public sealed class TotalsVM
        {
            public decimal labor { get; set; }   // сумма по работам
            public decimal parts { get; set; }   // сумма по запчастям
            public decimal tax { get; set; }     // налог (например, 20% от parts)
            public decimal grand { get; set; }   // labor + parts + tax
            public decimal due { get; set; }     // к оплате (grand - сумма оплат)
            public bool paid { get; set; }       // полностью оплачен?
        }

        public sealed class PaymentVM
        {
            public DateTime date { get; set; }
            public string method { get; set; } = "";
            public decimal amount { get; set; }
        }
    }
}

using System;
using System.Collections.Generic;

namespace AutoService.Data.Reports.ViewModels
{
    /// <summary>
    /// ViewModel для печатной формы «Требование-накладная (списание по наряду)».
    /// Имена свойств в lower_case — удобно для Scriban/шаблонов.
    /// </summary>
    public sealed class WOGoodsIssueVM
    {
        /// <summary>Заголовок документа (например, «Списание по наряду WO-00123 от 01.10.2025»).</summary>
        public string title { get; set; } = "";

        /// <summary>Номер наряда.</summary>
        public string wo_number { get; set; } = "";

        /// <summary>Дата документа/списания.</summary>
        public DateTime? date { get; set; }

        /// <summary>Склад-источник (код/название).</summary>
        public string warehouse { get; set; } = "";

        /// <summary>Строки по запчастям.</summary>
        public List<LineVM> parts { get; set; } = new();

        /// <summary>ФИО/подпись кладовщика.</summary>
        public string storekeeper { get; set; } = "";

        /// <summary>ФИО/подпись механика (получателя).</summary>
        public string mechanic { get; set; } = "";

        /// <summary>Строка запчасти в требовании-накладной.</summary>
        public sealed class LineVM
        {
            /// <summary>Артикул (SKU).</summary>
            public string? sku { get; set; }

            /// <summary>Наименование запчасти.</summary>
            public string name { get; set; } = "";

            /// <summary>Единица измерения (по умолчанию «шт.»).</summary>
            public string unit { get; set; } = "шт.";

            /// <summary>Количество к списанию.</summary>
            public decimal qty { get; set; }

            /// <summary>Учетная цена (для справки в печатной форме).</summary>
            public decimal price { get; set; }

            /// <summary>Сумма по строке (qty * price).</summary>
            public decimal amount { get; set; }
        }
    }
}

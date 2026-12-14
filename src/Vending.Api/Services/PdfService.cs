using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Vending.Shared;

namespace Vending.Api.Services;

// =====================================================================================
//  Формирование PDF: экспорт списка ТА и протокол осмотра (мобильный модуль)
// =====================================================================================
public class PdfService
{
    private static readonly string Font = OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans";

    public PdfService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
    }

    private static TextStyle Base => TextStyle.Default.FontFamily(Font).FontSize(9);

    public byte[] MachineList(IEnumerable<MachineDto> items)
    {
        var list = items.ToList();
        var doc = Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(20);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(Base);
            page.Header().Column(col =>
            {
                col.Item().Text("Торговые автоматы сети").FontSize(16).Bold().FontColor("#1F2937");
                col.Item().Text($"Сформировано: {DateTime.Now:dd.MM.yyyy HH:mm}   Всего записей: {list.Count}").FontSize(9).FontColor("#6B7280");
            });
            page.Content().PaddingVertical(10).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.ConstantColumn(28); cd.RelativeColumn(2.2f); cd.RelativeColumn(1.6f);
                    cd.RelativeColumn(2); cd.RelativeColumn(1.5f); cd.RelativeColumn(3); cd.RelativeColumn(1.2f); cd.RelativeColumn(1.3f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "ID", "Название", "Модель", "Компания", "Модем", "Адрес / место", "В работе с", "Статус" })
                        h.Cell().Background("#2563EB").Padding(4).Text(title).FontColor(Colors.White).Bold().FontSize(9);
                });
                foreach (var m in list)
                {
                    void Cell(string text) => t.Cell().BorderBottom(1).BorderColor("#E5E7EB").Padding(4).Text(text).FontSize(8.5f);
                    Cell(m.MachineId.ToString());
                    Cell(m.Name);
                    Cell(m.ModelName);
                    Cell(m.CompanyName);
                    Cell(m.ModemImei ?? "—");
                    Cell(string.IsNullOrWhiteSpace(m.LocationPlace) ? m.LocationAddress : $"{m.LocationAddress}, {m.LocationPlace}");
                    Cell(m.CommissionedDate.ToString("dd.MM.yyyy"));
                    Cell(m.StatusName);
                }
            });
            page.Footer().AlignCenter().Text(x =>
            {
                x.Span("Страница ").FontSize(8).FontColor("#6B7280");
                x.CurrentPageNumber().FontSize(8).FontColor("#6B7280");
                x.Span(" из ").FontSize(8).FontColor("#6B7280");
                x.TotalPages().FontSize(8).FontColor("#6B7280");
            });
        }));
        return doc.GeneratePdf();
    }

    public byte[] Protocol(ProtocolDto p)
    {
        var doc = Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(30);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(Base);
            page.Header().Column(col =>
            {
                col.Item().Text("ПРОТОКОЛ ОСМОТРА ТОРГОВОГО АППАРАТА").FontSize(15).Bold().FontColor("#1F2937");
                col.Item().PaddingTop(2).Text(p.ProtocolType == "emergency" ? "Аварийное обслуживание" : "Плановое техническое обслуживание")
                    .FontSize(11).FontColor("#2563EB").Bold();
            });
            page.Content().PaddingVertical(12).Column(col =>
            {
                col.Spacing(6);
                void Row(string label, string value) => col.Item().Row(r =>
                {
                    r.ConstantColumn(150).Text(label).FontColor("#6B7280");
                    r.RelativeColumn().Text(value).Bold();
                });
                Row("Заявка:", p.WorkOrderNumber);
                Row("Место размещения:", p.Location);
                Row("Модель ТА:", p.ModelName);
                Row("Дата осмотра:", p.InspectedAt.ToString("dd.MM.yyyy HH:mm"));
                Row("ФИО сотрудника:", p.EngineerName);
                if (p.CounterValue is { } cv) Row("Показания счётчика:", cv.ToString());

                col.Item().PaddingTop(8).Text("Чек-лист осмотра").FontSize(12).Bold();
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.RelativeColumn(2); cd.RelativeColumn(3); });
                    t.Header(h =>
                    {
                        h.Cell().Background("#2563EB").Padding(4).Text("Пункт").FontColor(Colors.White).Bold();
                        h.Cell().Background("#2563EB").Padding(4).Text("Результат").FontColor(Colors.White).Bold();
                    });
                    foreach (var kv in p.Checklist)
                    {
                        t.Cell().BorderBottom(1).BorderColor("#E5E7EB").Padding(4).Text(kv.Key);
                        t.Cell().BorderBottom(1).BorderColor("#E5E7EB").Padding(4).Text(kv.Value);
                    }
                });

                col.Item().PaddingTop(8).Text($"Фотографии ({p.Photos.Count}): {(p.Photos.Count == 0 ? "нет" : string.Join(", ", p.Photos.Select((_, i) => $"фото {i + 1}")))}");
                col.Item().PaddingTop(14).Row(r =>
                {
                    r.ConstantColumn(150).Text("Подпись инженера:").FontColor("#6B7280");
                    r.RelativeColumn().Text("______________________");
                });
                col.Item().Row(r =>
                {
                    r.ConstantColumn(150).Text("Подпись клиента:").FontColor("#6B7280");
                    r.RelativeColumn().Text(string.IsNullOrWhiteSpace(p.ClientSignature) ? "______________________" : p.ClientSignature);
                });
            });
            page.Footer().AlignCenter().Text($"Сформировано автоматически {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(8).FontColor("#6B7280");
        }));
        return doc.GeneratePdf();
    }
}

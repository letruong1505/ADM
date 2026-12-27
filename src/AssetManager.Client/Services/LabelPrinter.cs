using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AssetManager.Client.Services;

public sealed record LabelItem(string Code, string Name);

/// <summary>
/// In tem mã vạch 40 × 25 mm, mỗi tem một trang (đúng kiểu máy in tem nhiệt).
/// Tem gồm tên công ty, tên thiết bị, mã vạch Code 128 và mã dạng chữ.
/// </summary>
public static class LabelPrinter
{
    private const double Dip = 96.0 / 25.4; // điểm ảnh WPF trên mỗi mm

    public static double WidthMm { get; set; } = 40;
    public static double HeightMm { get; set; } = 25;

    public static bool Print(Window owner, IReadOnlyList<LabelItem> items, string companyLine)
    {
        if (items.Count == 0) return false;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return false;

        var doc = Build(items, companyLine);
        dialog.PrintDocument(doc.DocumentPaginator, $"Tem mã vạch ({items.Count})");
        return true;
    }

    public static FixedDocument Build(IReadOnlyList<LabelItem> items, string companyLine)
    {
        var w = WidthMm * Dip;
        var h = HeightMm * Dip;
        var doc = new FixedDocument();
        doc.DocumentPaginator.PageSize = new Size(w, h);

        foreach (var item in items)
        {
            var page = new FixedPage { Width = w, Height = h, Background = Brushes.White };
            page.Children.Add(BuildLabel(item, companyLine, w, h));
            var content = new PageContent();
            ((IAddChild)content).AddChild(page);
            doc.Pages.Add(content);
        }
        return doc;
    }

    public static FrameworkElement BuildLabel(LabelItem item, string companyLine, double w, double h)
    {
        var margin = 1.5 * Dip;
        var canvas = new Canvas { Width = w, Height = h, Background = Brushes.White };

        var company = new TextBlock
        {
            Text = companyLine,
            FontSize = 6.5,
            FontWeight = FontWeights.SemiBold,
            Width = w - 2 * margin,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Canvas.SetLeft(company, margin);
        Canvas.SetTop(company, margin * 0.6);
        canvas.Children.Add(company);

        var name = new TextBlock
        {
            Text = item.Name,
            FontSize = 7,
            Width = w - 2 * margin,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Canvas.SetLeft(name, margin);
        Canvas.SetTop(name, margin * 0.6 + 9);
        canvas.Children.Add(name);

        // Mã vạch: chiều rộng vừa tem, chừa vùng trắng 2 mm mỗi bên để súng đọc được.
        var widths = Code128.Encode(item.Code);
        var quiet = 2 * Dip;
        var module = (w - 2 * quiet) / Code128.TotalModules(widths);
        var barTop = margin * 0.6 + 20;
        var barHeight = h - barTop - 12;
        var x = quiet;
        for (var i = 0; i < widths.Count; i++)
        {
            var width = widths[i] * module;
            if (i % 2 == 0)
            {
                var bar = new Rectangle { Width = width, Height = barHeight, Fill = Brushes.Black, SnapsToDevicePixels = true };
                Canvas.SetLeft(bar, x);
                Canvas.SetTop(bar, barTop);
                canvas.Children.Add(bar);
            }
            x += width;
        }

        var code = new TextBlock
        {
            Text = item.Code,
            FontSize = 8,
            FontFamily = new FontFamily("Consolas"),
            FontWeight = FontWeights.Bold,
            Width = w - 2 * margin,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(code, margin);
        Canvas.SetTop(code, h - 11);
        canvas.Children.Add(code);
        return canvas;
    }
}

using System.Globalization;
using System.Text;

namespace AssetManager.Client.Services;

/// <summary>
/// Tìm kiếm tiếng Việt: không phân biệt hoa thường, có dấu hay không dấu ("may lanh" ra "Máy lạnh"),
/// và hiểu một số tên gọi khác nhau của cùng thiết bị ("máy lạnh" ra cả "điều hòa").
/// </summary>
public static class VietSearch
{
    // Các nhóm tên gọi cùng một loại thiết bị (viết không dấu, chữ thường).
    private static readonly string[][] Synonyms =
    {
        new[] { "may lanh", "dieu hoa" },
        new[] { "tivi", "tv", "ti vi" },
        new[] { "micro", "mic" },
        new[] { "loa sub", "sub", "loa siêu trầm", "loa sieu tram" },
        new[] { "tu lanh", "tu mat" },
        new[] { "may tinh", "pc", "may vi tinh" },
        new[] { "camera", "cam" },
        new[] { "den", "led" }
    };

    /// <summary>Bỏ dấu, đổi đ thành d, viết thường, gộp khoảng trắng.</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var decomposed = text.Trim().ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(ch))
            {
                if (!space) sb.Append(' ');
                space = true;
                continue;
            }
            space = false;
            sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Các cách viết cần thử cho một câu tìm: chính nó và tên gọi khác của thiết bị.</summary>
    public static IReadOnlyList<string> Variants(string query)
    {
        var q = Fold(query);
        if (q.Length == 0) return Array.Empty<string>();
        var list = new List<string> { q };
        foreach (var group in Synonyms)
        {
            var folded = group.Select(Fold).Distinct().ToArray();
            foreach (var name in folded)
            {
                if (!q.Contains(name, StringComparison.Ordinal)) continue;
                foreach (var other in folded)
                    if (other != name)
                        list.Add(q.Replace(name, other, StringComparison.Ordinal));
            }
        }
        return list.Distinct().ToList();
    }

    /// <summary>Đúng khi một trong các trường chứa câu tìm (hoặc tên gọi khác). Câu tìm trống thì luôn đúng.</summary>
    public static bool Matches(string? query, params string?[] fields)
    {
        var variants = Variants(query ?? string.Empty);
        if (variants.Count == 0) return true;
        foreach (var field in fields)
        {
            var f = Fold(field);
            if (f.Length == 0) continue;
            foreach (var v in variants)
                if (f.Contains(v, StringComparison.Ordinal))
                    return true;
        }
        return false;
    }
}
